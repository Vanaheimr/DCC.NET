using System.Globalization;
using System.Numerics;
using static org.GraphDefined.Vanaheimr.DCC.ConformityNormal;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Inclusive limits in a common coordinate unit. Omit one side for a one-sided requirement.</summary>
    public sealed record DCCConformityLimits(Decimal? Lower = null, Decimal? Upper = null)
    {
        internal Boolean Contains(Decimal x) => (!Lower.HasValue || x >= Lower) && (!Upper.HasValue || x <= Upper);

        internal Bounds ToBounds() => new(Lower.HasValue ? DCCGum.Scaled(Lower.Value) : null,
                                          Upper.HasValue ? DCCGum.Scaled(Upper.Value) : null);
    }

    /// <summary>Binary decision and posterior probabilities for one measured item under JCGM 106 sections 7–9.</summary>
    public sealed record DCCConformityResult(Boolean Accepted, Decimal ConformanceProbability)
    {
        /// <summary>Probability of nonconformance given the measurement information.</summary>
        public Decimal NonconformanceProbability => 1m - ConformanceProbability;

        /// <summary>Specific false acceptance probability, applicable only to an accepted item.</summary>
        public Decimal? SpecificConsumerRisk => Accepted ? NonconformanceProbability : null;

        /// <summary>Specific false rejection probability, applicable only to a rejected item.</summary>
        public Decimal? SpecificProducerRisk => Accepted ? null : ConformanceProbability;
    }

    /// <summary>Bounds on the conformance probability inferred from an interval without assuming a distribution.</summary>
    public sealed record DCCConformanceBounds(Boolean Accepted, Decimal MinimumProbability, Decimal MaximumProbability);

    /// <summary>Unconditional process probabilities. Consumer and producer risks are the joint probabilities
    /// of false acceptance and false rejection respectively, over all items.</summary>
    public sealed record DCCGlobalRisks(Decimal ConformanceProbability, Decimal AcceptanceProbability,
                                        Decimal ConsumerRisk, Decimal ProducerRisk);

    /// <summary>JCGM 106 binary decision rule. Tolerance limits apply to the property, acceptance limits to the reading.</summary>
    public sealed class DCCConformity
    {
        private static readonly BigInteger Unit = BigInteger.Pow(10, 28);

        /// <summary>Permissible property values.</summary>
        public DCCConformityLimits Tolerance { get; }

        /// <summary>Measured values leading to acceptance.</summary>
        public DCCConformityLimits Acceptance { get; }

        /// <summary>Use simple acceptance by default or supply separate, possibly asymmetric acceptance limits.</summary>
        public DCCConformity(DCCConformityLimits tolerance, DCCConformityLimits? acceptance = null)
        {
            ArgumentNullException.ThrowIfNull(tolerance);
            acceptance ??= tolerance;
            if ((!tolerance.Lower.HasValue && !tolerance.Upper.HasValue) ||
                tolerance.Lower > tolerance.Upper || acceptance.Lower > acceptance.Upper ||
                tolerance.Lower.HasValue != acceptance.Lower.HasValue || tolerance.Upper.HasValue != acceptance.Upper.HasValue)
                throw new ArgumentException("Expected ordered limits on matching sides of the tolerance and acceptance intervals.");
            Tolerance = tolerance;
            Acceptance = acceptance;
        }

        /// <summary>Positive width narrows acceptance. Negative width widens it (guarded rejection).</summary>
        public static DCCConformity Guarded(DCCConformityLimits tolerance, Decimal width)
        {
            ArgumentNullException.ThrowIfNull(tolerance);
            Decimal Shift(Decimal edge, Boolean lower)
            {
                var exact = DCCGum.Scaled(edge) + (lower ? 1 : -1) * DCCGum.Scaled(width);
                var result = DCCGum.DivideScaled(exact, 1);
                if (DCCGum.Scaled(result) != exact) throw new OverflowException("Acceptance limit exceeds Decimal precision.");
                return result;
            }
            return new(tolerance, new(tolerance.Lower is { } lo ? Shift(lo, true) : null,
                                      tolerance.Upper is { } hi ? Shift(hi, false) : null));
        }

        internal static Decimal Probability(BigInteger numerator, BigInteger denominator)
            => DCCGum.DivideScaled(numerator * Unit, denominator);

        /// <summary>Measurement capability index (section 7.6) for a two-sided tolerance and positive standard uncertainty.</summary>
        public Decimal MeasurementCapabilityIndex(Decimal measurementStandardUncertainty)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(measurementStandardUncertainty, 0m);
            if (Tolerance.Lower is not { } lo || Tolerance.Upper is not { } hi)
                throw new InvalidOperationException("The capability index requires two tolerance limits.");
            var width = DCCGum.Scaled(hi) - DCCGum.Scaled(lo);
            var index = DCCGum.DivideScaled(width * Unit, 4 * DCCGum.Scaled(measurementStandardUncertainty));
            if (index == 0m && !width.IsZero) throw new OverflowException("Capability index below Decimal range.");
            return index;
        }

        /// <summary>Section 7.5. A contained interval guarantees at least its coverage probability.
        /// A disjoint interval leaves at most the complementary probability. Partial overlap alone gives no bound.</summary>
        public DCCConformanceBounds AssessInterval(Decimal measuredValue, Decimal lower, Decimal upper, Decimal probability)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(lower, upper);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probability, 0m);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(probability, 1m);
            var contained = Tolerance.Contains(lower) && Tolerance.Contains(upper);
            var disjoint = upper < Tolerance.Lower || lower > Tolerance.Upper;
            return new(Acceptance.Contains(measuredValue), contained ? probability : 0m, disjoint ? 1m - probability : 1m);
        }

        /// <summary>Assess a D-SI coverageIntervalMU in the stated limit unit without inferring a density.</summary>
        public DCCConformanceBounds AssessIntervalReading(DSIReal reading, DSIUnit limitUnit)
        {
            ArgumentNullException.ThrowIfNull(reading);
            ArgumentNullException.ThrowIfNull(limitUnit);
            if (reading.Unit.Text != limitUnit.Text || reading.Uncertainty is not DSICoverageIntervalMU mu ||
                mu.CoverageProbability is not Double p || !Double.IsFinite(p))
                throw new ArgumentException("Expected a matching unit and a coverage interval with known probability.");
            var probability = Decimal.Parse(p.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            return AssessInterval(reading.Value, mu.IntervalMin, mu.IntervalMax, probability);
        }

        /// <summary>Use a normal distribution for the property conditional on the measurement.
        /// The posterior mean defaults to the measured value. Zero uncertainty denotes a point mass.</summary>
        public DCCConformityResult AssessNormal(Decimal measuredValue, Decimal standardUncertainty, Decimal? estimate = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(standardUncertainty);
            var p = Tolerance.ToBounds().Probability(DCCGum.Scaled(estimate ?? measuredValue), DCCGum.Scaled(standardUncertainty));
            return new(Acceptance.Contains(measuredValue), Probability(p, Scale));
        }

        private static Decimal Expanded(DCCConformityLimits tolerance, Decimal estimate, Decimal expanded, Decimal k)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(expanded);
            ArgumentOutOfRangeException.ThrowIfLessThan(k, 1m);
            // Multiply limits and estimate by k to avoid rounding u = U/k before standardization.
            var factor = DCCGum.Scaled(k);
            var p = tolerance.ToBounds().Multiply(factor).Probability(DCCGum.Scaled(estimate) * factor,
                                                                      DCCGum.Scaled(expanded) * Unit);
            return Probability(p, Scale);
        }

        /// <summary>Assess a normal D-SI standardMU or expandedMU in the stated limit unit.</summary>
        public DCCConformityResult AssessNormalReading(DSIReal reading, DSIUnit limitUnit)
        {
            ArgumentNullException.ThrowIfNull(reading);
            ArgumentNullException.ThrowIfNull(limitUnit);
            if (reading.Unit.Text != limitUnit.Text) throw new ArgumentException("Reading and limit units differ.");
            return reading.Uncertainty switch {
                DSIStandardMU { Distribution: "normal" } s => AssessNormal(reading.Value, s.ValueStandardMU),
                DSIExpandedMU { Distribution: "normal" } e => new(Acceptance.Contains(reading.Value),
                    Expanded(Tolerance, reading.Value, e.ValueExpandedMU, e.CoverageFactor)),
                _ => throw new ArgumentException("Expected an explicitly normal standardMU or expandedMU.", nameof(reading))
            };
        }

        /// <summary>Assess an existing MPE decision assuming a normal error distribution and the stated expansion factor.</summary>
        public static DCCConformityResult AssessMpeNormal(DCCMpeConformityResult result, Decimal coverageFactor)
        {
            ArgumentNullException.ThrowIfNull(result);
            var limit = result.MaximumPermissibleError;
            ArgumentOutOfRangeException.ThrowIfNegative(limit);
            return new(result.IsCompliant, Expanded(new(-limit, limit), result.MeasuredError,
                                                     result.ExpandedUncertainty, coverageFactor));
        }

        /// <summary>Use a uniform posterior over the given support, including a point mass for equal bounds.</summary>
        public DCCConformityResult AssessRectangular(Decimal measuredValue, Decimal minimum, Decimal maximum)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(minimum, maximum);
            if (minimum == maximum) return AssessNormal(measuredValue, 0m, minimum);
            var lo = Decimal.Max(minimum, Tolerance.Lower ?? minimum);
            var hi = Decimal.Min(maximum, Tolerance.Upper ?? maximum);
            return new(Acceptance.Contains(measuredValue), hi <= lo ? 0m :
                Probability(DCCGum.Scaled(hi) - DCCGum.Scaled(lo), DCCGum.Scaled(maximum) - DCCGum.Scaled(minimum)));
        }

        /// <summary>Use equally weighted posterior draws, for example from a nonlinear Monte Carlo model.</summary>
        public DCCConformityResult AssessSamples(Decimal measuredValue, IEnumerable<Decimal> samples, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(samples);
            Int64 total = 0, conforming = 0;
            foreach (var sample in DCCSimulationLimits.Samples(samples, limits))
            {
                total++;
                if (Tolerance.Contains(sample)) conforming++;
            }
            if (total == 0) throw new ArgumentException("Expected posterior samples.", nameof(samples));
            return new(Acceptance.Contains(measuredValue), Probability(conforming, total));
        }

        /// <summary>JCGM 106 Annex A.5 with a normal process and independent additive normal measurement error.
        /// Bias is the expected measured value minus the property value. Results are rounded to 18 decimal places.</summary>
        public DCCGlobalRisks GlobalNormal(Decimal mean, Decimal processStandardUncertainty,
                                          Decimal measurementStandardUncertainty, Decimal bias = 0m)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(processStandardUncertainty);
            ArgumentOutOfRangeException.ThrowIfNegative(measurementStandardUncertainty);
            var t = Tolerance.ToBounds();
            var center = DCCGum.Scaled(mean);
            var process = DCCGum.Scaled(processStandardUncertainty);
            var pc = t.Probability(center, process);
            var (consumer, producer) = Risks(t, Acceptance.ToBounds(), center, process,
                                              DCCGum.Scaled(measurementStandardUncertainty), DCCGum.Scaled(bias));
            static Decimal Rounded(BigInteger x) => Decimal.Round(Probability(x, Scale), 18);
            return new(Rounded(pc), Rounded(pc + consumer - producer), Rounded(consumer), Rounded(producer));
        }

        /// <summary>Estimate unconditional probabilities from paired property and measurement draws.</summary>
        public DCCGlobalRisks GlobalSamples(IEnumerable<(Decimal Property, Decimal Measurement)> pairs, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(pairs);
            Int64 total = 0, conforming = 0, accepted = 0, consumer = 0, producer = 0;
            foreach (var (property, measurement) in DCCSimulationLimits.Samples(pairs, limits, paired: true))
            {
                total++;
                var c = Tolerance.Contains(property);
                var a = Acceptance.Contains(measurement);
                if (c) conforming++;
                if (a) accepted++;
                if (!c && a) consumer++;
                if (c && !a) producer++;
            }
            if (total == 0) throw new ArgumentException("Expected process and measurement pairs.", nameof(pairs));
            return new(Probability(conforming, total), Probability(accepted, total),
                       Probability(consumer, total), Probability(producer, total));
        }
    }

}
