using System.Globalization;
using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal static class ConformityNormal
    {
        // At |z| <= 12 the largest exponential series terms cost at most 32 digits
        // of cancellation. Beyond that point the normal tail is below 2e-33.
        internal static readonly BigInteger Scale = BigInteger.Pow(10, 72);
        private static readonly BigInteger Limit = 12 * Scale;
        private static readonly BigInteger InvRootTwoPi = Parse("398942280401432677939946059934381868475858631164934657665925829670657926");

        private static BigInteger Parse(String text) => BigInteger.Parse(text, CultureInfo.InvariantCulture);

        private static BigInteger Series(BigInteger z, Boolean integrate)
        {
            var exponent = -(z * z) / (2 * Scale);
            var sum = Scale;
            var term = Scale;
            for (var i = 1; !term.IsZero; i++)
            {
                term = term * exponent / (i * Scale);
                sum += integrate ? term / (2 * i + 1) : term;
            }
            return sum * InvRootTwoPi / Scale;
        }

        private static BigInteger Cdf(BigInteger z)
        {
            if (z <= -Limit) return BigInteger.Zero;
            if (z >= Limit) return Scale;
            return Scale / 2 + z * Series(z, true) / Scale;
        }

        // Coordinates in a call use the same integer grid.
        internal readonly record struct Bounds(BigInteger? Lower, BigInteger? Upper)
        {
            internal Boolean Contains(BigInteger x)
                => (!Lower.HasValue || x >= Lower.Value) && (!Upper.HasValue || x <= Upper.Value);

            internal Bounds Multiply(BigInteger factor) => new(Lower * factor, Upper * factor);

            internal BigInteger Probability(BigInteger mean, BigInteger u)
            {
                if (u.IsZero) return Contains(mean) ? Scale : BigInteger.Zero;
                return (Upper.HasValue ? Cdf((Upper.Value - mean) * Scale / u) : Scale) -
                       (Lower.HasValue ? Cdf((Lower.Value - mean) * Scale / u) : BigInteger.Zero);
            }
        }

        // Positive nodes and weights of the 16-point Gauss-Legendre rule, scaled by 10^29.
        private static readonly BigInteger Grid = BigInteger.Pow(10, 29);
        private static readonly (BigInteger Node, BigInteger Weight)[] Quadrature = [
            (Parse("9501250983763744018531933542"), Parse("18945061045506849628539672321")),
            (Parse("28160355077925891323046050146"), Parse("18260341504492358886676366797")),
            (Parse("45801677765722738634241944298"), Parse("16915651939500253818931207903")),
            (Parse("61787624440264374844667176405"), Parse("14959598881657673208150173055")),
            (Parse("75540440835500303389510119485"), Parse("12462897125553387205247628219")),
            (Parse("86563120238783174388046789771"), Parse("9515851168249278480992510760")),
            (Parse("94457502307323257607798841553"), Parse("6225352393864789286284383699")),
            (Parse("98940093499164993259615417345"), Parse("2715245941175409485178057246")),
        ];

        // Integrate the two disjoint error events in JCGM 106 Annex A.5.
        internal static (BigInteger Consumer, BigInteger Producer) Risks(Bounds t, Bounds a, BigInteger mean,
                                                                        BigInteger process, BigInteger measurement,
                                                                        BigInteger bias)
        {
            if (process.IsZero)
            {
                var accepted = a.Probability(mean + bias, measurement);
                return t.Contains(mean) ? (BigInteger.Zero, Scale - accepted) : (accepted, BigInteger.Zero);
            }

            // Split at discontinuities and resolve narrow measurement transitions
            // even if the measuring system is much more precise than the process.
            var cuts = new SortedSet<BigInteger>();
            void Cut(BigInteger offset)
            {
                var z = offset * Scale / process;
                if (z > -Limit && z < Limit) cuts.Add(z);
            }
            for (var i = -12; i <= 12; i += 2)
            {
                cuts.Add(i * Scale);
                if (a.Lower.HasValue) Cut(a.Lower.Value - mean - bias + i * measurement);
                if (a.Upper.HasValue) Cut(a.Upper.Value - mean - bias + i * measurement);
            }
            if (t.Lower.HasValue) Cut(t.Lower.Value - mean);
            if (t.Upper.HasValue) Cut(t.Upper.Value - mean);

            var bounds = a.Multiply(Scale);
            var tolerance = t.Multiply(Scale);
            var shift = (mean + bias) * Scale;
            var consumer = BigInteger.Zero;
            var producer = BigInteger.Zero;
            var left = -Limit;
            foreach (var right in cuts)
            {
                if (left == right) continue;
                var center = (left + right) / 2;
                var half = (right - left) / 2;
                var conforms = tolerance.Contains(mean * Scale + process * center);
                BigInteger Error(BigInteger z)
                {
                    var accepted = bounds.Probability(shift + process * z, measurement * Scale);
                    return Series(z, false) * (conforms ? Scale - accepted : accepted) / Scale;
                }
                var sum = BigInteger.Zero;
                foreach (var (node, weight) in Quadrature)
                {
                    var offset = half * node / Grid;
                    sum += weight * (Error(center - offset) + Error(center + offset));
                }
                var mass = sum * half / (Grid * Scale);
                if (conforms) producer += mass;
                else consumer += mass;
                left = right;
            }
            return (consumer, producer);
        }
    }

}
