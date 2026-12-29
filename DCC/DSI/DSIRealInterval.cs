using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 real-valued interval (<c>si:realInterval</c> / <c>si:realIntervalType</c>),
    /// supporting inclusive and exclusive lower and upper boundaries.
    /// </summary>
    public sealed record DSIRealInterval(
        Decimal             LowerBound,
        Decimal             UpperBound,
        DSIUnit             Unit,
        Boolean             LowerBoundInclusive = true,
        Boolean             UpperBoundInclusive = true,
        String?             Label               = null,
        DSIUnitPid?         UnitPid             = null,
        DSIQuantityKindPid? QuantityKind        = null,
        DateTimeOffset?     DateTime            = null) : IDSIQuantity
    {
        /// <summary>The XML element name <c>si:realInterval</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "realInterval";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>
        /// Determines whether the given numeric value (expressed in the same <see cref="Unit"/>) lies within this interval.
        /// </summary>
        public Boolean Contains(Decimal candidate)
        {
            var lowerOk = LowerBoundInclusive ? candidate >= LowerBound : candidate > LowerBound;
            var upperOk = UpperBoundInclusive ? candidate <= UpperBound : candidate < UpperBound;
            return lowerOk && upperOk;
        }

        /// <summary>
        /// Determines whether a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/> lies within this interval,
        /// automatically converting SI prefixes if needed.
        /// </summary>
        public Boolean Contains(MetrologicalValue candidate)
        {
            if (candidate.IsEmpty)
                return false;

            if (!Unit.TryCreateMetrologicalValue(LowerBound, null, out var lowerMv, QuantityKind) ||
                !Unit.TryCreateMetrologicalValue(UpperBound, null, out var upperMv, QuantityKind))
            {
                return false;
            }

            if (!lowerMv.TryToBaseUnit(out var lowerBase) ||
                !upperMv.TryToBaseUnit(out var upperBase) ||
                !candidate.TryToBaseUnit(out var candBase))
            {
                return false;
            }

            if (candBase.Unit != lowerBase.Unit)
                return false;

            var lowerOk = LowerBoundInclusive ? candBase.Value >= lowerBase.Value : candBase.Value > lowerBase.Value;
            var upperOk = UpperBoundInclusive ? candBase.Value <= upperBase.Value : candBase.Value < upperBase.Value;
            return lowerOk && upperOk;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si      = DCCSchema.SINamespace;
            var el      = new XElement(XmlName);
            var minName = LowerBoundInclusive ? "valueLowerBoundIncluded" : "valueLowerBoundExcluded";
            var maxName = UpperBoundInclusive ? "valueUpperBoundIncluded" : "valueUpperBoundExcluded";

            if (!String.IsNullOrWhiteSpace(Label))
                el.Add(new XElement(si + "label", Label));

            el.Add(new XElement(si + minName, DSIXmlFormatting.FormatDecimal(LowerBound)));
            el.Add(new XElement(si + maxName, DSIXmlFormatting.FormatDecimal(UpperBound)));
            el.Add(new XElement(si + "unit",  Unit.Text));

            if (UnitPid.HasValue)
                el.Add(UnitPid.Value.ToXml("unitPid"));

            if (QuantityKind.HasValue)
                el.Add(QuantityKind.Value.ToXml("quantityType"));

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:realInterval&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                                   element,
                                       [NotNullWhen(true)] out DSIRealInterval? result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si = DCCSchema.SINamespace;

            var minIncEl = element.Element(si + "valueLowerBoundIncluded");
            var minExcEl = element.Element(si + "valueLowerBoundExcluded");
            var minEl    = minIncEl ?? minExcEl;

            var maxIncEl = element.Element(si + "valueUpperBoundIncluded");
            var maxExcEl = element.Element(si + "valueUpperBoundExcluded");
            var maxEl    = maxIncEl ?? maxExcEl;

            var unitText = element.Element(si + "unit")?.Value;

            if (minEl is null || maxEl is null || String.IsNullOrWhiteSpace(unitText) ||
                !DSIXmlFormatting.TryParseDecimal(minEl.Value, out var lower) ||
                !DSIXmlFormatting.TryParseDecimal(maxEl.Value, out var upper))
            {
                return false;
            }

            DateTimeOffset? dt = null;
            if (element.Element(si + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;

                dt = parsedDt;
            }

            result = new DSIRealInterval(
                LowerBound:          lower,
                UpperBound:          upper,
                Unit:                new DSIUnit(unitText),
                LowerBoundInclusive: minIncEl is not null,
                UpperBoundInclusive: maxIncEl is not null,
                Label:               element.Element(si + "label")?.Value,
                UnitPid:             DSIUnitPid.TryReadFrom(element, "unitPid"),
                QuantityKind:        DSIQuantityKindPid.TryReadFrom(element, "quantityType"),
                DateTime:            dt);

            return true;
        }
    }

}
