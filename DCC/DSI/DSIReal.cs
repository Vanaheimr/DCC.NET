using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 scalar real measurement quantity (<c>si:real</c> / <c>si:realQuantityType</c>).
    /// </summary>
    public sealed record DSIReal(
        Decimal                   Value,
        DSIUnit                   Unit,
        String?                   UniqueId         = null,
        String?                   Label            = null,
        DSIQuantityKindPid?       QuantityKind     = null,
        DSIUnitPid?               UnitPid          = null,
        Int32?                    SignificantDigit = null,
        DateTimeOffset?           DateTime         = null,
        DSIUnivariateUncertainty? Uncertainty      = null) : IDSIQuantity
    {
        /// <summary>Preserve the SI_Format.xsd row spelling measurementUncertaintyUnivaraite.</summary>
        public Boolean LegacyRowWrapper { get; init; }

        /// <summary>The XML element name <c>si:real</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "real";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <inheritdoc />
        public XElement ToXml()
            => ToXml(includeUnit: true);

        internal XElement ToXml(Boolean includeUnit)
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (!String.IsNullOrWhiteSpace(UniqueId))
                el.Add(new XElement(si + "uniqueID", UniqueId));

            if (!String.IsNullOrWhiteSpace(Label))
                el.Add(new XElement(si + "label", Label));

            if (QuantityKind.HasValue)
                el.Add(QuantityKind.Value.ToXml("quantityType"));

            el.Add(new XElement(si + "value", DSIXmlFormatting.FormatDecimal(Value)));

            if (includeUnit)
                el.Add(new XElement(si + "unit", Unit.Text));

            if (UnitPid.HasValue)
                el.Add(UnitPid.Value.ToXml("unitPid"));

            if (SignificantDigit.HasValue)
                el.Add(new XElement(si + "significantDigit", SignificantDigit.Value.ToString(CultureInfo.InvariantCulture)));

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            if (Uncertainty is not null)
                el.Add(Uncertainty.IsLegacy
                           ? Uncertainty.ToChoiceElement()
                           : Uncertainty.ToContainerElement(LegacyRowWrapper ? "measurementUncertaintyUnivaraite" : "measurementUncertaintyUnivariate"));

            return el;
        }

        /// <summary>
        /// Creates a <see cref="DSIReal"/> from a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/>,
        /// preserving exact decimal scale, SI prefix, unit, and GUM measurement uncertainty.
        /// </summary>
        public static DSIReal FromMetrologicalValue(MetrologicalValue   value,
                                                    String?             uniqueId         = null,
                                                    String?             label            = null,
                                                    DSIQuantityKindPid? quantityKind     = null,
                                                    DSIUnitPid?         unitPid          = null,
                                                    Int32?              significantDigit = null,
                                                    DateTimeOffset?     dateTime         = null)
        {
            if (value.IsEmpty)
                throw new ArgumentException("Cannot convert an empty MetrologicalValue without a unit of measure.", nameof(value));

            var effectiveQuantityKind = quantityKind ?? InferQuantityKind(value.Unit);
            var dsiUnit               = DSIUnit.FromMetrological(value.Unit, value.Prefix);
            var dsiUncertainty        = value.Uncertainty.HasValue
                                            ? DSIUnivariateUncertainty.FromMeasurementUncertainty(value.Uncertainty.Value)
                                            : null;

            return new DSIReal(
                Value:            value.Value,
                Unit:             dsiUnit,
                UniqueId:         uniqueId,
                Label:            label,
                QuantityKind:     effectiveQuantityKind,
                UnitPid:          unitPid,
                SignificantDigit: significantDigit,
                DateTime:         dateTime,
                Uncertainty:      dsiUncertainty);
        }

        /// <summary>
        /// Implicitly converts a <see cref="MetrologicalValue"/> into a <see cref="DSIReal"/>.
        /// </summary>
        public static implicit operator DSIReal(MetrologicalValue value)
            => FromMetrologicalValue(value);

        /// <summary>
        /// Attempts to convert this <see cref="DSIReal"/> into a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/>.
        /// Multi-prefix compound D-SI units (such as <c>\milli\volt\kilo\ohm\tothe{-1}</c>) are automatically normalized.
        /// </summary>
        /// <param name="value">The resulting <see cref="MetrologicalValue"/>.</param>
        /// <param name="allowStandardUncertaintyFallback">
        /// When <c>true</c>, asymmetric <see cref="DSICoverageIntervalMU"/> or <see cref="DSIDependenciesMU"/>
        /// uncertainties project their standard uncertainty <c>u</c>.
        /// </param>
        public Boolean TryToMetrologicalValue([NotNullWhen(true)] out MetrologicalValue value,
                                              Boolean                                   allowStandardUncertaintyFallback = false)
        {
            value = default;
            if (DSIXmlFormatting.IsNegativeZero(Value))
                return false;

            if (!TryProject(out value, allowStandardUncertaintyFallback))
                return false;
            if (value.Uncertainty is { } mu && DSIXmlFormatting.IsNegativeZero(mu.Value))
            {
                value = default;
                return false;
            }
            return true;
        }

        private Boolean TryProject([NotNullWhen(true)] out MetrologicalValue value, Boolean allowStandardUncertaintyFallback)
        {
            value = default;

            MeasurementUncertainty? mu = null;
            if (Uncertainty is not null)
            {
                if (!Uncertainty.TryToMeasurementUncertainty(out var convertedMu, allowStandardUncertaintyFallback))
                    return false;

                mu = convertedMu;
            }

            return Unit.TryCreateMetrologicalValue(Value, mu, out value, QuantityKind);
        }

        /// <summary>
        /// Checks metrological compatibility between this certified <see cref="DSIReal"/> quantity and a live
        /// <see cref="MetrologicalValue"/> reading (e.g. received via CBOR Tag 44252), taking SI prefixes and
        /// expanded uncertainties into account: <c>|x_live - x_cert| &lt;= sqrt((k * u_cert)^2 + (k * u_live)^2)</c>.
        /// </summary>
        /// <param name="liveReading">The live metrological reading to verify against this certificate value.</param>
        /// <param name="coverageFactor">The coverage factor <c>k</c> used when combining standard uncertainties (default: <c>2</c>).</param>
        public Boolean IsCompatibleWith(MetrologicalValue liveReading, Decimal coverageFactor = 2m)
        {
            if (liveReading.IsEmpty || coverageFactor <= 0m)
                return false;

            if (!TryProject(out var certMv, allowStandardUncertaintyFallback: true))
                return false;

            if (!certMv.TryToBaseUnit(out var certBase) || !liveReading.TryToBaseUnit(out var liveBase))
                return false;

            if (certBase.Unit != liveBase.Unit)
                return false;

            var diff   = Math.Abs(liveBase.Value - certBase.Value);
            var uCert  = certBase.Uncertainty?.StandardUncertainty ?? 0m;
            var uLive  = liveBase.Uncertainty?.StandardUncertainty ?? 0m;

            if (uCert == 0m && uLive == 0m)
                return diff == 0m;

            // If only certificate carries an explicit expanded uncertainty and live reading has no uncertainty, compare directly against U_cert
            if (uLive == 0m && certBase.Uncertainty is { } cu && (cu.CoverageFactor != 1m || cu.HasExplicitCoverageFactor))
                return diff <= cu.Value;

            var combinedExpanded = (Decimal) Math.Sqrt((Double) (uCert * uCert + uLive * uLive)) * coverageFactor;
            return diff <= combinedExpanded;
        }

        /// <summary>
        /// Parses a <c>&lt;si:real&gt;</c> element.
        /// </summary>
        public static DSIReal Parse(XElement element)
            => TryParse(element, out var result)
                   ? result
                   : throw new FormatException("Invalid D-SI v2.3.0 <si:real> element.");

        /// <summary>
        /// Attempts to parse a <c>&lt;si:real&gt;</c> element (optionally inheriting <paramref name="inheritedListUnit"/>
        /// and <paramref name="inheritedListUncertainty"/> when inside a <c>&lt;si:realList&gt;</c>).
        /// </summary>
        public static Boolean TryParse(XElement                            element,
                                       [NotNullWhen(true)] out DSIReal?    result,
                                       DSIUnit?                            inheritedListUnit        = null,
                                       DSIUnivariateUncertainty?           inheritedListUncertainty = null,
                                       DSIQuantityKindPid?                 inheritedQuantityKind    = null,
                                       DSIUnitPid?                         inheritedUnitPid         = null,
                                       Int32?                              inheritedSignificantDigit = null)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si = DCCSchema.SINamespace;

            if (!DSIXmlFormatting.TryParseDecimal(element.Element(si + "value")?.Value, out var val))
                return false;

            var unitText = element.Element(si + "unit")?.Value;
            DSIUnit? unit = !String.IsNullOrWhiteSpace(unitText)
                                ? new DSIUnit(unitText)
                                : inheritedListUnit;

            if (unit is null)
                return false;

            Int32? sigDigit = inheritedSignificantDigit;
            if (element.Element(si + "significantDigit") is { } sigEl)
            {
                if (!Int32.TryParse(sigEl.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSig))
                    return false;

                sigDigit = parsedSig;
            }

            DateTimeOffset? dt = null;
            if (element.Element(si + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;

                dt = parsedDt;
            }

            var uncertainty = inheritedListUncertainty;
            var choices = element.Elements().Where(e => e.Name == si + "measurementUncertaintyUnivariate" ||
                                                       e.Name == si + "measurementUncertaintyUnivaraite" ||
                                                       e.Name == si + "expandedUnc" || e.Name == si + "coverageInterval").ToArray();
            if (choices.Length > 1)
                return false;
            if (choices.Length == 1)
            {
                var muEl = choices[0].Name.LocalName is "expandedUnc" or "coverageInterval" ? element : choices[0];
                if (!DSIUnivariateUncertainty.TryParseContainer(muEl, out var parsedMu))
                    return false;

                uncertainty = parsedMu;
            }

            result = new DSIReal(
                Value:            val,
                Unit:             unit,
                UniqueId:         element.Element(si + "uniqueID")?.Value,
                Label:            element.Element(si + "label")?.Value,
                QuantityKind:     DSIQuantityKindPid.TryReadFrom(element, "quantityType") ?? inheritedQuantityKind,
                UnitPid:          DSIUnitPid.TryReadFrom(element, "unitPid") ?? inheritedUnitPid,
                SignificantDigit: sigDigit,
                DateTime:         dt,
                Uncertainty:      uncertainty)
            {
                LegacyRowWrapper = choices.FirstOrDefault()?.Name == si + "measurementUncertaintyUnivaraite"
            };

            return true;
        }

        private static DSIQuantityKindPid? InferQuantityKind(UnitExpression unit)
        {
            if (unit == UnitOfMeasure.VoltAmpere)
                return DSIQuantityKindPid.QUDTApparentPower;

            if (unit == UnitOfMeasure.VoltAmpereReactive)
                return DSIQuantityKindPid.QUDTReactivePower;

            return null;
        }
    }

}
