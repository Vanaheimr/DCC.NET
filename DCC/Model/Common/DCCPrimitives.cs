using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents the common XML reference attributes (<c>dcc:referenceAttributeGroup</c>: <c>id</c>, <c>refId</c>, <c>refType</c>).
    /// </summary>
    public sealed record DCCReferenceAttributes
    {
        /// <summary>Gets the optional XML <c>id</c> (<c>xs:ID</c>).</summary>
        public String? Id { get; }

        /// <summary>Gets optional <c>refId</c> references (<c>xs:IDREFS</c>).</summary>
        public IReadOnlyList<String> RefIds { get; }

        /// <summary>Gets optional <c>refType</c> semantic tokens (<c>dcc:refTypesType</c>).</summary>
        public IReadOnlyList<String> RefTypes { get; }

        /// <summary>Gets a value indicating whether any attribute is populated.</summary>
        public Boolean IsEmpty
            => String.IsNullOrWhiteSpace(Id) && RefIds.Count == 0 && RefTypes.Count == 0;

        /// <summary>Creates a <see cref="DCCReferenceAttributes"/> instance.</summary>
        public DCCReferenceAttributes(String?              id       = null,
                                      IEnumerable<String>? refIds   = null,
                                      IEnumerable<String>? refTypes = null)
        {
            Id       = String.IsNullOrWhiteSpace(id) ? null : id.Trim();
            RefIds   = refIds   is not null ? [.. refIds.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim())]   : [];
            RefTypes = refTypes is not null ? [.. refTypes.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim())] : [];
        }

        /// <summary>Creates attributes containing a single <c>refType</c> (and optional <c>id</c>).</summary>
        public static DCCReferenceAttributes WithRefType(String refType, String? id = null)
            => new(id, null, [refType]);

        internal void WriteTo(XElement element, Boolean allowRefType = true)
        {
            if (!String.IsNullOrWhiteSpace(Id))
                element.SetAttributeValue("id", Id);

            if (RefIds.Count > 0)
                element.SetAttributeValue("refId", DSIXmlFormatting.JoinXmlList(RefIds));

            if (allowRefType && RefTypes.Count > 0)
                element.SetAttributeValue("refType", DSIXmlFormatting.JoinXmlList(RefTypes));
        }

        internal static DCCReferenceAttributes? ReadFrom(XElement element)
        {
            var id       = element.Attribute("id")?.Value;
            var refIds   = DSIXmlFormatting.SplitXmlList(element.Attribute("refId")?.Value);
            var refTypes = DSIXmlFormatting.SplitXmlList(element.Attribute("refType")?.Value);

            var attrs = new DCCReferenceAttributes(id, refIds, refTypes);
            return attrs.IsEmpty ? null : attrs;
        }
    }

    /// <summary>
    /// Two-letter uppercase ISO 3166-1 country code (<c>dcc:stringISO3166Type</c>, e.g. <c>DE</c>).
    /// </summary>
    public readonly partial record struct ISO3166CountryCode
    {
        /// <summary>Germany (<c>DE</c>).</summary>
        public static readonly ISO3166CountryCode DE = new("DE");

        /// <summary>Gets the two-letter uppercase ISO 3166-1 code.</summary>
        public String Value { get; }

        /// <summary>Creates a validated <see cref="ISO3166CountryCode"/>.</summary>
        public ISO3166CountryCode(String value)
        {
            if (String.IsNullOrWhiteSpace(value) || !Iso3166Regex().IsMatch(value))
                throw new ArgumentException($"'{value}' is not a valid two-letter uppercase ISO 3166-1 country code.", nameof(value));

            Value = value;
        }

        /// <summary>Implicitly parses a two-letter uppercase country code.</summary>
        public static implicit operator ISO3166CountryCode(String code)
            => new(code);

        /// <inheritdoc />
        public override String ToString()
            => Value;

        internal static Boolean TryParse(String? text, out ISO3166CountryCode code)
        {
            code = default;
            if (String.IsNullOrWhiteSpace(text))
                return false;

            var trimmed = text.Trim();
            if (!Iso3166Regex().IsMatch(trimmed))
                return false;

            code = new ISO3166CountryCode(trimmed);
            return true;
        }

        [GeneratedRegex("^[A-Z]{2}$")]
        private static partial Regex Iso3166Regex();
    }

    /// <summary>
    /// Two-letter lowercase ISO 639-1 language code (<c>dcc:stringISO639Type</c>, e.g. <c>de</c>, <c>en</c>).
    /// </summary>
    public readonly partial record struct ISO639LanguageCode
    {
        /// <summary>German (<c>de</c>).</summary>
        public static readonly ISO639LanguageCode German = new("de");

        /// <summary>English (<c>en</c>).</summary>
        public static readonly ISO639LanguageCode English = new("en");

        /// <summary>Gets the two-letter lowercase ISO 639-1 language code.</summary>
        public String Value { get; }

        /// <summary>Creates a validated <see cref="ISO639LanguageCode"/>.</summary>
        public ISO639LanguageCode(String value)
        {
            if (String.IsNullOrWhiteSpace(value) || !Iso639Regex().IsMatch(value))
                throw new ArgumentException($"'{value}' is not a valid two-letter lowercase ISO 639-1 language code.", nameof(value));

            Value = value;
        }

        /// <summary>Implicitly parses a two-letter lowercase language code.</summary>
        public static implicit operator ISO639LanguageCode(String code)
            => new(code);

        /// <inheritdoc />
        public override String ToString()
            => Value;

        internal static Boolean TryParse(String? text, out ISO639LanguageCode code)
        {
            code = default;
            if (String.IsNullOrWhiteSpace(text))
                return false;

            var trimmed = text.Trim();
            if (!Iso639Regex().IsMatch(trimmed))
                return false;

            code = new ISO639LanguageCode(trimmed);
            return true;
        }

        [GeneratedRegex("^[a-z]{2}$")]
        private static partial Regex Iso639Regex();
    }

    /// <summary>
    /// A localized text entry (<c>dcc:stringWithLangType</c>) used inside <c>&lt;dcc:content&gt;</c>.
    /// </summary>
    public sealed record DCCLocalizedString(
        String                  Text,
        ISO639LanguageCode?     Language   = null,
        DCCReferenceAttributes? References = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var el = new XElement(elementName, Text ?? String.Empty);
            if (Language.HasValue)
                el.SetAttributeValue("lang", Language.Value.Value);

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCLocalizedString? result)
        {
            result = null;
            ISO639LanguageCode? lang = null;
            if (element.Attribute("lang") is { } langAttr)
            {
                if (!ISO639LanguageCode.TryParse(langAttr.Value, out var parsedLang))
                    return false;

                lang = parsedLang;
            }

            result = new DCCLocalizedString(element.Value, lang, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Multi-language text block (<c>dcc:textType</c>) containing one or more <c>&lt;dcc:content&gt;</c> entries.
    /// </summary>
    public sealed record DCCText
    {
        /// <summary>Gets the non-empty localized content entries.</summary>
        public IReadOnlyList<DCCLocalizedString> Contents { get; }

        /// <summary>Gets the optional <c>id</c> attribute.</summary>
        public String? Id { get; }

        /// <summary>Gets optional <c>refId</c> references.</summary>
        public IReadOnlyList<String> RefIds { get; }

        /// <summary>Creates a validated <see cref="DCCText"/>.</summary>
        public DCCText(IEnumerable<DCCLocalizedString> contents,
                       String?                         id     = null,
                       IEnumerable<String>?            refIds = null)
        {
            ArgumentNullException.ThrowIfNull(contents);
            var arr = contents.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A <dcc:textType> element must contain at least one <dcc:content> entry.", nameof(contents));

            Contents = arr;
            Id       = String.IsNullOrWhiteSpace(id) ? null : id.Trim();
            RefIds   = refIds is not null ? [.. refIds.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim())] : [];
        }

        /// <summary>Creates a single-entry <see cref="DCCText"/> with optional language code.</summary>
        public static DCCText From(String text, ISO639LanguageCode? language = null)
            => new([new DCCLocalizedString(text, language)]);

        /// <summary>Creates a multilingual <see cref="DCCText"/> from <c>(language, text)</c> pairs.</summary>
        public static DCCText Multilingual(params (ISO639LanguageCode Language, String Text)[] translations)
            => new(translations.Select(t => new DCCLocalizedString(t.Text, t.Language)));

        /// <summary>Implicitly creates a single-content <see cref="DCCText"/> from a plain string.</summary>
        public static implicit operator DCCText(String text)
            => From(text);

        /// <summary>
        /// Returns the text matching <paramref name="language"/>, or the first entry if not found.
        /// </summary>
        public String GetPreferredText(ISO639LanguageCode? language = null)
        {
            if (language.HasValue)
            {
                var match = Contents.FirstOrDefault(c => c.Language == language);
                if (match is not null)
                    return match.Text;
            }

            return Contents[0].Text;
        }

        /// <inheritdoc />
        public override String ToString()
            => Contents[0].Text;

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Contents.Select(c => c.ToXml(dcc + "content")));

            if (!String.IsNullOrWhiteSpace(Id))
                el.SetAttributeValue("id", Id);

            if (RefIds.Count > 0)
                el.SetAttributeValue("refId", DSIXmlFormatting.JoinXmlList(RefIds));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCText? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc         = DCCSchema.Namespace;
            var contentEls  = element.Elements(dcc + "content").ToArray();
            if (contentEls.Length == 0)
                return false;

            var list = new List<DCCLocalizedString>(contentEls.Length);
            foreach (var cEl in contentEls)
            {
                if (!DCCLocalizedString.TryParse(cEl, out var parsed))
                    return false;

                list.Add(parsed);
            }

            var id     = element.Attribute("id")?.Value;
            var refIds = DSIXmlFormatting.SplitXmlList(element.Attribute("refId")?.Value);

            result = new DCCText(list, id, refIds);
            return true;
        }
    }

    /// <summary>Software category in <c>dcc:softwareType</c>.</summary>
    public enum DCCSoftwareKind : Byte
    {
        /// <summary><c>application</c></summary>
        Application,
        /// <summary><c>bios</c></summary>
        Bios,
        /// <summary><c>driver</c></summary>
        Driver,
        /// <summary><c>editor</c></summary>
        Editor,
        /// <summary><c>firmware</c></summary>
        Firmware,
        /// <summary><c>library</c></summary>
        Library,
        /// <summary><c>os</c></summary>
        Os,
        /// <summary><c>other</c></summary>
        Other
    }

    /// <summary>Issuer of an additional identification in <c>dcc:identificationType</c> (including DCC v3.4.0 <c>unknown</c>).</summary>
    public enum DCCIdentificationIssuer : Byte
    {
        /// <summary><c>manufacturer</c></summary>
        Manufacturer,
        /// <summary><c>calibrationLaboratory</c></summary>
        CalibrationLaboratory,
        /// <summary><c>customer</c></summary>
        Customer,
        /// <summary><c>owner</c></summary>
        Owner,
        /// <summary><c>other</c></summary>
        Other,
        /// <summary><c>unknown</c> (added in DCC v3.4.0)</summary>
        Unknown
    }

    /// <summary>Location where the calibration was performed (<c>dcc:stringPerformanceLocationType</c>).</summary>
    public enum DCCPerformanceLocationKind : Byte
    {
        /// <summary><c>laboratory</c></summary>
        Laboratory,
        /// <summary><c>customer</c></summary>
        Customer,
        /// <summary><c>laboratoryBranch</c></summary>
        LaboratoryBranch,
        /// <summary><c>customerBranch</c></summary>
        CustomerBranch,
        /// <summary><c>other</c></summary>
        Other
    }

    /// <summary>Type of report replacement in <c>dcc:reportAmendedSubstitutedType</c>.</summary>
    public enum DCCReportAmendmentKind : Byte
    {
        /// <summary><c>amended</c></summary>
        Amended,
        /// <summary><c>substituted</c></summary>
        Substituted
    }

    /// <summary>Condition/adjustment state in <c>dcc:itemStatusType</c>.</summary>
    public enum DCCItemStatus : Byte
    {
        /// <summary><c>beforeAdjustment</c></summary>
        BeforeAdjustment,
        /// <summary><c>afterAdjustment</c></summary>
        AfterAdjustment,
        /// <summary><c>beforeRepair</c></summary>
        BeforeRepair,
        /// <summary><c>afterRepair</c></summary>
        AfterRepair
    }

    /// <summary>Conformity assessment status in <c>dcc:stringConformityStatementStatusType</c>.</summary>
    public enum DCCConformityStatus : Byte
    {
        /// <summary><c>pass</c></summary>
        Pass,
        /// <summary><c>fail</c></summary>
        Fail,
        /// <summary><c>conditionalPass</c></summary>
        ConditionalPass,
        /// <summary><c>conditionalFail</c></summary>
        ConditionalFail,
        /// <summary><c>noPass</c></summary>
        NoPass,
        /// <summary><c>noFail</c></summary>
        NoFail
    }

    internal static class DCCEnumFormatting
    {
        internal static String ToXml(DCCSoftwareKind kind) => kind switch
        {
            DCCSoftwareKind.Application => "application",
            DCCSoftwareKind.Bios        => "bios",
            DCCSoftwareKind.Driver      => "driver",
            DCCSoftwareKind.Editor      => "editor",
            DCCSoftwareKind.Firmware    => "firmware",
            DCCSoftwareKind.Library     => "library",
            DCCSoftwareKind.Os          => "os",
            _                           => "other"
        };

        internal static Boolean TryParseSoftwareKind(String? text, out DCCSoftwareKind kind)
        {
            switch (text?.Trim())
            {
                case "application": kind = DCCSoftwareKind.Application; return true;
                case "bios":        kind = DCCSoftwareKind.Bios;        return true;
                case "driver":      kind = DCCSoftwareKind.Driver;      return true;
                case "editor":      kind = DCCSoftwareKind.Editor;      return true;
                case "firmware":    kind = DCCSoftwareKind.Firmware;    return true;
                case "library":     kind = DCCSoftwareKind.Library;     return true;
                case "os":          kind = DCCSoftwareKind.Os;          return true;
                case "other":       kind = DCCSoftwareKind.Other;       return true;
                default:            kind = default;                     return false;
            }
        }

        internal static String ToXml(DCCIdentificationIssuer issuer) => issuer switch
        {
            DCCIdentificationIssuer.Manufacturer          => "manufacturer",
            DCCIdentificationIssuer.CalibrationLaboratory => "calibrationLaboratory",
            DCCIdentificationIssuer.Customer              => "customer",
            DCCIdentificationIssuer.Owner                 => "owner",
            DCCIdentificationIssuer.Other                 => "other",
            _                                             => "unknown"
        };

        internal static Boolean TryParseIssuer(String? text, out DCCIdentificationIssuer issuer)
        {
            switch (text?.Trim())
            {
                case "manufacturer":          issuer = DCCIdentificationIssuer.Manufacturer;          return true;
                case "calibrationLaboratory": issuer = DCCIdentificationIssuer.CalibrationLaboratory; return true;
                case "customer":              issuer = DCCIdentificationIssuer.Customer;              return true;
                case "owner":                 issuer = DCCIdentificationIssuer.Owner;                 return true;
                case "other":                 issuer = DCCIdentificationIssuer.Other;                 return true;
                case "unknown":               issuer = DCCIdentificationIssuer.Unknown;               return true;
                default:                      issuer = default;                                       return false;
            }
        }

        internal static String ToXml(DCCPerformanceLocationKind loc) => loc switch
        {
            DCCPerformanceLocationKind.Laboratory       => "laboratory",
            DCCPerformanceLocationKind.Customer         => "customer",
            DCCPerformanceLocationKind.LaboratoryBranch => "laboratoryBranch",
            DCCPerformanceLocationKind.CustomerBranch   => "customerBranch",
            _                                           => "other"
        };

        internal static Boolean TryParsePerformanceLocation(String? text, out DCCPerformanceLocationKind loc)
        {
            switch (text?.Trim())
            {
                case "laboratory":       loc = DCCPerformanceLocationKind.Laboratory;       return true;
                case "customer":         loc = DCCPerformanceLocationKind.Customer;         return true;
                case "laboratoryBranch": loc = DCCPerformanceLocationKind.LaboratoryBranch; return true;
                case "customerBranch":   loc = DCCPerformanceLocationKind.CustomerBranch;   return true;
                case "other":            loc = DCCPerformanceLocationKind.Other;            return true;
                default:                 loc = default;                                     return false;
            }
        }

        internal static String ToXml(DCCReportAmendmentKind kind)
            => kind == DCCReportAmendmentKind.Amended ? "amended" : "substituted";

        internal static Boolean TryParseAmendmentKind(String? text, out DCCReportAmendmentKind kind)
        {
            switch (text?.Trim())
            {
                case "amended":     kind = DCCReportAmendmentKind.Amended;     return true;
                case "substituted": kind = DCCReportAmendmentKind.Substituted; return true;
                default:            kind = default;                            return false;
            }
        }

        internal static String ToXml(DCCItemStatus status) => status switch
        {
            DCCItemStatus.BeforeAdjustment => "beforeAdjustment",
            DCCItemStatus.AfterAdjustment  => "afterAdjustment",
            DCCItemStatus.BeforeRepair     => "beforeRepair",
            _                              => "afterRepair"
        };

        internal static Boolean TryParseItemStatus(String? text, out DCCItemStatus status)
        {
            switch (text?.Trim())
            {
                case "beforeAdjustment": status = DCCItemStatus.BeforeAdjustment; return true;
                case "afterAdjustment":  status = DCCItemStatus.AfterAdjustment;  return true;
                case "beforeRepair":     status = DCCItemStatus.BeforeRepair;     return true;
                case "afterRepair":      status = DCCItemStatus.AfterRepair;      return true;
                default:                 status = default;                        return false;
            }
        }

        internal static String ToXml(DCCConformityStatus status) => status switch
        {
            DCCConformityStatus.Pass            => "pass",
            DCCConformityStatus.Fail            => "fail",
            DCCConformityStatus.ConditionalPass => "conditionalPass",
            DCCConformityStatus.ConditionalFail => "conditionalFail",
            DCCConformityStatus.NoPass          => "noPass",
            _                                   => "noFail"
        };

        internal static Boolean TryParseConformityStatus(String? text, out DCCConformityStatus status)
        {
            switch (text?.Trim())
            {
                case "pass":            status = DCCConformityStatus.Pass;            return true;
                case "fail":            status = DCCConformityStatus.Fail;            return true;
                case "conditionalPass": status = DCCConformityStatus.ConditionalPass; return true;
                case "conditionalFail": status = DCCConformityStatus.ConditionalFail; return true;
                case "noPass":          status = DCCConformityStatus.NoPass;          return true;
                case "noFail":          status = DCCConformityStatus.NoFail;          return true;
                default:                status = default;                             return false;
            }
        }

        internal static String RequireNotEmpty(String? value, String paramName)
        {
            if (String.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Value must not be empty or whitespace.", paramName);

            return value.Trim();
        }
    }

}
