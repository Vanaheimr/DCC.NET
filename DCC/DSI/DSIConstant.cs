using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 fundamental physical or mathematical constant (<c>si:constant</c> / <c>si:constantQuantityType</c>).
    /// </summary>
    public sealed record DSIConstant(
        Decimal             Value,
        DSIUnit             Unit,
        String?             UniqueId               = null,
        String?             Label                  = null,
        DSIQuantityKindPid? QuantityKind           = null,
        DSIUnitPid?         UnitPid                = null,
        Int32?              SignificantDigit       = null,
        DateTimeOffset?     DateTime               = null,
        Decimal?            ValueStandardMU        = null,
        String?             Distribution           = null,
        Decimal?            DistributionParameter1 = null,
        Decimal?            DistributionParameter2 = null,
        Double?             DegreesOfFreedom       = null,
        DSICorrelations?    Correlations           = null) : IDSIQuantity
    {
        /// <summary>The historic si:uncertainty field, independent of si:valueStandardMU.</summary>
        public Decimal? LegacyUncertainty { get; init; }

        /// <summary>The XML element name <c>si:constant</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "constant";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>
        /// Attempts to convert this constant into a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/>.
        /// </summary>
        public Boolean TryToMetrologicalValue([NotNullWhen(true)] out MetrologicalValue value)
        {
            MeasurementUncertainty? mu = null;
            if ((ValueStandardMU ?? LegacyUncertainty) is { } standard)
            {
                var dof = DegreesOfFreedom is { } d && !Double.IsInfinity(d) && !Double.IsNaN(d) ? d : (Double?) null;
                mu = new MeasurementUncertainty(
                    Value:            standard,
                    Distribution:     DSIUnivariateUncertainty.ParseDSIDistribution(Distribution),
                    DegreesOfFreedom: dof);
            }

            return Unit.TryCreateMetrologicalValue(Value, mu, out value, QuantityKind);
        }

        /// <inheritdoc />
        public XElement ToXml()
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
            el.Add(new XElement(si + "unit",  Unit.Text));

            if (UnitPid.HasValue)
                el.Add(UnitPid.Value.ToXml("unitPid"));

            if (SignificantDigit.HasValue)
                el.Add(new XElement(si + "significantDigit", SignificantDigit.Value.ToString(CultureInfo.InvariantCulture)));

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            if (LegacyUncertainty.HasValue)
                el.Add(new XElement(si + "uncertainty", DSIXmlFormatting.FormatDecimal(LegacyUncertainty.Value)));
            if (ValueStandardMU.HasValue)
                el.Add(new XElement(si + "valueStandardMU", DSIXmlFormatting.FormatDecimal(ValueStandardMU.Value)));

            DSIUnivariateUncertainty.AppendCommonOptionalElements(
                el,
                Distribution,
                DistributionParameter1,
                DistributionParameter2,
                DegreesOfFreedom,
                Correlations);

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:constant&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                               element,
                                       [NotNullWhen(true)] out DSIConstant? result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si       = DCCSchema.SINamespace;
            var unitText = element.Element(si + "unit")?.Value;

            if (String.IsNullOrWhiteSpace(unitText) ||
                !DSIXmlFormatting.TryParseDecimal(element.Element(si + "value")?.Value, out var val))
            {
                return false;
            }

            Int32? sigDigit = null;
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

            Decimal? legacy = null;
            if (element.Element(si + "uncertainty") is { } legacyEl)
            {
                if (!DSIXmlFormatting.TryParseDecimal(legacyEl.Value, out var parsedLegacy) || parsedLegacy < 0m)
                    return false;

                legacy = parsedLegacy;
            }

            Decimal? uStd = null;
            if (element.Element(si + "valueStandardMU") is { } uEl)
            {
                if (!DSIXmlFormatting.TryParseDecimal(uEl.Value, out var parsedU) || parsedU < 0m)
                    return false;

                uStd = parsedU;
            }

            if (!DSIXmlFormatting.TryParseOptionalDof(element.Element(si + "degreesOfFreedom")?.Value, out var dof))
                return false;

            Decimal? p1 = element.Element(si + "distrParameter1") is { } e1 && DSIXmlFormatting.TryParseDecimal(e1.Value, out var v1) ? v1 : null;
            Decimal? p2 = element.Element(si + "distrParameter2") is { } e2 && DSIXmlFormatting.TryParseDecimal(e2.Value, out var v2) ? v2 : null;

            DSICorrelations? corr = null;
            if (element.Element(si + "correlations") is { } corrEl && !DSICorrelations.TryParse(corrEl, out corr))
                return false;

            result = new DSIConstant(
                Value:                  val,
                Unit:                   new DSIUnit(unitText),
                UniqueId:               element.Element(si + "uniqueID")?.Value,
                Label:                  element.Element(si + "label")?.Value,
                QuantityKind:           DSIQuantityKindPid.TryReadFrom(element, "quantityType"),
                UnitPid:                DSIUnitPid.TryReadFrom(element, "unitPid"),
                SignificantDigit:       sigDigit,
                DateTime:               dt,
                ValueStandardMU:        uStd,
                Distribution:           element.Element(si + "distribution")?.Value,
                DistributionParameter1: p1,
                DistributionParameter2: p2,
                DegreesOfFreedom:       dof,
                Correlations:           corr) { LegacyUncertainty = legacy };

            return true;
        }
    }

}
