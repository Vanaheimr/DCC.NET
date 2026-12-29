using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents a D-SI v2.3.0 correlation list (<c>si:correlationsType</c>) linking an uncertainty
    /// to correlated input quantities via correlation coefficients in <c>[-1, 1]</c>.
    /// </summary>
    public sealed record DSICorrelations
    {
        /// <summary>Gets the correlation coefficients in <c>[-1, 1]</c> (or <c>NaN</c>).</summary>
        public IReadOnlyList<Double> Values { get; }

        /// <summary>Gets the unique identifiers of the correlated quantities.</summary>
        public IReadOnlyList<String> CorrelatedQuantityIds { get; }

        /// <summary>Creates a new <see cref="DSICorrelations"/> instance.</summary>
        public DSICorrelations(IEnumerable<Double> values, IEnumerable<String> correlatedQuantityIds)
        {
            ArgumentNullException.ThrowIfNull(values);
            ArgumentNullException.ThrowIfNull(correlatedQuantityIds);

            Values                = [.. values];
            CorrelatedQuantityIds = [.. correlatedQuantityIds];

            if (Values.Count == 0 || Values.Count != CorrelatedQuantityIds.Count)
                throw new ArgumentException("Correlation values and correlated quantity IDs must be non-empty and have identical counts.");
        }

        // Retain the decimal scale from XML and mCBOR. Values remains the public
        // Double projection for compatibility. A null element represents NaN.
        internal IReadOnlyList<Decimal?>? ExactValues { get; private init; }

        internal static DSICorrelations FromDecimals(Decimal?[] values, IEnumerable<String> ids)
            => new(values.Select(value => value.HasValue ? (Double) value.Value : Double.NaN), ids)
            {
                ExactValues = values
            };

        internal XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            var tokens = ExactValues is null
                             ? Values.Select(DSIXmlFormatting.FormatDouble)
                             : ExactValues.Select(value => value.HasValue ? DSIXmlFormatting.FormatDecimal(value.Value) : "NaN");
            return new XElement(
                si + "correlations",
                new XElement(si + "valueCorrelation",     DSIXmlFormatting.JoinXmlList(tokens)),
                new XElement(si + "correlatedQuantityID", DSIXmlFormatting.JoinXmlList(CorrelatedQuantityIds)));
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DSICorrelations? correlations)
        {
            correlations = null;
            var si       = DCCSchema.SINamespace;

            var valTokens = DSIXmlFormatting.SplitXmlList(element.Element(si + "valueCorrelation")?.Value);
            var idTokens  = DSIXmlFormatting.SplitXmlList(element.Element(si + "correlatedQuantityID")?.Value);

            if (valTokens.Length == 0 || valTokens.Length != idTokens.Length)
                return false;

            var vals = new Decimal?[valTokens.Length];
            for (var i = 0; i < valTokens.Length; i++)
            {
                if (String.Equals(valTokens[i], "NaN", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!DSIXmlFormatting.TryParseDecimal(valTokens[i], out var coefficient) ||
                    coefficient is < -1m or > 1m)
                    return false;

                vals[i] = coefficient;
            }

            correlations = FromDecimals(vals, idTokens);
            return true;
        }
    }

    /// <summary>
    /// Base class for all D-SI v2.3.0 univariate measurement uncertainty statements
    /// (<c>si:measurementUncertaintyUnivariateType</c>).
    /// </summary>
    public abstract record DSIUnivariateUncertainty
    {
        /// <summary>Preserves the deprecated D-SI expandedUnc or coverageInterval spelling on round-trip.</summary>
        public Boolean IsLegacy { get; internal init; }

        /// <summary>
        /// Serializes the inner uncertainty element (<c>si:standardMU</c>, <c>si:expandedMU</c>,
        /// <c>si:coverageIntervalMU</c>, or <c>si:dependenciesMU</c>).
        /// </summary>
        public abstract XElement ToChoiceElement();

        /// <summary>
        /// Serializes the full <c>&lt;si:measurementUncertaintyUnivariate&gt;</c> wrapper element.
        /// </summary>
        public XElement ToContainerElement(String containerLocalName = "measurementUncertaintyUnivariate")
            => new(DCCSchema.SINamespace + containerLocalName, ToChoiceElement());

        /// <summary>
        /// Converts a <c>MetrologicalCBOR.NET</c> <see cref="MeasurementUncertainty"/> into the matching
        /// D-SI v2.3.0 <see cref="DSIStandardMU"/> or <see cref="DSIExpandedMU"/>.
        /// </summary>
        public static DSIUnivariateUncertainty FromMeasurementUncertainty(MeasurementUncertainty uncertainty)
        {
            var distribution = ToDSIDistribution(uncertainty.Distribution);
            var useExpanded  = (uncertainty.CoverageFactor != 1m
                                || uncertainty.HasExplicitCoverageFactor
                                || uncertainty.CoverageProbability.HasValue)
                               && uncertainty.CoverageFactor >= 1m;

            return useExpanded
                ? new DSIExpandedMU(
                    ValueExpandedMU:     uncertainty.Value,
                    CoverageFactor:      uncertainty.CoverageFactor,
                    CoverageProbability: uncertainty.CoverageProbability,
                    Distribution:        distribution,
                    DegreesOfFreedom:    uncertainty.DegreesOfFreedom)
                : new DSIStandardMU(
                    ValueStandardMU:  uncertainty.StandardUncertainty,
                    Distribution:     distribution,
                    DegreesOfFreedom: uncertainty.DegreesOfFreedom);
        }

        /// <summary>
        /// Attempts to convert this D-SI univariate uncertainty into a <c>MetrologicalCBOR.NET</c> <see cref="MeasurementUncertainty"/>.
        /// </summary>
        /// <param name="uncertainty">The converted GUM <see cref="MeasurementUncertainty"/>.</param>
        /// <param name="allowStandardFallback">
        /// When <c>true</c>, <see cref="DSICoverageIntervalMU"/> and <see cref="DSIDependenciesMU"/> (which have no symmetric k-factor representation)
        /// project their standard uncertainty <c>u</c> (<c>k = 1</c>) if available.
        /// </param>
        public virtual Boolean TryToMeasurementUncertainty(out MeasurementUncertainty uncertainty,
                                                           Boolean                    allowStandardFallback = false)
        {
            uncertainty = default;
            return false;
        }

        /// <summary>
        /// Attempts to parse a <c>&lt;si:measurementUncertaintyUnivariate&gt;</c> or <c>&lt;si:listMeasurementUncertaintyUnivariate&gt;</c> container element.
        /// </summary>
        public static Boolean TryParseContainer(XElement                                             container,
                                                [NotNullWhen(true)] out DSIUnivariateUncertainty? uncertainty)
        {
            uncertainty = null;
            if (container is null)
                return false;

            var si = DCCSchema.SINamespace;

            if ((container.Element(si + "expandedMU") ?? container.Element(si + "expandedUnc")) is { } expanded)
            {
                if (DSIExpandedMU.TryParse(expanded, out var parsedExpanded))
                {
                    uncertainty = parsedExpanded;
                    return true;
                }
                return false;
            }

            if (container.Element(si + "standardMU") is { } standard)
            {
                if (DSIStandardMU.TryParse(standard, out var parsedStandard))
                {
                    uncertainty = parsedStandard;
                    return true;
                }
                return false;
            }

            if ((container.Element(si + "coverageIntervalMU") ?? container.Element(si + "coverageInterval")) is { } interval)
            {
                if (DSICoverageIntervalMU.TryParse(interval, out var parsedInterval))
                {
                    uncertainty = parsedInterval;
                    return true;
                }
                return false;
            }

            if (container.Element(si + "dependenciesMU") is { } deps)
            {
                if (DSIDependenciesMU.TryParse(deps, out var parsedDeps))
                {
                    uncertainty = parsedDeps;
                    return true;
                }
                return false;
            }

            return false;
        }

        internal static String? ToDSIDistribution(UncertaintyDistribution distribution)
            => distribution switch
            {
                UncertaintyDistribution.Normal      => "normal",
                UncertaintyDistribution.Rectangular => "rectangular",
                UncertaintyDistribution.Triangular  => "triangular",
                UncertaintyDistribution.UShaped     => "u-shaped",
                UncertaintyDistribution.StudentT    => "student-t",
                _                                   => null
            };

        internal static UncertaintyDistribution ParseDSIDistribution(String? text)
            => text?.Trim().ToLowerInvariant() switch
            {
                "normal" or "gaussian"     => UncertaintyDistribution.Normal,
                "rectangular" or "uniform" => UncertaintyDistribution.Rectangular,
                "triangular"               => UncertaintyDistribution.Triangular,
                "u-shaped" or "arcsine"    => UncertaintyDistribution.UShaped,
                "student-t" or "t"         => UncertaintyDistribution.StudentT,
                _                          => UncertaintyDistribution.Unspecified
            };

        internal static void AppendCommonOptionalElements(XElement         target,
                                                          String?          distribution,
                                                          Decimal?         distrParameter1,
                                                          Decimal?         distrParameter2,
                                                          Double?          degreesOfFreedom,
                                                          DSICorrelations? correlations)
        {
            var si = DCCSchema.SINamespace;

            if (!String.IsNullOrWhiteSpace(distribution))
                target.Add(new XElement(si + "distribution", distribution));

            if (distrParameter1.HasValue)
                target.Add(new XElement(si + "distrParameter1", DSIXmlFormatting.FormatDecimal(distrParameter1.Value)));

            if (distrParameter2.HasValue)
                target.Add(new XElement(si + "distrParameter2", DSIXmlFormatting.FormatDecimal(distrParameter2.Value)));

            if (degreesOfFreedom.HasValue)
                target.Add(new XElement(si + "degreesOfFreedom", DSIXmlFormatting.FormatDegreesOfFreedom(degreesOfFreedom.Value)));

            if (correlations is not null)
                target.Add(correlations.ToXml());
        }
    }

    /// <summary>
    /// D-SI v2.3.0 standard measurement uncertainty (<c>si:standardMUType</c>).
    /// </summary>
    public sealed record DSIStandardMU(
        Decimal          ValueStandardMU,
        String?          Distribution           = null,
        Decimal?         DistributionParameter1 = null,
        Decimal?         DistributionParameter2 = null,
        Double?          DegreesOfFreedom       = null,
        DSICorrelations? Correlations           = null) : DSIUnivariateUncertainty
    {
        /// <inheritdoc />
        public override XElement ToChoiceElement()
        {
            if (ValueStandardMU < 0m)
                throw new InvalidOperationException("Standard measurement uncertainty must not be negative.");

            var si = DCCSchema.SINamespace;
            var el = new XElement(
                si + "standardMU",
                new XElement(si + "valueStandardMU", DSIXmlFormatting.FormatDecimal(ValueStandardMU)));

            AppendCommonOptionalElements(el, Distribution, DistributionParameter1, DistributionParameter2, DegreesOfFreedom, Correlations);
            return el;
        }

        /// <inheritdoc />
        public override Boolean TryToMeasurementUncertainty(out MeasurementUncertainty uncertainty,
                                                            Boolean                    allowStandardFallback = false)
        {
            var dof = DegreesOfFreedom is { } d && !Double.IsInfinity(d) && !Double.IsNaN(d) ? d : (Double?) null;
            uncertainty = new MeasurementUncertainty(
                Value:            ValueStandardMU,
                CoverageFactor:   null,
                Distribution:     ParseDSIDistribution(Distribution),
                DegreesOfFreedom: dof);
            return true;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DSIStandardMU? result)
        {
            result = null;
            var si = DCCSchema.SINamespace;

            if (!DSIXmlFormatting.TryParseDecimal(element.Element(si + "valueStandardMU")?.Value, out var uVal) || uVal < 0m)
                return false;

            if (!DSIXmlFormatting.TryParseOptionalDof(element.Element(si + "degreesOfFreedom")?.Value, out var dof))
                return false;

            Decimal? p1 = element.Element(si + "distrParameter1") is { } e1 && DSIXmlFormatting.TryParseDecimal(e1.Value, out var v1) ? v1 : null;
            Decimal? p2 = element.Element(si + "distrParameter2") is { } e2 && DSIXmlFormatting.TryParseDecimal(e2.Value, out var v2) ? v2 : null;

            DSICorrelations? corr = null;
            if (element.Element(si + "correlations") is { } corrEl && !DSICorrelations.TryParse(corrEl, out corr))
                return false;

            result = new DSIStandardMU(
                uVal,
                element.Element(si + "distribution")?.Value,
                p1,
                p2,
                dof,
                corr);
            return true;
        }
    }

    /// <summary>
    /// D-SI v2.3.0 expanded measurement uncertainty (<c>si:expandedMUType</c>).
    /// </summary>
    public sealed record DSIExpandedMU(
        Decimal          ValueExpandedMU,
        Decimal          CoverageFactor,
        Double?          CoverageProbability    = null,
        String?          Distribution           = null,
        Decimal?         DistributionParameter1 = null,
        Decimal?         DistributionParameter2 = null,
        Double?          DegreesOfFreedom       = null,
        DSICorrelations? Correlations           = null) : DSIUnivariateUncertainty
    {
        /// <inheritdoc />
        public override XElement ToChoiceElement()
        {
            if (ValueExpandedMU < 0m)
                throw new InvalidOperationException("Expanded measurement uncertainty must not be negative.");

            if (CoverageFactor < 1m)
                throw new InvalidOperationException("D-SI v2.3.0 expandedMU coverageFactor must be >= 1.");

            var si = DCCSchema.SINamespace;
            var el = new XElement(
                si + (IsLegacy ? "expandedUnc" : "expandedMU"),
                new XElement(si + (IsLegacy ? "uncertainty" : "valueExpandedMU"),     DSIXmlFormatting.FormatDecimal(ValueExpandedMU)),
                new XElement(si + "coverageFactor",      DSIXmlFormatting.FormatDecimal(CoverageFactor)),
                new XElement(si + "coverageProbability", DSIXmlFormatting.FormatProbability(CoverageProbability)));

            AppendCommonOptionalElements(el, Distribution, DistributionParameter1, DistributionParameter2, DegreesOfFreedom, Correlations);
            return el;
        }

        /// <inheritdoc />
        public override Boolean TryToMeasurementUncertainty(out MeasurementUncertainty uncertainty,
                                                            Boolean                    allowStandardFallback = false)
        {
            var dof  = DegreesOfFreedom is { } d && !Double.IsInfinity(d) && !Double.IsNaN(d) ? d : (Double?) null;
            var prob = CoverageProbability is { } p && p > 0.0 && p <= 1.0 ? p : (Double?) null;

            uncertainty = new MeasurementUncertainty(
                Value:               ValueExpandedMU,
                CoverageFactor:      CoverageFactor,
                CoverageProbability: prob,
                Distribution:        ParseDSIDistribution(Distribution),
                DegreesOfFreedom:    dof);
            return true;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DSIExpandedMU? result)
        {
            result = null;
            var si = DCCSchema.SINamespace;

            var legacy = element.Name == si + "expandedUnc";
            if (!DSIXmlFormatting.TryParseDecimal(element.Element(si + (legacy ? "uncertainty" : "valueExpandedMU"))?.Value, out var uVal) || uVal < 0m)
                return false;

            if (!DSIXmlFormatting.TryParseDecimal(element.Element(si + "coverageFactor")?.Value, out var kVal) || kVal < 1m)
                return false;

            if (!DSIXmlFormatting.TryParseOptionalProbability(element.Element(si + "coverageProbability")?.Value, out var prob))
                return false;

            if (!DSIXmlFormatting.TryParseOptionalDof(element.Element(si + "degreesOfFreedom")?.Value, out var dof))
                return false;

            Decimal? p1 = element.Element(si + "distrParameter1") is { } e1 && DSIXmlFormatting.TryParseDecimal(e1.Value, out var v1) ? v1 : null;
            Decimal? p2 = element.Element(si + "distrParameter2") is { } e2 && DSIXmlFormatting.TryParseDecimal(e2.Value, out var v2) ? v2 : null;

            DSICorrelations? corr = null;
            if (element.Element(si + "correlations") is { } corrEl && !DSICorrelations.TryParse(corrEl, out corr))
                return false;

            result = new DSIExpandedMU(
                uVal,
                kVal,
                prob,
                element.Element(si + "distribution")?.Value,
                p1,
                p2,
                dof,
                corr) { IsLegacy = legacy };
            return true;
        }
    }

    /// <summary>
    /// D-SI v2.3.0 coverage interval measurement uncertainty (<c>si:coverageIntervalMUType</c>),
    /// supporting asymmetric coverage intervals <c>[IntervalMin, IntervalMax]</c>.
    /// </summary>
    public sealed record DSICoverageIntervalMU(
        Decimal          ValueStandardMU,
        Decimal          IntervalMin,
        Decimal          IntervalMax,
        Double?          CoverageProbability    = null,
        String?          Distribution           = null,
        Decimal?         DistributionParameter1 = null,
        Decimal?         DistributionParameter2 = null,
        Double?          DegreesOfFreedom       = null,
        DSICorrelations? Correlations           = null) : DSIUnivariateUncertainty
    {
        /// <inheritdoc />
        public override XElement ToChoiceElement()
        {
            if (ValueStandardMU < 0m)
                throw new InvalidOperationException("Standard measurement uncertainty must not be negative.");

            var si = DCCSchema.SINamespace;
            var el = new XElement(
                si + (IsLegacy ? "coverageInterval" : "coverageIntervalMU"),
                new XElement(si + (IsLegacy ? "standardUnc" : "valueStandardMU"),     DSIXmlFormatting.FormatDecimal(ValueStandardMU)),
                new XElement(si + "intervalMin",         DSIXmlFormatting.FormatDecimal(IntervalMin)),
                new XElement(si + "intervalMax",         DSIXmlFormatting.FormatDecimal(IntervalMax)),
                new XElement(si + "coverageProbability", DSIXmlFormatting.FormatProbability(CoverageProbability)));

            AppendCommonOptionalElements(el, Distribution, DistributionParameter1, DistributionParameter2, DegreesOfFreedom, Correlations);
            return el;
        }

        /// <inheritdoc />
        public override Boolean TryToMeasurementUncertainty(out MeasurementUncertainty uncertainty,
                                                            Boolean                    allowStandardFallback = false)
        {
            if (!allowStandardFallback)
            {
                uncertainty = default;
                return false;
            }

            var dof = DegreesOfFreedom is { } d && !Double.IsInfinity(d) && !Double.IsNaN(d) ? d : (Double?) null;
            uncertainty = new MeasurementUncertainty(
                Value:            ValueStandardMU,
                CoverageFactor:   null,
                Distribution:     ParseDSIDistribution(Distribution),
                DegreesOfFreedom: dof);
            return true;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DSICoverageIntervalMU? result)
        {
            result = null;
            var si = DCCSchema.SINamespace;

            var legacy = element.Name == si + "coverageInterval";
            if (!DSIXmlFormatting.TryParseDecimal(element.Element(si + (legacy ? "standardUnc" : "valueStandardMU"))?.Value, out var uVal) || uVal < 0m)
                return false;

            if (!DSIXmlFormatting.TryParseDecimal(element.Element(si + "intervalMin")?.Value, out var minVal) ||
                !DSIXmlFormatting.TryParseDecimal(element.Element(si + "intervalMax")?.Value, out var maxVal))
            {
                return false;
            }

            if (!DSIXmlFormatting.TryParseOptionalProbability(element.Element(si + "coverageProbability")?.Value, out var prob))
                return false;

            if (!DSIXmlFormatting.TryParseOptionalDof(element.Element(si + "degreesOfFreedom")?.Value, out var dof))
                return false;

            Decimal? p1 = element.Element(si + "distrParameter1") is { } e1 && DSIXmlFormatting.TryParseDecimal(e1.Value, out var v1) ? v1 : null;
            Decimal? p2 = element.Element(si + "distrParameter2") is { } e2 && DSIXmlFormatting.TryParseDecimal(e2.Value, out var v2) ? v2 : null;

            DSICorrelations? corr = null;
            if (element.Element(si + "correlations") is { } corrEl && !DSICorrelations.TryParse(corrEl, out corr))
                return false;

            result = new DSICoverageIntervalMU(
                uVal,
                minVal,
                maxVal,
                prob,
                element.Element(si + "distribution")?.Value,
                p1,
                p2,
                dof,
                corr) { IsLegacy = legacy };
            return true;
        }
    }

    /// <summary>
    /// D-SI v2.3.0 dependency-based uncertainty propagation model (<c>si:dependenciesMUType</c>),
    /// expressing uncertainty contributions <c>c_i * u_i</c> linked to input quantity IDs.
    /// </summary>
    public sealed record DSIDependenciesMU : DSIUnivariateUncertainty
    {
        /// <summary>Gets the optional combined standard measurement uncertainty <c>u</c>.</summary>
        public Decimal? ValueStandardMU { get; }

        /// <summary>Gets optional labels for each dependency contribution.</summary>
        public IReadOnlyList<String>? Labels { get; }

        /// <summary>Gets the unique identifiers of the input quantities <c>X_i</c>.</summary>
        public IReadOnlyList<String> InputQuantityIds { get; }

        /// <summary>Gets the uncertainty contributions <c>c_i * u_i</c> in the unit of the output quantity.</summary>
        public IReadOnlyList<Decimal> ValueContributionsMU { get; }

        /// <summary>Gets the optional effective degrees of freedom.</summary>
        public Double? EffectiveDegreesOfFreedom { get; }

        /// <summary>Creates a new <see cref="DSIDependenciesMU"/> instance.</summary>
        public DSIDependenciesMU(IEnumerable<String>  inputQuantityIds,
                                 IEnumerable<Decimal> valueContributionsMU,
                                 Decimal?             valueStandardMU           = null,
                                 IEnumerable<String>? labels                    = null,
                                 Double?              effectiveDegreesOfFreedom = null)
        {
            ArgumentNullException.ThrowIfNull(inputQuantityIds);
            ArgumentNullException.ThrowIfNull(valueContributionsMU);

            InputQuantityIds          = [.. inputQuantityIds];
            ValueContributionsMU      = [.. valueContributionsMU];
            ValueStandardMU           = valueStandardMU;
            Labels                    = labels is not null ? [.. labels] : null;
            EffectiveDegreesOfFreedom = effectiveDegreesOfFreedom;

            if (InputQuantityIds.Count == 0 || InputQuantityIds.Count != ValueContributionsMU.Count)
                throw new ArgumentException("InputQuantityIds and ValueContributionsMU must be non-empty and have matching counts.");
        }

        /// <inheritdoc />
        public override XElement ToChoiceElement()
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(si + "dependenciesMU");

            if (ValueStandardMU.HasValue)
                el.Add(new XElement(si + "valueStandardMU", DSIXmlFormatting.FormatDecimal(ValueStandardMU.Value)));

            if (Labels is { Count: > 0 })
                el.Add(new XElement(si + "label", DSIXmlFormatting.JoinXmlList(Labels)));

            el.Add(new XElement(si + "inputQuantityID",     DSIXmlFormatting.JoinXmlList(InputQuantityIds)));
            el.Add(new XElement(si + "valueContributionMU", DSIXmlFormatting.JoinXmlList(ValueContributionsMU.Select(DSIXmlFormatting.FormatDecimal))));

            if (EffectiveDegreesOfFreedom.HasValue)
                el.Add(new XElement(si + "effectiveDegreesOfFreedom", DSIXmlFormatting.FormatDegreesOfFreedom(EffectiveDegreesOfFreedom.Value)));

            return el;
        }

        /// <inheritdoc />
        public override Boolean TryToMeasurementUncertainty(out MeasurementUncertainty uncertainty,
                                                            Boolean                    allowStandardFallback = false)
        {
            if (!allowStandardFallback || !ValueStandardMU.HasValue)
            {
                uncertainty = default;
                return false;
            }

            var dof = EffectiveDegreesOfFreedom is { } d && !Double.IsInfinity(d) && !Double.IsNaN(d) ? d : (Double?) null;
            uncertainty = new MeasurementUncertainty(ValueStandardMU.Value, DegreesOfFreedom: dof);
            return true;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DSIDependenciesMU? result)
        {
            result = null;
            var si = DCCSchema.SINamespace;

            var ids = DSIXmlFormatting.SplitXmlList(element.Element(si + "inputQuantityID")?.Value);
            if (!DSIXmlFormatting.TryParseDecimalList(element.Element(si + "valueContributionMU")?.Value, out var contribs) ||
                ids.Length != contribs.Length)
            {
                return false;
            }

            Decimal? uStd = null;
            if (element.Element(si + "valueStandardMU") is { } uEl)
            {
                if (!DSIXmlFormatting.TryParseDecimal(uEl.Value, out var parsedU) || parsedU < 0m)
                    return false;

                uStd = parsedU;
            }

            if (!DSIXmlFormatting.TryParseOptionalDof(element.Element(si + "effectiveDegreesOfFreedom")?.Value, out var dof))
                return false;

            var labels = element.Element(si + "label") is { } lEl ? DSIXmlFormatting.SplitXmlList(lEl.Value) : null;

            result = new DSIDependenciesMU(ids, contribs, uStd, labels, dof);
            return true;
        }
    }

    /// <summary>
    /// A single component <c>(Value, Unit)</c> within a D-SI v2.3.0 <see cref="DSICovarianceMatrix"/>.
    /// </summary>
    public readonly record struct DSICovarianceComponent(Decimal Value, DSIUnit Unit);

    /// <summary>
    /// Represents a D-SI v2.3.0 <c>n × n</c> covariance matrix (<c>si:covarianceMatrixType</c> and <c>si:covarianceMatrixXMLListType</c>).
    /// </summary>
    public sealed record DSICovarianceMatrix
    {
        /// <summary>Gets the matrix columns (left-to-right), each containing <see cref="Dimension"/> row entries (top-to-bottom).</summary>
        public IReadOnlyList<IReadOnlyList<DSICovarianceComponent>> Columns { get; }

        /// <summary>Gets the matrix dimension <c>n</c>.</summary>
        public Int32 Dimension
            => Columns.Count;

        /// <summary>Creates a validated <c>n × n</c> <see cref="DSICovarianceMatrix"/>.</summary>
        public DSICovarianceMatrix(IEnumerable<IEnumerable<DSICovarianceComponent>> columns)
        {
            ArgumentNullException.ThrowIfNull(columns);

            var cols = DCCSimulationLimits.Axis(columns).Select(c => (IReadOnlyList<DSICovarianceComponent>) [.. DCCSimulationLimits.Axis(c)]).ToArray();
            if (cols.Length == 0 || cols.Any(c => c.Count != cols.Length))
                throw new ArgumentException("A D-SI covariance matrix must be non-empty and square (n columns of n components).");

            Columns = cols;
        }

        /// <summary>
        /// Checks symmetry and positive semidefiniteness exactly, including singular matrices.
        /// Returns null if the component units cannot be compared.
        /// </summary>
        public Boolean? IsPositiveSemidefinite()
            => CovarianceCheck.PositiveSemidefinite(Columns.Select(col => col.Select(c =>
                   new CovarianceCell(DSIExactDecimal.Parse(DSIXmlFormatting.FormatDecimal(c.Value)), c.Unit.Text)
               ).ToArray()).ToArray());

        /// <summary>Serializes as <c>&lt;si:covarianceMatrix&gt;</c>.</summary>
        public XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            return new XElement(
                si + "covarianceMatrix",
                Columns.Select(col =>
                    new XElement(
                        si + "column",
                        col.Select(comp =>
                            new XElement(
                                si + "covariance",
                                new XElement(si + "value", DSIXmlFormatting.FormatDecimal(comp.Value)),
                                new XElement(si + "unit",  comp.Unit.Text))))));
        }

        /// <summary>Serializes as <c>&lt;si:covarianceMatrixXMLList&gt;</c>.</summary>
        public XElement ToXmlList()
        {
            var si = DCCSchema.SINamespace;
            return new XElement(
                si + "covarianceMatrixXMLList",
                Columns.Select(col =>
                    new XElement(
                        si + "columnXMLList",
                        new XElement(
                            si + "covarianceXMLList",
                            new XElement(si + "valueXMLList", DSIXmlFormatting.JoinXmlList(col.Select(c => DSIXmlFormatting.FormatDecimal(c.Value)))),
                            new XElement(si + "unitXMLList", col.All(c => c.Unit.Text == col[0].Unit.Text)
                                ? col[0].Unit.Text
                                : DSIXmlFormatting.JoinXmlList(col.Select(c => c.Unit.Text)))))));
        }

        /// <summary>Reads a structured D-SI covariance matrix.</summary>
        public static Boolean TryParse(XElement element, [NotNullWhen(true)] out DSICovarianceMatrix? matrix)
        {
            matrix = null;
            var si = DCCSchema.SINamespace;

            var colElements = element.Elements(si + "column").ToArray();
            if (colElements.Length == 0)
                return false;

            DCCSimulationLimits.Dimension(colElements.Length);
            var cols = new List<List<DSICovarianceComponent>>(colElements.Length);
            foreach (var colEl in colElements)
            {
                var covElements = colEl.Elements(si + "covariance").ToArray();
                if (covElements.Length != colElements.Length)
                    return false;

                var rowList = new List<DSICovarianceComponent>(covElements.Length);
                foreach (var covEl in covElements)
                {
                    var unitText = covEl.Element(si + "unit")?.Value;
                    if (!DSIXmlFormatting.TryParseDecimal(covEl.Element(si + "value")?.Value, out var val) ||
                        String.IsNullOrWhiteSpace(unitText))
                    {
                        return false;
                    }

                    rowList.Add(new DSICovarianceComponent(val, new DSIUnit(unitText)));
                }
                cols.Add(rowList);
            }

            matrix = new DSICovarianceMatrix(cols);
            return true;
        }

        /// <summary>Reads a compact XML-list D-SI covariance matrix.</summary>
        public static Boolean TryParseXmlList(XElement element, [NotNullWhen(true)] out DSICovarianceMatrix? matrix)
        {
            matrix = null;
            var si = DCCSchema.SINamespace;

            var colElements = element.Elements(si + "columnXMLList").ToArray();
            if (colElements.Length == 0)
                return false;

            DCCSimulationLimits.Dimension(colElements.Length);
            var cols = new List<List<DSICovarianceComponent>>(colElements.Length);
            foreach (var colEl in colElements)
            {
                var rowList = new List<DSICovarianceComponent>();
                foreach (var covXmlList in colEl.Elements(si + "covarianceXMLList"))
                {
                    if (!DSIXmlFormatting.TryParseDecimalList(covXmlList.Element(si + "valueXMLList")?.Value, out var vals))
                        return false;

                    DCCSimulationLimits.Dimension(rowList.Count + vals.Length);
                    var units = DSIXmlFormatting.SplitXmlList(covXmlList.Element(si + "unitXMLList")?.Value);
                    if (units.Length != vals.Length && units.Length != 1)
                        return false;

                    for (var i = 0; i < vals.Length; i++)
                    {
                        var u = units.Length == 1 ? units[0] : units[i];
                        rowList.Add(new DSICovarianceComponent(vals[i], new DSIUnit(u)));
                    }
                }

                if (rowList.Count != colElements.Length)
                    return false;

                cols.Add(rowList);
            }

            matrix = new DSICovarianceMatrix(cols);
            return true;
        }
    }

    /// <summary>
    /// Identifies the coverage region geometry for bivariate/multivariate D-SI v2.3.0 uncertainty statements.
    /// </summary>
    public enum DSIRegionKind : Byte
    {
        /// <summary>Hyper-ellipsoidal coverage region (<c>si:ellipsoidalRegionMU</c>).</summary>
        Ellipsoidal = 0,

        /// <summary>Hyper-rectangular coverage region (<c>si:rectangularRegionMU</c>).</summary>
        Rectangular = 1
    }

    /// <summary>
    /// Represents a bivariate or multivariate D-SI v2.3.0 coverage region uncertainty
    /// (<c>si:ellipsoidalRegionMUType</c> / <c>si:rectangularRegionMUType</c> and their <c>*XMLList</c> forms).
    /// </summary>
    public sealed record DSIRegionMU(
        DSIRegionKind       Kind,
        DSICovarianceMatrix CovarianceMatrix,
        Decimal             CoverageFactor,
        Double?             CoverageProbability = null,
        String?             Distribution        = null,
        Double?             DegreesOfFreedom    = null)
    {
        /// <summary>Preserves the original pre-MU region with scalar covariance fields.</summary>
        public Boolean IsLegacy { get; init; }

        internal static XElement? LegacyContainer(XElement owner)
        {
            var si     = DCCSchema.SINamespace;
            var suffix = owner.Name.LocalName == "realListXMLList" ? "XMLList" : "";
            return owner.Element(si + ("ellipsoidalRegion" + suffix)) is not null ||
                   owner.Element(si + ("rectangularRegion" + suffix)) is not null ? owner : null;
        }

        internal XElement ToContainerXml(String containerLocalName)
        {
            if (CoverageFactor < 1m)
                throw new InvalidOperationException("D-SI v2.3.0 region coverageFactor must be >= 1.");

            var si         = DCCSchema.SINamespace;
            var shape      = Kind == DSIRegionKind.Ellipsoidal ? "ellipsoidalRegion" : "rectangularRegion";
            var suffix     = containerLocalName.EndsWith("XMLList", StringComparison.Ordinal) ? "XMLList" : "";
            var regionName = shape + (IsLegacy ? suffix : "MU");
            if (IsLegacy && DegreesOfFreedom.HasValue)
                throw new InvalidOperationException("Legacy regions cannot carry degreesOfFreedom.");

            var region = new XElement(
                si + regionName,
                CovarianceMatrix.ToXml(),
                new XElement(si + "coverageFactor",      DSIXmlFormatting.FormatDecimal(CoverageFactor)),
                new XElement(si + "coverageProbability", DSIXmlFormatting.FormatProbability(CoverageProbability)));

            if (!String.IsNullOrWhiteSpace(Distribution))
                region.Add(new XElement(si + "distribution", Distribution));

            if (DegreesOfFreedom.HasValue)
                region.Add(new XElement(si + "degreesOfFreedom", DSIXmlFormatting.FormatDegreesOfFreedom(DegreesOfFreedom.Value)));

            if (IsLegacy)
                return containerLocalName == "listMeasurementUncertaintyBivariate"
                           ? new XElement(si + "listBivariateUnc", region)
                           : region;

            return new XElement(si + containerLocalName, region);
        }

        internal XElement ToXmlListContainerXml(String containerLocalName)
        {
            // A historic *RegionXMLList still uses scalar children.
            if (IsLegacy)
                return ToContainerXml(containerLocalName);

            if (CoverageFactor < 1m)
                throw new InvalidOperationException("D-SI v2.3.0 region coverageFactor must be >= 1.");

            var si         = DCCSchema.SINamespace;
            var regionName = Kind == DSIRegionKind.Ellipsoidal ? "ellipsoidalRegionMUXMLList" : "rectangularRegionMUXMLList";

            var region = new XElement(
                si + regionName,
                CovarianceMatrix.ToXmlList(),
                new XElement(si + "coverageFactorXMLList",      DSIXmlFormatting.FormatDecimal(CoverageFactor)),
                new XElement(si + "coverageProbabilityXMLList", DSIXmlFormatting.FormatProbability(CoverageProbability)));

            if (!String.IsNullOrWhiteSpace(Distribution))
                region.Add(new XElement(si + "distributionXMLList", Distribution));

            if (DegreesOfFreedom.HasValue)
                region.Add(new XElement(si + "degreesOfFreedomXMLList", DSIXmlFormatting.FormatDegreesOfFreedom(DegreesOfFreedom.Value)));

            return new XElement(si + containerLocalName, region);
        }

        internal static Boolean TryParseContainer(XElement container, [NotNullWhen(true)] out DSIRegionMU? region)
        {
            region = null;
            var si = DCCSchema.SINamespace;

            var legacy = LegacyContainer(container) is not null;
            var suffix = legacy ? (container.Name.LocalName == "realListXMLList" ? "XMLList" : "") : "MU";
            var ell    = container.Element(si + ("ellipsoidalRegion" + suffix));
            var rec    = container.Element(si + ("rectangularRegion" + suffix));
            var el  = ell ?? rec;
            if (el is null)
                return false;

            var kind = ell is not null ? DSIRegionKind.Ellipsoidal : DSIRegionKind.Rectangular;

            if (el.Element(si + "covarianceMatrix") is not { } covEl ||
                !DSICovarianceMatrix.TryParse(covEl, out var matrix)  ||
                !DSIXmlFormatting.TryParseDecimal(el.Element(si + "coverageFactor")?.Value, out var kVal) || kVal < 1m ||
                !DSIXmlFormatting.TryParseOptionalProbability(el.Element(si + "coverageProbability")?.Value, out var prob) ||
                !DSIXmlFormatting.TryParseOptionalDof(el.Element(si + "degreesOfFreedom")?.Value, out var dof))
            {
                return false;
            }

            if (legacy && dof.HasValue)
                return false;

            region = new DSIRegionMU(kind, matrix, kVal, prob, el.Element(si + "distribution")?.Value, dof) { IsLegacy = legacy };
            return true;
        }

        internal static Boolean TryParseXmlListContainer(XElement container, [NotNullWhen(true)] out DSIRegionMU? region)
        {
            region = null;
            var si = DCCSchema.SINamespace;

            var ell = container.Element(si + "ellipsoidalRegionMUXMLList");
            var rec = container.Element(si + "rectangularRegionMUXMLList");
            var el  = ell ?? rec;
            if (el is null)
                return false;

            var kind = ell is not null ? DSIRegionKind.Ellipsoidal : DSIRegionKind.Rectangular;

            if (el.Element(si + "covarianceMatrixXMLList") is not { } covEl ||
                !DSICovarianceMatrix.TryParseXmlList(covEl, out var matrix) ||
                !DSIXmlFormatting.TryParseDecimal(el.Element(si + "coverageFactorXMLList")?.Value, out var kVal) || kVal < 1m ||
                !DSIXmlFormatting.TryParseOptionalProbability(el.Element(si + "coverageProbabilityXMLList")?.Value, out var prob) ||
                !DSIXmlFormatting.TryParseOptionalDof(el.Element(si + "degreesOfFreedomXMLList")?.Value, out var dof))
            {
                return false;
            }

            region = new DSIRegionMU(kind, matrix, kVal, prob, el.Element(si + "distributionXMLList")?.Value, dof);
            return true;
        }
    }

}
