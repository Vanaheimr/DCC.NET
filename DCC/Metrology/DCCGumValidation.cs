using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Endpoint comparison under JCGM 101 section 8.1. Agreement alone does not establish convergence.</summary>
    public sealed record DCCGumIntervalComparison(Decimal GumLower, Decimal GumUpper,
                                                  Decimal LowerEndpointDifference, Decimal UpperEndpointDifference,
                                                  Decimal NumericalTolerance, Boolean IntervalsAgree);

    /// <summary>Outcome of the adaptive validation for the stated probability and interval choice.</summary>
    public enum DCCGumValidationStatus
    {
        /// <summary>At least one simulation statistic has not stabilized within the budget.</summary>
        Inconclusive,
        /// <summary>Both endpoint differences are within the numerical tolerance.</summary>
        Validated,
        /// <summary>The simulation stabilized and at least one endpoint difference exceeds the tolerance.</summary>
        NotValidated
    }

    /// <summary>Both scalar results and the comparison using the pooled Monte Carlo standard uncertainty.</summary>
    public sealed record DCCGumValidationResult(Decimal Estimate, DCCGumResult GumResult,
                                               DCCMonteCarloAdaptiveResult MonteCarloResult,
                                               DCCGumIntervalComparison Comparison)
    {
        /// <summary>Only a converged simulation can establish agreement or disagreement.</summary>
        public DCCGumValidationStatus Status
            => !MonteCarloResult.Converged ? DCCGumValidationStatus.Inconclusive
             : Comparison.IntervalsAgree ? DCCGumValidationStatus.Validated : DCCGumValidationStatus.NotValidated;

        /// <summary>True only for a converged and favourable comparison.</summary>
        public Boolean IsValidated => Status == DCCGumValidationStatus.Validated;
    }

    public sealed partial class DCCGum
    {
        /// <summary>
        /// Validate a scalar GUM estimate and its expanded uncertainty against the same model sampled
        /// adaptively at one fifth of the comparison tolerance (JCGM 101 sections 8.1 and 8.2).
        /// The caller selects the coverage factor for the given probability and uses one output unit.
        /// </summary>
        public static DCCGumValidationResult ValidateWithMonteCarlo(Decimal estimate, DCCGumResult gumResult,
                                                                   Func<DCCMonteCarloSampler, Decimal> model,
                                                                   Decimal probability, Int32 maxBatches, UInt64 seed,
                                                                   Int32 significantDigits = 2,
                                                                   DCCMonteCarloInterval interval = DCCMonteCarloInterval.Symmetric,
                                                                   DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(gumResult);
            var run = DCCMonteCarlo.AdaptiveCore(model, maxBatches, seed, significantDigits, probability, interval,
                                                  forValidation: true, limits);
            var mc = run.Result;
            var comparison = Compare(estimate, gumResult.ExpandedUncertainty, mc.Lower, mc.Upper,
                                     mc.StandardUncertainty, significantDigits);
            return new DCCGumValidationResult(estimate, gumResult, run, comparison);
        }

        /// <summary>
        /// Compare a D-SI expandedMU and a coverageIntervalMU with matching units and probabilities.
        /// The XML alone cannot establish that the simulation met the section 8.2 stopping criterion.
        /// </summary>
        public static DCCGumIntervalComparison CompareIntervals(DSIReal gum, DSIReal monteCarlo, Int32 significantDigits = 2)
        {
            ArgumentNullException.ThrowIfNull(gum);
            ArgumentNullException.ThrowIfNull(monteCarlo);
            if (gum.Unit.Text != monteCarlo.Unit.Text ||
                gum.Uncertainty is not DSIExpandedMU g || g.ValueExpandedMU < 0 || g.CoverageFactor < 1 ||
                monteCarlo.Uncertainty is not DSICoverageIntervalMU mc || mc.ValueStandardMU < 0 ||
                mc.IntervalMin > mc.IntervalMax || g.CoverageProbability is not (> 0 and < 1) ||
                g.CoverageProbability != mc.CoverageProbability)
                throw new ArgumentException("Expected ordered D-SI intervals with the same unit and coverage probability.");
            ArgumentOutOfRangeException.ThrowIfLessThan(significantDigits, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(significantDigits, 2);
            return Compare(gum.Value, g.ValueExpandedMU, mc.IntervalMin, mc.IntervalMax, mc.ValueStandardMU, significantDigits);
        }

        private static DCCGumIntervalComparison Compare(Decimal estimate, Decimal expanded, Decimal lower, Decimal upper,
                                                         Decimal standard, Int32 digits)
        {
            // Keep equations (19) and (20) exact across large offsets until the verdict is known.
            var lo = Scaled(estimate) - Scaled(expanded);
            var hi = Scaled(estimate) + Scaled(expanded);
            var dl = BigInteger.Abs(lo - Scaled(lower));
            var dh = BigInteger.Abs(hi - Scaled(upper));
            var delta = DCCMonteCarlo.Tolerance(standard, digits);
            return new DCCGumIntervalComparison(DivideScaled(lo, 1), DivideScaled(hi, 1),
                                                 DivideScaled(dl, 1), DivideScaled(dh, 1), delta,
                                                 dl <= Scaled(delta) && dh <= Scaled(delta));
        }
    }

}
