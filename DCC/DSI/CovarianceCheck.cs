using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace org.GraphDefined.Vanaheimr.DCC
{

    // Keep the exponent separate so comparing distant orders of magnitude does
    // not require constructing a huge power of ten. Null denotes an unknown value.
    internal readonly partial record struct DSIExactDecimal(BigInteger N, BigInteger Exponent)
    {
        [GeneratedRegex(@"^[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)\z")]
        internal static partial Regex DecimalPattern();

        internal static DSIExactDecimal? Parse(String? value, Int32 shift = 0)
        {
            if (String.IsNullOrEmpty(value))
                return null;
            DCCSimulationLimits.NumericToken(value);
            var parts = value.Split(['e', 'E']);
            if (parts.Length > 2 || !DecimalPattern().IsMatch(parts[0]))
                return null;
            BigInteger power = 0;
            if (parts.Length == 2 && !BigInteger.TryParse(parts[1], NumberStyles.AllowLeadingSign,
                                                          CultureInfo.InvariantCulture, out power))
                return null;
            var dot = parts[0].IndexOf('.');
            var scale = dot < 0 ? 0 : parts[0].Length - dot - 1;
            var n = BigInteger.Parse(parts[0].Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
            return new DSIExactDecimal(n, power + shift - scale);
        }

        internal DSIExactDecimal Times(DSIExactDecimal other)
            => new(N * other.N, Exponent + other.Exponent);

        internal Int32 Order(DSIExactDecimal other)
        {
            if (N.Sign != other.N.Sign || N.IsZero)
                return N.Sign.CompareTo(other.N.Sign);
            var x = BigInteger.Abs(N).ToString(CultureInfo.InvariantCulture);
            var y = BigInteger.Abs(other.N).ToString(CultureInfo.InvariantCulture);
            var delta = Exponent + x.Length - other.Exponent - y.Length;
            return N.Sign * (delta.IsZero ? Math.Sign(String.CompareOrdinal(x.PadRight(y.Length, '0'), y.PadRight(x.Length, '0')))
                                          : delta.Sign);
        }
    }

    internal readonly record struct CovarianceCell(DSIExactDecimal? Value, String? Unit);

    internal static partial class CovarianceCheck
    {
        [GeneratedRegex(@"^((?:\\(?:quecto|ronto|yocto|zepto|atto|femto|pico|nano|micro|milli|centi|deci|deca|hecto|kilo|mega|giga|tera|peta|exa|zetta|ronna|yotta|quetta))?\\[a-zA-Z]+)\\tothe\{2\}\z")]
        private static partial Regex SquareUnit();

        private static String? Coordinate(String unit)
            => unit == @"\one" ? "" : SquareUnit().Match(unit) is { Success: true } match ? match.Groups[1].Value : null;

        private static Boolean Compatible(String a, String b, String c)
        {
            if (a == b && b == c) return true;
            return Coordinate(a) is { } x && Coordinate(b) is { } y && (x + y == c || y + x == c);
        }

        private static DSIExactDecimal Canonical(DSIExactDecimal value, BigInteger shift)
        {
            if (value.N.IsZero) return value;
            var digits = value.N.ToString(CultureInfo.InvariantCulture);
            var trimmed = digits.TrimEnd('0');
            return new DSIExactDecimal(BigInteger.Parse(trimmed, CultureInfo.InvariantCulture),
                                       value.Exponent + digits.Length - trimmed.Length - shift);
        }

        internal static Boolean? PositiveSemidefinite(CovarianceCell[][] columns)
        {
            var n = columns.Length;
            // Scaling each coordinate (both its row and its column) by a positive
            // power of ten preserves PSD even when the original scales are far apart.
            var shifts = new BigInteger[n];
            for (var i = 0; i < n; i++)
            {
                if (columns[i][i].Value is not { } diagonal || diagonal.N.IsZero) continue;
                var digits = BigInteger.Abs(diagonal.N).ToString(CultureInfo.InvariantCulture).Length;
                shifts[i] = (diagonal.Exponent + digits) / 2;
            }
            var values = new DSIExactDecimal[n, n];
            BigInteger? min = null, max = null;
            for (var i = 0; i < n; i++)
            {
                var a = columns[i][i].Unit;
                for (var j = 0; j < n; j++)
                {
                    var cell = columns[i][j];
                    var b = columns[j][j].Unit;
                    if (cell.Value is not { } value || String.IsNullOrEmpty(a) || String.IsNullOrEmpty(b) ||
                        String.IsNullOrEmpty(cell.Unit) || !Compatible(a, b, cell.Unit))
                        return null;
                    var v = Canonical(value, shifts[i] + shifts[j]);
                    values[i, j] = v;
                    if (v.N.IsZero) continue;
                    if (min is null || v.Exponent < min) min = v.Exponent;
                    if (max is null || v.Exponent > max) max = v.Exponent;
                }
            }
            if (min is null) return true;
            for (var i = 0; i < n; i++)
                for (var j = 0; j < i; j++)
                    if (values[i, j].Order(values[j, i]) != 0) return false;

            // Only expand the relative scale. A shared exponent can be arbitrarily large.
            if (max - min > 4096) return null;
            var matrix = new BigInteger[n, n];
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    var v = values[i, j];
                    if (!v.N.IsZero)
                        matrix[i, j] = v.N * BigInteger.Pow(10, (Int32) (v.Exponent - min.Value));
                }
            }
            return Eliminate(matrix, n);
        }

        // Fraction-free Bareiss elimination on a private lower triangle. Each
        // residual block is a positive multiple of a Schur complement. Skip zero
        // rows without changing the last nonzero divisor, including after rank loss.
        private static Boolean Eliminate(BigInteger[,] matrix, Int32 n)
        {
            var previous = BigInteger.One;
            for (var k = 0; k < n; k++)
            {
                var pivot = matrix[k, k];
                if (pivot.Sign < 0) return false;
                if (pivot.IsZero)
                {
                    for (var i = k + 1; i < n; i++)
                        if (!matrix[i, k].IsZero) return false;
                    continue;
                }
                for (var i = k + 1; i < n; i++)
                {
                    for (var j = k + 1; j <= i; j++)
                        matrix[i, j] = (pivot * matrix[i, j] - matrix[i, k] * matrix[j, k]) / previous;
                }
                previous = pivot;
            }
            return true;
        }
    }

}
