using System.Globalization;
using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Joint results in model output order. Correlations of constant outputs are null.</summary>
    public sealed record DCCMonteCarloJointResult(
        Int32 Trials,
        IReadOnlyList<Decimal> Estimates,
        IReadOnlyList<Decimal> StandardUncertainties,
        IReadOnlyList<IReadOnlyList<Decimal>> Covariance,
        IReadOnlyList<IReadOnlyList<Decimal?>> Correlation,
        Int32 Rank,
        DSIRegionKind Region,
        Decimal Probability,
        Decimal CoverageFactor,
        Int32 CoveredTrials)
    {
        internal static Boolean IsSimpleCoordinate(DSIUnit u)
            => u.Text == @"\one" || (u.Terms.Count == 1 && u.Terms[0].Numerator == 1 &&
                                     u.Terms[0].Denominator == 1 && !u.Text.Contains('{'));

        private DSIRegionMU Report(IReadOnlyList<DSIUnit> units)
        {
            ArgumentNullException.ThrowIfNull(units);
            if (units.Count != Estimates.Count || units.Any(unit => unit is null))
                throw new ArgumentException("Expected one unit per output.", nameof(units));
            if (units.Any(u => !IsSimpleCoordinate(u)))
                throw new ArgumentException("Expected simple coordinate units.", nameof(units));
            if (CoverageFactor < 1m)
                throw new InvalidOperationException("D-SI requires a region coverage factor of at least one.");
            var probability = (Double) Probability;
            if (Decimal.Parse(DSIXmlFormatting.FormatProbability(probability), CultureInfo.InvariantCulture) != Probability)
                throw new InvalidOperationException("Coverage probability exceeds D-SI serializer precision.");

            static String Product(String a, String b)
                => a == @"\one" ? b : b == @"\one" ? a : a == b ? a + @"\tothe{2}" : a + b;

            var matrix = new DSICovarianceMatrix(Covariance.Select((row, i) => row.Select((x, j) =>
                new DSICovarianceComponent(x, Product(units[i].Text, units[j].Text)))));
            if (matrix.IsPositiveSemidefinite() != true)
                throw new InvalidOperationException("Unrepresentable D-SI covariance.");
            return new DSIRegionMU(Region, matrix, CoverageFactor, probability);
        }

        /// <summary>Export estimates in simple coordinate units with their D-SI coverage region.</summary>
        public DSIRealList ToDSIRealList(IReadOnlyList<DSIUnit> units)
        {
            var region = Report(units);
            return new DSIRealList(Estimates.Select((x, i) => new DSIReal(x, units[i])), multivariateUncertainty: region);
        }

        /// <summary>Export the same region in the compact D-SI XML-list representation.</summary>
        public DSIRealListXmlList ToDSIRealListXmlList(IReadOnlyList<DSIUnit> units)
            => new(Estimates, units, multivariateUncertainty: Report(units));
    }

    /// <summary>Stopping decision, pooled result and numerical tolerances under JCGM 102 section 7.8.3.</summary>
    public sealed record DCCMonteCarloJointAdaptiveResult(DCCMonteCarloJointResult Result, Int32 Batches, Boolean Converged,
                                                           IReadOnlyList<Decimal> Tolerances, Decimal EigenvalueTolerance,
                                                           Decimal FactorTolerance);

    /// <summary>One occupied cell of a regular mesh, indexed from zero on each axis.</summary>
    public sealed record DCCMonteCarloCell(IReadOnlyList<Int32> Indices, Int32 Count);

    /// <summary>Approximate smallest coverage region on a uniform mesh spanning the sample extrema.</summary>
    public sealed record DCCMonteCarloGrid(IReadOnlyList<Decimal> Minimum, IReadOnlyList<Decimal> Maximum, Int32 Bins,
                                            IReadOnlyList<DCCMonteCarloCell> Cells, Int32 CoveredTrials, Int32 Trials,
                                            Decimal Probability);

    public static partial class DCCMonteCarlo
    {
        private static void CheckRegion(Decimal probability, DSIRegionKind region)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probability, 0m);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(probability, 1m);
            if (!Enum.IsDefined(region)) throw new ArgumentOutOfRangeException(nameof(region));
        }

        private static Decimal[] Snapshot(IReadOnlyList<Decimal> row, Int32? dimension)
        {
            ArgumentNullException.ThrowIfNull(row);
            DCCSimulationLimits.Dimension(row.Count);
            if (row.Count < 2 || dimension.HasValue && row.Count != dimension.Value)
                throw new ArgumentException("Expected at least two outputs and a fixed vector dimension.");
            return row.ToArray();
        }

        private static List<Decimal[]> CollectRows(IEnumerable<IReadOnlyList<Decimal>> samples, DCCSimulationLimits? limits)
        {
            var rows = new List<Decimal[]>();
            foreach (var row in DCCSimulationLimits.Samples(samples, limits, 2))
            {
                ArgumentNullException.ThrowIfNull(row);
                DCCSimulationLimits.Check(rows.Count + 1, limits, row.Count);
                rows.Add(Snapshot(row, rows.Count == 0 ? null : rows[0].Length));
            }
            return rows;
        }

        /// <summary>Summarize paired rows without modifying the input.</summary>
        public static DCCMonteCarloJointResult SummarizeMany(IEnumerable<IReadOnlyList<Decimal>> samples,
                                                            Decimal probability = 0.95m,
                                                            DSIRegionKind region = DSIRegionKind.Ellipsoidal,
                                                            DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(samples);
            CheckRegion(probability, region);
            var rows = CollectRows(samples, limits);
            return JointSummary(rows, probability, region);
        }

        /// <summary>Draw every output together on one shared stream, once per trial.</summary>
        public static DCCMonteCarloJointResult PropagateMany(Func<DCCMonteCarloSampler, IReadOnlyList<Decimal>> model,
                                                            Int32 trials, UInt64 seed, Decimal probability = 0.95m,
                                                            DSIRegionKind region = DSIRegionKind.Ellipsoidal,
                                                            DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentOutOfRangeException.ThrowIfLessThan(trials, 2);
            CheckRegion(probability, region);
            var random = new DCCMonteCarloSampler(seed);
            DCCSimulationLimits.Check(trials, limits, 2);
            var first = model(random);
            ArgumentNullException.ThrowIfNull(first);
            DCCSimulationLimits.Check(trials, limits, first.Count);
            var rows = new List<Decimal[]>(trials) { Snapshot(first, null) };
            for (var i = 1; i < trials; i++) rows.Add(Snapshot(model(random), rows[0].Length));
            return JointSummary(rows, probability, region);
        }

        /// <summary>
        /// Approximate the smallest region from paired samples using JCGM 102 section 7.7.4.
        /// Cells include the lower edge and exclude the upper edge except at the sample maximum.
        /// Ties use the first observed cell. Constant coordinates use bin zero.
        /// </summary>
        public static DCCMonteCarloGrid SmallestRegion(IEnumerable<IReadOnlyList<Decimal>> samples, Int32 bins,
                                                      Decimal probability = 0.95m, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(samples);
            ArgumentOutOfRangeException.ThrowIfLessThan(bins, 2);
            CheckRegion(probability, DSIRegionKind.Rectangular);
            var rows = CollectRows(samples, limits);
            if (rows.Count < 2) throw new ArgumentException("Expected at least two vector trials.", nameof(samples));
            var n = rows[0].Length;
            var min = Enumerable.Range(0, n).Select(i => rows.Min(row => row[i])).ToArray();
            var max = Enumerable.Range(0, n).Select(i => rows.Max(row => row[i])).ToArray();
            var occupied = new Dictionary<BigInteger, Int32>();
            var cells = new List<DCCMonteCarloCell>();
            foreach (var row in rows)
            {
                var indices = new Int32[n];
                var key = BigInteger.Zero;
                for (var i = 0; i < n; i++)
                {
                    var low = DCCGum.Scaled(min[i]);
                    var span = DCCGum.Scaled(max[i]) - low;
                    var index = span.IsZero ? 0 : (Int32) ((DCCGum.Scaled(row[i]) - low) * bins / span);
                    indices[i] = index == bins ? bins - 1 : index;
                    key = key * bins + indices[i];
                }
                if (occupied.TryGetValue(key, out var slot))
                    cells[slot] = cells[slot] with { Count = cells[slot].Count + 1 };
                else
                {
                    occupied.Add(key, cells.Count);
                    cells.Add(new DCCMonteCarloCell(indices, 1));
                }
            }
            var selected = new List<DCCMonteCarloCell>();
            var covered = 0;
            foreach (var cell in cells.OrderByDescending(c => c.Count))
            {
                selected.Add(cell);
                covered += cell.Count;
                if (covered * Scale >= DCCGum.Scaled(probability) * rows.Count) break;
            }
            return new DCCMonteCarloGrid(min, max, bins, selected, covered, rows.Count, probability);
        }

        // Fraction-free elimination retains the pivot columns for all right-hand sides.
        // Zero pivots of a PSD matrix are redundant coordinates.
        internal static Int32 Factor(BigInteger[,] matrix)
        {
            var previous = BigInteger.One;
            var rank = 0;
            var n = matrix.GetLength(0);
            for (var j = 0; j < n; j++)
            {
                var pivot = matrix[j, j];
                if (pivot.Sign < 0) return -1;
                if (pivot.IsZero)
                {
                    for (var k = j + 1; k < n; k++) if (!matrix[j, k].IsZero) return -1;
                    continue;
                }
                for (var i = j + 1; i < n; i++)
                    for (var k = j + 1; k < n; k++)
                        matrix[i, k] = (pivot * matrix[i, k] - matrix[j, i] * matrix[j, k]) / previous;
                previous = pivot;
                rank++;
            }
            return rank;
        }

        internal readonly record struct Ratio(BigInteger N, BigInteger D) : IComparable<Ratio>
        {
            public Int32 CompareTo(Ratio other) => (N * other.D).CompareTo(other.N * D);
        }

        // Squared distances share the multiplier (M-1)/M. Rank them before rounding.
        internal static Ratio Score(BigInteger[] x, BigInteger[,] matrix, BigInteger[] diagonal, DSIRegionKind region)
        {
            var n = BigInteger.Zero;
            var d = BigInteger.One;
            for (var j = 0; j < x.Length; j++)
            {
                var w = x[j];
                if (region == DSIRegionKind.Rectangular)
                {
                    var variance = diagonal[j];
                    if (variance > 0 && w * w * d > n * variance)
                    {
                        n = w * w;
                        d = variance;
                    }
                }
                else
                {
                    var pivot = matrix[j, j];
                    if (pivot.IsZero)
                    {
                        // External points may lie outside the support of a singular ellipsoid.
                        if (!w.IsZero) return new Ratio(1, 0);
                        continue;
                    }
                    // Accumulate the Mahalanobis norm on the affine support.
                    n = (pivot * n + w * w) / d;
                    for (var i = j + 1; i < x.Length; i++)
                        x[i] = (pivot * x[i] - w * matrix[j, i]) / d;
                    d = pivot;
                }
            }
            return new Ratio(n, d);
        }

        private static DCCMonteCarloJointResult JointSummary(List<Decimal[]> rows, Decimal probability, DSIRegionKind region)
        {
            if (rows.Count < 2) throw new ArgumentException("Expected at least two vector trials.", nameof(rows));
            var m = new BigInteger(rows.Count);
            var n = rows[0].Length;
            var sums = new BigInteger[n];
            var matrix = new BigInteger[n, n];
            var x = new BigInteger[n];
            foreach (var row in rows)
            {
                for (var i = 0; i < n; i++)
                {
                    x[i] = DCCGum.Scaled(row[i]);
                    sums[i] += x[i];
                    for (var j = 0; j <= i; j++) matrix[i, j] += x[i] * x[j];
                }
            }

            // A = M sum(yy^T) - sum(y) sum(y)^T, on the common integer grid.
            var divisor = m * (m - 1);
            var diag = new BigInteger[n];
            var estimates = new Decimal[n];
            var uncertainties = new Decimal[n];
            var covariance = new Decimal[n][];
            var correlation = new Decimal?[n][];
            for (var i = 0; i < n; i++)
            {
                estimates[i] = DCCGum.DivideScaled(sums[i], m);
                for (var j = 0; j <= i; j++)
                    matrix[j, i] = matrix[i, j] = m * matrix[i, j] - sums[i] * sums[j];
                diag[i] = matrix[i, i];
                uncertainties[i] = DCCGum.RootScaled(diag[i], divisor);
            }
            for (var i = 0; i < n; i++)
            {
                covariance[i] = new Decimal[n];
                correlation[i] = new Decimal?[n];
                for (var j = 0; j < n; j++)
                {
                    var entry = matrix[i, j];
                    covariance[i][j] = DCCGum.DivideScaled(entry, divisor * Scale);
                    if (covariance[i][j] == 0m && !entry.IsZero)
                        throw new OverflowException("Nonzero output covariance below Decimal range. Rescale the coordinates.");
                    var denominator = diag[i] * diag[j];
                    if (!denominator.IsZero)
                        correlation[i][j] = entry.Sign * DCCGum.RootScaled(entry * entry * Scale * Scale, denominator);
                }
            }
            var rank = Factor(matrix);
            if (rank < 0) throw new ArithmeticException("Invalid sample covariance.");
            var scores = new Ratio[rows.Count];
            for (var r = 0; r < rows.Count; r++)
            {
                for (var i = 0; i < n; i++) x[i] = m * DCCGum.Scaled(rows[r][i]) - sums[i];
                scores[r] = Score(x, matrix, diag, region);
            }
            Array.Sort(scores);
            var covered = (Int32) ((m * DCCGum.Scaled(probability) + Scale - 1) / Scale);
            var limit = scores[covered - 1];
            while (covered < rows.Count && scores[covered].CompareTo(limit) == 0) covered++;
            var factor = DCCGum.RootScaled(limit.N * (m - 1) * Scale * Scale, limit.D * m);
            return new DCCMonteCarloJointResult(rows.Count, estimates, uncertainties, covariance, correlation,
                                                rank, region, probability, factor, covered);
        }

        // lambda I - R is positive semidefinite exactly at and above the largest eigenvalue.
        private static Decimal Largest(DCCMonteCarloJointResult result)
        {
            var n = result.Estimates.Count;
            var matrix = new BigInteger[n, n];
            var low = BigInteger.Zero;
            var high = n * Scale;
            while (low < high)
            {
                var mid = (low + high) / 2;
                for (var i = 0; i < n; i++)
                    for (var j = 0; j < n; j++)
                        matrix[i, j] = (i == j ? mid : BigInteger.Zero) - DCCGum.Scaled(result.Correlation[i][j] ?? 0m);
                if (Factor(matrix) >= 0) high = mid;
                else low = mid + 1;
            }
            return DCCGum.DivideScaled(low, BigInteger.One);
        }

        /// <summary>Monitor all estimates, uncertainties, largest correlation eigenvalue and coverage factor.</summary>
        public static DCCMonteCarloJointAdaptiveResult AdaptiveMany(Func<DCCMonteCarloSampler, IReadOnlyList<Decimal>> model,
                                                                   Int32 maxBatches, UInt64 seed, Int32 significantDigits = 2,
                                                                   Decimal probability = 0.95m,
                                                                   DSIRegionKind region = DSIRegionKind.Ellipsoidal,
                                                                   DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxBatches, 11);
            ArgumentOutOfRangeException.ThrowIfLessThan(significantDigits, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(significantDigits, 2);
            CheckRegion(probability, region);
            var tail = Scale - DCCGum.Scaled(probability);
            var size = BigInteger.Max(10000, (100 * Scale + tail - 1) / tail);
            if (size * maxBatches > Int32.MaxValue) throw new ArgumentOutOfRangeException(nameof(maxBatches));
            var budget = (Int32) (size * maxBatches);
            DCCSimulationLimits.Check(budget, limits, 2);
            var random = new DCCMonteCarloSampler(seed);
            var rows = new List<Decimal[]>();
            Moments[]? stats = null;
            for (var batches = 1; ; batches++)
            {
                var start = rows.Count;
                for (var i = 0; i < (Int32) size; i++)
                {
                    var row = model(random);
                    ArgumentNullException.ThrowIfNull(row);
                    if (rows.Count == 0) DCCSimulationLimits.Check(budget, limits, row.Count);
                    rows.Add(Snapshot(row, rows.Count == 0 ? null : rows[0].Length));
                }
                var batch = JointSummary(rows.GetRange(start, (Int32) size), probability, region);
                var n = batch.Estimates.Count;
                stats ??= Enumerable.Range(0, 2 * n + 2).Select(_ => new Moments()).ToArray();
                for (var i = 0; i < n; i++)
                {
                    stats[i].Add(batch.Estimates[i]);
                    stats[i + n].Add(batch.StandardUncertainties[i]);
                }
                stats[^2].Add(Largest(batch));
                stats[^1].Add(batch.CoverageFactor);
                if (batches <= 10) continue;
                var pooled = JointSummary(rows, probability, region);
                var tolerances = pooled.StandardUncertainties.Select(u => Tolerance(u, significantDigits)).ToArray();
                var rho = Tolerance(Largest(pooled), significantDigits);
                var kappa = Tolerance(pooled.CoverageFactor, significantDigits);
                var converged = pooled.Rank == n && stats[^2].Stable(rho) && stats[^1].Stable(kappa);
                for (var i = 0; i < n; i++)
                    converged &= stats[i].Stable(tolerances[i]) && stats[i + n].Stable(tolerances[i]);
                if (converged || batches == maxBatches)
                    return new DCCMonteCarloJointAdaptiveResult(pooled, batches, converged, tolerances, rho, kappa);
            }
        }
    }

}
