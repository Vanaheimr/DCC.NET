using System.Globalization;
using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>First-order uncertainty of one output. No distribution or coverage probability is inferred.</summary>
    public sealed class DCCGumResult
    {
        internal BigInteger Moment { get; }

        /// <summary>Combined variance rounded to Decimal. Throws if outside its nonzero range.</summary>
        public Decimal Variance => DCCGum.ToDecimal(Moment);

        /// <summary>Exact variance in invariant decimal notation, including values below 1e-28.</summary>
        public String ExactVariance => DCCGum.Format(Moment);

        /// <summary>Combined standard uncertainty.</summary>
        public Decimal StandardUncertainty { get; }

        /// <summary>Expanded uncertainty, rounded independently of the standard uncertainty.</summary>
        public Decimal ExpandedUncertainty { get; }

        /// <summary>Positive coverage factor applied to the standard uncertainty.</summary>
        public Decimal CoverageFactor { get; }

        internal DCCGumResult(BigInteger moment, Decimal k)
        {
            Moment              = moment;
            CoverageFactor      = k;
            StandardUncertainty = DCCGum.Root(moment, 1m);
            ExpandedUncertainty = DCCGum.Root(moment, k);
        }
    }

    /// <summary>Joint results in Jacobian row order, including all cross-covariances.</summary>
    public sealed class DCCGumOutputs
    {
        private readonly BigInteger[,] moments;

        /// <summary>One result per Jacobian row.</summary>
        public IReadOnlyList<DCCGumResult> Outputs { get; }

        /// <summary>Output covariance rounded to Decimal. Throws if outside its nonzero range.</summary>
        public Decimal Covariance(Int32 i, Int32 j) => DCCGum.ToDecimal(moments[i, j]);

        /// <summary>Exact output covariance in invariant decimal notation.</summary>
        public String ExactCovariance(Int32 i, Int32 j) => DCCGum.Format(moments[i, j]);

        internal DCCGumOutputs(BigInteger[,] moments, Decimal k)
        {
            this.moments = moments;
            Outputs = Enumerable.Range(0, moments.GetLength(0)).Select(i => new DCCGumResult(moments[i, i], k)).ToArray();
        }
    }

    /// <summary>First-order GUM propagation for a fixed input covariance in the caller's coordinate units.</summary>
    public sealed partial class DCCGum
    {
        // Each Decimal is an integer divided by S. U has denominator S^3 (u_i r_ij u_j)
        // and J U J^T has denominator S^5. Cancellation is exact even beyond Decimal range.
        private static readonly BigInteger S = BigInteger.Pow(10, 28);
        private static readonly BigInteger Denominator = BigInteger.Pow(S, 5);
        private static readonly BigInteger MaxCoefficient = (BigInteger.One << 96) - 1;
        private readonly BigInteger[,] matrix;

        private DCCGum(Int32 dimension) => matrix = new BigInteger[dimension, dimension];

        internal static BigInteger Scaled(Decimal value)
        {
            var bits = Decimal.GetBits(value);
            var coefficient = ((BigInteger) (UInt32) bits[2] << 64) |
                              ((BigInteger) (UInt32) bits[1] << 32) | (UInt32) bits[0];
            return (value < 0 ? -coefficient : coefficient) * BigInteger.Pow(10, 28 - value.Scale);
        }

        /// <summary>Use the D-SI entries as stated. Include any unit conversion in the sensitivities.</summary>
        public static DCCGum FromCovariance(DSICovarianceMatrix covariance)
        {
            ArgumentNullException.ThrowIfNull(covariance);
            if (covariance.Columns.Any(col => col.Any(c => c.Unit is null)) || covariance.IsPositiveSemidefinite() != true)
                throw new ArgumentException("Expected a symmetric positive semidefinite covariance in compatible units.", nameof(covariance));

            var result = new DCCGum(covariance.Dimension);
            for (var i = 0; i < covariance.Dimension; i++)
                for (var j = 0; j < covariance.Dimension; j++)
                    result.matrix[i, j] = Scaled(covariance.Columns[i][j].Value) * S * S;
            return result;
        }

        /// <summary>Form diag(u) R diag(u). Validate R before any zero uncertainty can mask an invalid correlation.</summary>
        public static DCCGum FromCorrelations(IReadOnlyList<Decimal> standardUncertainties,
                                              IReadOnlyList<IReadOnlyList<Decimal>> correlations)
        {
            var r = ValidateCorrelations(standardUncertainties, correlations);
            var n = r.Dimension;
            var u = standardUncertainties.Select(Scaled).ToArray();
            var result = new DCCGum(n);
            for (var i = 0; i < n; i++)
                for (var j = 0; j < n; j++)
                    result.matrix[i, j] = u[i] * Scaled(r.Columns[i][j].Value) * u[j];
            return result;
        }

        internal static DSICovarianceMatrix ValidateCorrelations(IReadOnlyList<Decimal> standardUncertainties,
                                                                  IReadOnlyList<IReadOnlyList<Decimal>> correlations)
        {
            ArgumentNullException.ThrowIfNull(standardUncertainties);
            ArgumentNullException.ThrowIfNull(correlations);
            var n = standardUncertainties.Count;
            DCCSimulationLimits.Dimension(n);
            if (n == 0 || standardUncertainties.Any(x => x < 0) || correlations.Count != n ||
                correlations.Any(row => row is null || row.Count != n))
                throw new ArgumentException("Expected non-negative standard uncertainties and a matching square matrix.");

            var r = new DSICovarianceMatrix(correlations.Select(row => row.Select(x => new DSICovarianceComponent(x, @"\one"))));
            // Unit diagonal and PSD imply |r_ij| <= 1.
            if (Enumerable.Range(0, n).Any(i => r.Columns[i][i].Value != 1m) || r.IsPositiveSemidefinite() != true)
                throw new ArgumentException("Invalid correlation matrix.", nameof(correlations));
            return r;
        }

        /// <summary>Propagate one row of signed sensitivity coefficients.</summary>
        public DCCGumResult Propagate(IReadOnlyList<Decimal> sensitivities, Decimal coverageFactor = 2m)
            => PropagateMany([sensitivities], coverageFactor).Outputs[0];

        /// <summary>Propagate a Jacobian (one row per output) as J U J^T.</summary>
        public DCCGumOutputs PropagateMany(IReadOnlyList<IReadOnlyList<Decimal>> jacobian, Decimal coverageFactor = 2m)
            => new(Moments(jacobian, coverageFactor), coverageFactor);

        internal BigInteger[,] Moments(IReadOnlyList<IReadOnlyList<Decimal>> jacobian, Decimal coverageFactor)
        {
            ArgumentNullException.ThrowIfNull(jacobian);
            DCCSimulationLimits.Dimension(jacobian.Count);
            var n = matrix.GetLength(0);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(coverageFactor, 0m);
            if (jacobian.Count == 0 || jacobian.Any(row => row is null || row.Count != n))
                throw new ArgumentException("Expected one sensitivity per input and at least one output.", nameof(jacobian));

            var rows = jacobian.Select(row => row.Select(Scaled).ToArray()).ToArray();
            var moments = new BigInteger[rows.Length, rows.Length];
            for (var i = 0; i < rows.Length; i++)
            {
                var weighted = new BigInteger[n];
                for (var j = 0; j < n; j++)
                    for (var k = 0; k < n; k++)
                        weighted[j] += matrix[j, k] * rows[i][k];

                for (var j = 0; j <= i; j++)
                {
                    for (var k = 0; k < n; k++)
                        moments[i, j] += weighted[k] * rows[j][k];
                    moments[j, i] = moments[i, j];
                }
            }
            return moments;
        }

        internal static String Format(BigInteger moment)
        {
            var digits = BigInteger.Abs(moment).ToString(CultureInfo.InvariantCulture).PadLeft(141, '0');
            return (moment.Sign < 0 ? "-" : "") + digits.Insert(digits.Length - 140, ".").TrimEnd('0').TrimEnd('.');
        }

        internal static Decimal ToDecimal(BigInteger moment)
        {
            var value = Decimal.Parse(Format(moment), CultureInfo.InvariantCulture);
            return value == 0 && !moment.IsZero ? throw new OverflowException("Covariance below Decimal range.") : value;
        }

        // Keep the segment span as a common denominator through cancellation.
        internal static Decimal Interpolate(Decimal left, Decimal right, Decimal offset, Decimal span)
        {
            var numerator = Scaled(left) * (Scaled(span) - Scaled(offset)) + Scaled(right) * Scaled(offset);
            return DivideScaled(numerator, Scaled(span));
        }

        // The numerator already includes a factor of 10^28.
        internal static Decimal DivideScaled(BigInteger numerator, BigInteger denominator)
        {
            var magnitude = BigInteger.Abs(numerator);
            for (var scale = 28; scale >= 0; scale--)
            {
                var coefficient = BigInteger.DivRem(magnitude, denominator, out var remainder);
                if (2 * remainder > denominator || 2 * remainder == denominator && !coefficient.IsEven) coefficient++;
                if (coefficient <= MaxCoefficient)
                    return Pack(coefficient, scale, numerator.Sign < 0);
                denominator *= 10;
            }
            throw new OverflowException("Result exceeds Decimal range.");
        }

        private static Decimal Pack(BigInteger coefficient, Int32 scale, Boolean negative)
        {
            while (scale > 0 && coefficient % 10 == 0)
            {
                coefficient /= 10;
                scale--;
            }
            return new Decimal((Int32) (UInt32) (coefficient & UInt32.MaxValue),
                               (Int32) (UInt32) ((coefficient >> 32) & UInt32.MaxValue),
                               (Int32) (UInt32) (coefficient >> 64), negative, (Byte) scale);
        }

        // Round sqrt(moment / S^5) * k / span once, even for non-terminating interpolation weights.
        internal static Decimal Root(BigInteger moment, Decimal k, Decimal span = 1m)
        {
            if (moment.IsZero) return 0m;
            if (moment.Sign < 0) throw new ArithmeticException("Negative propagated variance.");
            var numerator = moment * BigInteger.Pow(Scaled(k), 2) * S * S;
            var denominator = Denominator * BigInteger.Pow(Scaled(span), 2);
            return RootScaled(numerator, denominator);
        }

        // The radicand already includes a factor of 10^56.
        internal static Decimal RootScaled(BigInteger numerator, BigInteger denominator)
        {
            var floor = SqrtFloor(numerator / denominator);
            for (var scale = 28; scale >= 0; scale--)
            {
                var rounded = floor;
                var compare = (4 * numerator).CompareTo(BigInteger.Pow(2 * floor + 1, 2) * denominator);
                if (compare > 0 || compare == 0 && !floor.IsEven) rounded++;
                if (rounded.IsZero && !numerator.IsZero) throw new OverflowException("Uncertainty below Decimal range.");
                if (rounded <= MaxCoefficient) return Pack(rounded, scale, false);
                floor /= 10;
                denominator *= 100;
            }
            throw new OverflowException("Uncertainty exceeds Decimal range.");
        }

        internal static BigInteger SqrtFloor(BigInteger square)
        {
            var floor = BigInteger.One << (Int32) ((square.GetBitLength() + 1) / 2);
            while (floor > 0)
            {
                var next = (floor + square / floor) >> 1;
                if (next >= floor) break;
                floor = next;
            }
            return floor;
        }
    }

}
