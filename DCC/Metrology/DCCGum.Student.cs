using System.Globalization;
using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{
    public sealed partial class DCCGum
    {
        private static readonly BigInteger Grid = BigInteger.Pow(10, 108);
        private static readonly BigInteger Pi = BigInteger.Parse(
            "3141592653589793238462643383279502884197169399375105820974944592307816406286",
            CultureInfo.InvariantCulture) * BigInteger.Pow(10, 33);

        private static BigInteger Atan(BigInteger x)
        {
            if (x > Grid) return Pi / 2 - Atan(Grid * Grid / x);
            var y = x * Grid / (Grid + SqrtFloor(Grid * Grid + x * x));
            var sum = BigInteger.Zero;
            var term = y;
            for (var i = 1; !term.IsZero; i += 2)
            {
                sum += term / i;
                term = -term * y * y / (Grid * Grid);
            }
            return 2 * sum;
        }

        // Substitute x = sqrt(n) tan(theta) and integrate cos(theta)^(n-1) by parts.
        private static BigInteger Central(BigInteger x, Int32 n)
        {
            var square = n * Grid * Grid;
            var d = square + x * x;
            var odd = n % 2 != 0;
            var sine = x * Grid / SqrtFloor(d);
            var sum = odd ? Atan(x * Grid / SqrtFloor(square)) : sine;
            var term = odd ? x * SqrtFloor(square) * Grid / d : sine;
            if (odd && n >= 3) sum += term;
            for (var i = odd ? 3 : 2; i < n; i += 2)
            {
                term = term * (i - 1) * square / (i * d);
                sum += term;
            }
            return odd ? sum * 2 * Grid / Pi : sum;
        }

        // Integrate the binomial density on [0,14] for n >= 512, or the Gaussian
        // limit for n=0. The omitted two-sided tail is smaller than 1e-32.
        private static BigInteger Integral(BigInteger x, BigInteger n)
        {
            var term = Grid;
            var sum = Grid;
            for (var i = 1; !term.IsZero; i++)
            {
                var a = n.IsZero ? BigInteger.One : n + 2 * i - 1;
                var b = n.IsZero ? BigInteger.One : n;
                term = -term * x * x * a / (2 * i * b * Grid * Grid);
                sum += term / (2 * i + 1);
            }
            return x * sum / Grid;
        }

        private static void CheckDegrees(Decimal? degrees)
        {
            if (degrees is < 1m or > 10000000000000000000000000000m)
                throw new ArgumentOutOfRangeException(nameof(degrees), "Expected degrees in [1, 1e28] or null for infinity.");
        }

        /// <summary>
        /// Two-sided Student-t coverage factor, rounded to 16 fractional places.
        /// Truncate degrees per JCGM 100 G.6.4. Use null for the normal limit.
        /// </summary>
        public static Decimal StudentFactor(Decimal probability, Decimal? degreesOfFreedom)
        {
            CheckDegrees(degreesOfFreedom);
            return Factor(probability, new BigInteger(degreesOfFreedom ?? 0m));
        }

        private static Decimal Factor(Decimal probability, BigInteger n)
        {
            if (probability is < .000000000001m or > .999999999999m)
                throw new ArgumentOutOfRangeException(nameof(probability), "Expected central probability in [1e-12, 1 - 1e-12].");

            var series = n.IsZero || n >= 512;
            var target = (series ? Integral(14 * Grid, n) : Grid) * Scaled(probability) / S;
            Boolean Below(BigInteger x) => (series ? Integral(x, n) : Central(x, (Int32) n)) < target;

            var step = BigInteger.Pow(10, 92);
            var lo = BigInteger.Zero;
            var hi = BigInteger.Pow(10, 16);
            while (Below(hi * step))
            {
                if (hi >= (series ? 8 : BigInteger.Pow(10, 12)) * BigInteger.Pow(10, 16))
                    throw new ArithmeticException("Student-t quantile not bracketed.");
                hi *= 2;
            }
            while (hi - lo > 1)
            {
                var mid = (lo + hi) / 2;
                if (Below(mid * step)) lo = mid;
                else hi = mid;
            }
            return Pack(Below((lo + hi) * step / 2) ? hi : lo, 16, false);
        }
    }
}
