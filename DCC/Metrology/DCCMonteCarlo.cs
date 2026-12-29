using System.Globalization;
using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Empirical interval selection according to JCGM 101 section 7.7.</summary>
    public enum DCCMonteCarloInterval
    {
        /// <summary>Equal tail probabilities.</summary>
        Symmetric,
        /// <summary>Minimum width, choosing the earliest window on ties.</summary>
        Shortest
    }

    /// <summary>Scalar estimate, sample standard deviation and empirical interval in the model's output unit.</summary>
    public sealed record DCCMonteCarloResult(Int32 Trials, Decimal Estimate, Decimal StandardUncertainty,
                                      Decimal Lower, Decimal Upper, Decimal Probability, DCCMonteCarloInterval Interval)
    {
        /// <summary>Report the empirical interval as a D-SI quantity without assuming a distribution or factor.</summary>
        public DSIReal ToDSIReal(DSIUnit unit)
        {
            ArgumentNullException.ThrowIfNull(unit);
            var probability = (Double) Probability;
            if (Decimal.Parse(DSIXmlFormatting.FormatProbability(probability), CultureInfo.InvariantCulture) != Probability)
                throw new InvalidOperationException("Coverage probability exceeds D-SI serializer precision.");
            return new DSIReal(Estimate, unit, Uncertainty: new DSICoverageIntervalMU(StandardUncertainty, Lower, Upper, probability));
        }
    }

    /// <summary>A false convergence flag means the batch budget was exhausted.</summary>
    public sealed record DCCMonteCarloAdaptiveResult(DCCMonteCarloResult Result, Int32 Batches, Boolean Converged, Decimal Tolerance);

    /// <summary>Deterministic SplitMix64 simulation stream. Each trial can draw any number of variates.</summary>
    public sealed class DCCMonteCarloSampler(UInt64 seed)
    {
        private UInt64 state = seed;
        private Decimal? spare;
        private static readonly BigInteger Word = BigInteger.One << 64;
        private static readonly BigInteger Precision = BigInteger.Pow(10, 36);
        private static readonly BigInteger Ln2 = BigInteger.Parse("693147180559945309417232121458176568", CultureInfo.InvariantCulture);
        private static readonly BigInteger UniformScale = BigInteger.Pow(10, 24);

        private UInt64 Next()
        {
            unchecked
            {
                var z = state += 0x9e3779b97f4a7c15UL;
                z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
                z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Uniform draw strictly between zero and one, for custom distributions.</summary>
        public Decimal Uniform()
            => (Decimal) (((2 * (BigInteger) Next() + 1) * UniformScale) >> 65) / 1e24m;

        /// <summary>Uniform distribution with the specified limits.</summary>
        public Decimal Rectangular(Decimal low, Decimal high)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(high, low);
            return low + (high - low) * Uniform();
        }

        /// <summary>Symmetric triangular distribution with the specified limits.</summary>
        public Decimal Triangular(Decimal low, Decimal high)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(high, low);
            return low + (high - low) * ((Uniform() + Uniform()) / 2m);
        }

        // -log(n/2^128), using range reduction and 2 atanh(z), |z| <= 1/3.
        private static BigInteger NegativeLog(BigInteger n)
        {
            var bits = (Int32) n.GetBitLength();
            var high = BigInteger.One << bits;
            var z = (high - n) * Precision / (high + n);
            var square = z * z / Precision;
            var sum = BigInteger.Zero;
            var term = z;
            for (var j = 1; term > 0; j += 2)
            {
                sum += term / j;
                term = term * square / Precision;
            }
            return (128 - bits) * Ln2 + 2 * sum;
        }

        // Marsaglia polar method with an integral accept/reject step.
        private Decimal Gaussian()
        {
            if (spare is Decimal cached)
            {
                spare = null;
                return cached;
            }
            while (true)
            {
                var x = 2 * (BigInteger) Next() + 1 - Word;
                var y = 2 * (BigInteger) Next() + 1 - Word;
                var radius = x * x + y * y;
                if (radius >= Word * Word) continue;
                var factor = 2 * NegativeLog(radius) * 1_000_000_000_000L;
                Decimal Coordinate(BigInteger v)
                {
                    var n = v * v * factor;
                    var q = DCCGum.SqrtFloor(n / radius);
                    var comparison = (4 * n).CompareTo(BigInteger.Pow(2 * q + 1, 2) * radius);
                    if (comparison > 0 || comparison == 0 && !q.IsEven) q++;
                    return (Decimal) (v.Sign * q) / 1e24m;
                }
                spare = Coordinate(y);
                return Coordinate(x);
            }
        }

        /// <summary>Gaussian input with the specified mean and standard uncertainty.</summary>
        public Decimal Normal(Decimal mean = 0m, Decimal standardUncertainty = 1m)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(standardUncertainty);
            return mean + standardUncertainty * Gaussian();
        }
    }

    /// <summary>Scalar and vector Monte Carlo propagation under GUM Supplements 1 and 2.</summary>
    public static partial class DCCMonteCarlo
    {
        private static readonly BigInteger Scale = BigInteger.Pow(10, 28);

        // All samples use a common denominator of 10^28. Exact integer sums avoid cancellation.
        private sealed class Moments
        {
            private BigInteger count, sum, squares;

            internal void Add(Decimal x)
            {
                var v = DCCGum.Scaled(x);
                count++;
                sum += v;
                squares += v * v;
            }

            internal Decimal Mean => DCCGum.DivideScaled(sum, count);
            internal Decimal Standard => DCCGum.RootScaled(count * squares - sum * sum, count * (count - 1));
            internal Boolean Stable(Decimal tolerance)
                => 4 * (count * squares - sum * sum) <= BigInteger.Pow(DCCGum.Scaled(tolerance), 2) * count * count * (count - 1);
        }

        private static Int32 Gap(Int32 n, Decimal probability, DCCMonteCarloInterval interval)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(n, 2);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probability, 0m);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(probability, 1m);
            if (!Enum.IsDefined(interval)) throw new ArgumentOutOfRangeException(nameof(interval));
            var q = (Int32) ((2 * DCCGum.Scaled(probability) * n + Scale) / (2 * Scale));
            if (q < 1 || q >= n) throw new ArgumentException("Too few trials for this probability.");
            return q;
        }

        /// <summary>Evaluate an existing sample without changing its order.</summary>
        public static DCCMonteCarloResult Summarize(IEnumerable<Decimal> samples, Decimal probability = 0.95m,
                                                   DCCMonteCarloInterval interval = DCCMonteCarloInterval.Symmetric,
                                                   DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(samples);
            var values = DCCSimulationLimits.Samples(samples, limits).ToArray();
            return Summary(values, Gap(values.Length, probability, interval), probability, interval);
        }

        private static DCCMonteCarloResult Summary(Decimal[] values, Int32 q, Decimal probability, DCCMonteCarloInterval interval)
        {
            var moments = new Moments();
            foreach (var x in values) moments.Add(x);
            Array.Sort(values);
            var n = values.Length;
            // JCGM 101 7.7.2 uses one-based ranks r and r+q.
            var index = (n - q + 1) / 2 - 1;
            if (interval == DCCMonteCarloInterval.Shortest)
            {
                index = 0;
                BigInteger Width(Int32 i) => DCCGum.Scaled(values[i + q]) - DCCGum.Scaled(values[i]);
                var best = Width(0);
                for (var i = 1; i < n - q; i++)
                {
                    var width = Width(i);
                    if (width >= best) continue;
                    best = width;
                    index = i;
                }
            }
            return new DCCMonteCarloResult(n, moments.Mean, moments.Standard, values[index], values[index + q],
                                           probability, interval);
        }

        /// <summary>Evaluate the scalar model once per trial, with a continuous random stream.</summary>
        public static DCCMonteCarloResult Propagate(Func<DCCMonteCarloSampler, Decimal> model, Int32 trials, UInt64 seed,
                                                   Decimal probability = 0.95m,
                                                   DCCMonteCarloInterval interval = DCCMonteCarloInterval.Symmetric,
                                                   DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(model);
            DCCSimulationLimits.Check(trials, limits);
            var q = Gap(trials, probability, interval);
            var random = new DCCMonteCarloSampler(seed);
            var values = new Decimal[trials];
            for (var i = 0; i < trials; i++) values[i] = model(random);
            return Summary(values, q, probability, interval);
        }

        internal static Decimal Tolerance(Decimal u, Int32 digits)
        {
            if (u == 0) return 0m;
            var m = DCCGum.Scaled(u);
            var shift = m.ToString(CultureInfo.InvariantCulture).Length - digits;
            if (shift > 0)
            {
                var power = BigInteger.Pow(10, shift);
                if (2 * m >= (2 * BigInteger.Pow(10, digits) - 1) * power) shift++;
            }
            if (shift < 1) throw new OverflowException("Tolerance below Decimal range.");
            return DCCGum.DivideScaled(5 * BigInteger.Pow(10, shift - 1), BigInteger.One);
        }

        /// <summary>Check the estimate, standard uncertainty and both interval limits after each independent batch.</summary>
        public static DCCMonteCarloAdaptiveResult Adaptive(Func<DCCMonteCarloSampler, Decimal> model,
                                                           Int32 maxBatches, UInt64 seed, Int32 significantDigits = 2,
                                                           Decimal probability = 0.95m,
                                                           DCCMonteCarloInterval interval = DCCMonteCarloInterval.Symmetric,
                                                           DCCSimulationLimits? limits = null)
            => AdaptiveCore(model, maxBatches, seed, significantDigits, probability, interval, forValidation: false, limits);

        internal static DCCMonteCarloAdaptiveResult AdaptiveCore(Func<DCCMonteCarloSampler, Decimal> model,
                                                                 Int32 maxBatches, UInt64 seed, Int32 significantDigits,
                                                                 Decimal probability, DCCMonteCarloInterval interval,
                                                                 Boolean forValidation, DCCSimulationLimits? limits)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxBatches, 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(significantDigits, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(significantDigits, 2);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probability, 0m);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(probability, 1m);
            var tail = Scale - DCCGum.Scaled(probability);
            var size = BigInteger.Max(10000, (100 * Scale + tail - 1) / tail);
            if (size * maxBatches > Int32.MaxValue) throw new ArgumentOutOfRangeException(nameof(maxBatches));
            DCCSimulationLimits.Check((Int32) (size * maxBatches), limits);
            var n = (Int32) size;
            var q = Gap(n, probability, interval);
            var random = new DCCMonteCarloSampler(seed);
            var all = new List<Decimal>();
            var pooled = new Moments();
            var stats = new Moments[] { new(), new(), new(), new() };
            for (var batches = 1; ; batches++)
            {
                var batch = new Decimal[n];
                for (var i = 0; i < n; i++)
                {
                    batch[i] = model(random);
                    pooled.Add(batch[i]);
                }
                all.AddRange(batch);
                var result = Summary(batch, q, probability, interval);
                stats[0].Add(result.Estimate);
                stats[1].Add(result.StandardUncertainty);
                stats[2].Add(result.Lower);
                stats[3].Add(result.Upper);
                if (batches < 2) continue;
                var delta = Tolerance(pooled.Standard, significantDigits);
                // JCGM 101 section 8.2 tightens only the stopping criterion in 7.9.4 k).
                if (forValidation) delta /= 5m;
                var converged = stats.All(s => s.Stable(delta));
                if (converged || batches == maxBatches)
                    return new DCCMonteCarloAdaptiveResult(Summarize(all, probability, interval), batches, converged, delta);
            }
        }

        /// <summary>Factor a D-SI covariance once and return a joint Gaussian sampler, including singular cases.</summary>
        public static Func<DCCMonteCarloSampler, Decimal[]> MultivariateNormal(IReadOnlyList<Decimal> means,
                                                                               DSICovarianceMatrix covariance)
        {
            ArgumentNullException.ThrowIfNull(means);
            ArgumentNullException.ThrowIfNull(covariance);
            if (means.Count != covariance.Dimension || covariance.Columns.Any(col => col.Any(c => c.Unit is null)) ||
                covariance.IsPositiveSemidefinite() != true)
                throw new ArgumentException("Expected matching means and a positive semidefinite covariance in compatible units.");

            var mu = means.ToArray();
            var n = mu.Length;
            var matrix = covariance.Columns.Select(col => col.Select(c => DCCGum.Scaled(c.Value)).ToArray()).ToArray();
            var lower = new Decimal[n, n];
            var previous = BigInteger.One;
            // Fraction-free Schur complements avoid spurious pivots for singular covariances.
            for (var j = 0; j < n; j++)
            {
                var pivot = matrix[j][j];
                if (pivot.IsZero) continue;
                for (var i = j; i < n; i++)
                {
                    var x = matrix[j][i];
                    lower[i, j] = x.Sign * DCCGum.RootScaled(x * x * Scale, previous * pivot);
                    if (i > j)
                        for (var k = j + 1; k < n; k++)
                            matrix[i][k] = (pivot * matrix[i][k] - x * matrix[j][k]) / previous;
                }
                previous = pivot;
            }
            return random =>
            {
                var z = new Decimal[n];
                var result = (Decimal[]) mu.Clone();
                for (var i = 0; i < n; i++)
                {
                    z[i] = random.Normal();
                    for (var j = 0; j <= i; j++) result[i] += lower[i, j] * z[j];
                }
                return result;
            };
        }
    }

}
