using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{
    /// <summary>One input in covariance order. Each cross term is split equally for attribution.</summary>
    public sealed record DCCGumContribution(Decimal Sensitivity,
                                            Decimal StandardUncertainty,
                                            Decimal SignedContribution,
                                            String ExactDiagonalVariance,
                                            String ExactAllocatedVariance,
                                            Decimal? Fraction);

    /// <summary>One nonzero covariance and its full signed cross term, with zero-based input indices.</summary>
    public sealed record DCCGumPair(Int32 First, Int32 Second, String ExactCovariance,
                                    Decimal Correlation, String ExactCrossTerm);

    /// <summary>Effective and truncated degrees for central coverage. Null denotes infinity.</summary>
    public sealed record DCCGumCoverage(Decimal Probability,
                                        IReadOnlyList<Decimal?> DegreesOfFreedom,
                                        Decimal? EffectiveDegreesOfFreedom,
                                        Decimal? TableDegreesOfFreedom);

    /// <summary>First-order uncertainty budget. Fixed k implies no coverage probability.</summary>
    public sealed record DCCGumBudget(DCCGumResult Result,
                                      IReadOnlyList<DCCGumContribution> Inputs,
                                      IReadOnlyList<DCCGumPair> Pairs,
                                      DCCGumCoverage? Coverage);

    public sealed partial class DCCGum
    {
        /// <summary>
        /// Attribute variance to the signed sensitivities in input order. Fractions may be negative
        /// and are null for zero total variance. Exact variance fields retain all decimal places.
        /// </summary>
        public DCCGumBudget Budget(IReadOnlyList<Decimal> sensitivities, Decimal coverageFactor = 2m)
            => BuildBudget(sensitivities, coverageFactor, null, 0m);

        /// <summary>
        /// Estimate central coverage per JCGM 100 G.6.4 for independent contributions.
        /// Pass one degree per input or null for a known variance. All-known budgets
        /// may include correlations and use the normal limit.
        /// </summary>
        public DCCGumBudget BudgetForProbability(IReadOnlyList<Decimal> sensitivities,
                                                 IReadOnlyList<Decimal?> degreesOfFreedom,
                                                 Decimal probability = .95m)
        {
            ArgumentNullException.ThrowIfNull(degreesOfFreedom);
            if (degreesOfFreedom.Count != matrix.GetLength(0))
                throw new ArgumentException("Expected one degree per input.", nameof(degreesOfFreedom));
            return BuildBudget(sensitivities, 1m, degreesOfFreedom.ToArray(), probability);
        }

        private DCCGumBudget BuildBudget(IReadOnlyList<Decimal> sensitivities, Decimal k,
                                         Decimal?[]? degrees, Decimal probability)
        {
            ArgumentNullException.ThrowIfNull(sensitivities);
            var n = matrix.GetLength(0);
            if (sensitivities.Count != n)
                throw new ArgumentException("Expected one sensitivity per input.", nameof(sensitivities));

            var coefficients = sensitivities.ToArray();
            var c = coefficients.Select(Scaled).ToArray();
            var result = Propagate(coefficients, k);
            var diagonal = Enumerable.Range(0, n).Select(i => c[i] * c[i] * matrix[i, i]).ToArray();
            var allocated = diagonal.ToArray();
            var pairs = new List<DCCGumPair>();
            var correlated = false;
            for (var i = 0; i < n; i++)
            {
                for (var j = i + 1; j < n; j++)
                {
                    if (matrix[i, j].IsZero) continue;
                    var half = c[i] * c[j] * matrix[i, j];
                    allocated[i] += half;
                    allocated[j] += half;
                    correlated |= !half.IsZero;
                    var rho = RootScaled(matrix[i, j] * matrix[i, j] * S * S, matrix[i, i] * matrix[j, j]);
                    pairs.Add(new DCCGumPair(i, j, Format(matrix[i, j] * S * S),
                                             matrix[i, j].Sign * rho, Format(2 * half)));
                }
            }

            var inputs = Enumerable.Range(0, n).Select(i => new DCCGumContribution(
                coefficients[i], Root(matrix[i, i] * S * S, 1m),
                (c[i].Sign < 0 ? -1m : 1m) * Root(diagonal[i], 1m),
                Format(diagonal[i]), Format(allocated[i]),
                result.Moment.IsZero ? null : DivideScaled(allocated[i] * S, result.Moment)
            )).ToArray();

            if (degrees is null) return new DCCGumBudget(result, inputs, pairs.AsReadOnly(), null);
            if (result.Moment.IsZero)
                throw new ArgumentException("Effective degrees require positive output variance.");

            // Sum squared diagonal moments / degrees as an exact rational. Truncating
            // the rounded estimate could select a higher row in the Student table.
            var numerator = BigInteger.Zero;
            var denominator = BigInteger.One;
            for (var i = 0; i < n; i++)
            {
                CheckDegrees(degrees[i]);
                if (degrees[i] is not Decimal degree || diagonal[i].IsZero) continue;
                var d = Scaled(degree);
                numerator = numerator * d + diagonal[i] * diagonal[i] * S * denominator;
                denominator *= d;
            }
            if (!numerator.IsZero && correlated)
                throw new ArgumentException("Welch-Satterthwaite requires independent active contributions.");

            var total = result.Moment * result.Moment * denominator;
            var table = numerator.IsZero ? BigInteger.Zero : total / numerator;
            var coverage = new DCCGumCoverage(probability, Array.AsReadOnly(degrees),
                                               numerator.IsZero ? null : DivideScaled(total * S, numerator),
                                               numerator.IsZero ? null : (Decimal) table);
            return new DCCGumBudget(new DCCGumResult(result.Moment, Factor(probability, table)),
                                    inputs, pairs.AsReadOnly(), coverage);
        }
    }
}
