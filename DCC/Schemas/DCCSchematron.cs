using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>A failed assertion or successful report from the Vanaheimr Schematron profile.</summary>
    /// <param name="Id">Stable profile rule identifier.</param>
    /// <param name="Role">Schematron role (error, warning or information).</param>
    /// <param name="Location">Prefix-independent SVRL XPath with one-based sibling indexes.</param>
    /// <param name="Message">Diagnostic from the embedded profile.</param>
    public sealed record DCCSchematronFinding(String Id, String Role, String Location, String Message);

    /// <summary>Semantic verdict independent of XSD validation.</summary>
    public sealed class DCCSchematronResult
    {
        /// <summary>True when the profile reports no errors.</summary>
        public Boolean IsValid { get; }

        /// <summary>All diagnostics, including informational reports and repeated occurrences.</summary>
        public IReadOnlyList<DCCSchematronFinding> Findings { get; }

        internal DCCSchematronResult(List<DCCSchematronFinding> findings)
        {
            Findings = findings.AsReadOnly();
            IsValid  = !findings.Exists(f => f.Role == "error");
        }
    }

    /// <summary>Offline native evaluation of the fixed Vanaheimr DCC 3.4.0-rc.4 Schematron profile.</summary>
    public static partial class DCCSchematron
    {
        private static readonly XNamespace D = DCCSchema.Namespace;
        private static readonly XNamespace S = DCCSchema.SINamespace;
        private static readonly Char[] Whitespace = [' ', '\t', '\r', '\n'];
        private static readonly (String Id, String Field)[] ContextFields =
        [
            ("METHOD", "usedMethods"), ("SOFTWARE", "usedSoftware"), ("CONDITION", "influenceConditions")
        ];

        private static readonly Lazy<Profile> Catalog = new(() => new Profile());

        /// <summary>Returns the bundled .sch source for independent XSLT 2.0 validation.</summary>
        public static String GetProfileSource()
        {
            const String resource = "org.GraphDefined.Vanaheimr.DCC.Schemas.v3.4.0.dcc-3.4.0-rc.4.sch";
            using var stream = typeof(DCCSchematron).Assembly.GetManifestResourceStream(resource)
                               ?? throw new InvalidOperationException("Missing embedded Schematron profile.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static XDocument ReadXml(String xml)
        {
            DCCResourceLimits.Default.CheckXml(xml);
            using var input = new StringReader(xml);
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }

        // Only the embedded profile supplies metadata. No input-controlled XPath is evaluated.
        private sealed class Profile
        {
            internal readonly Dictionary<String, (String Role, String Message)> Rules = new(StringComparer.Ordinal);
            internal readonly Dictionary<XName, String> Spacing = [];
            internal readonly HashSet<String> Languages;
            internal readonly HashSet<String> Countries;

            internal Profile()
            {
                XNamespace sch = "http://purl.oclc.org/dsdl/schematron";
                var doc = ReadXml(GetProfileSource());
                foreach (var rule in doc.Descendants(sch + "rule"))
                {
                    foreach (var test in rule.Elements().Where(e => e.Name == sch + "assert" || e.Name == sch + "report"))
                    {
                        var id = test.Attribute("id")!.Value;
                        Rules.Add(id, (test.Attribute("role")!.Value, Normalize(test.Value)));
                        if (!id.StartsWith("SPACE-", StringComparison.Ordinal))
                            continue;

                        // Attribute spacing is checked on the owning DCC element.
                        foreach (var selector in rule.Attribute("context")!.Value.Split(" | ", StringSplitOptions.None))
                        {
                            if (selector.Contains("/@", StringComparison.Ordinal))
                                continue;
                            var parts = selector.Split(':');
                            Spacing.Add((parts[0] == "dcc" ? D : S) + parts[1], id);
                        }
                    }
                }

                HashSet<String> Codes(String name)
                    => Tokens(doc.Descendants(sch + "let").Single(e => (String?) e.Attribute("name") == name)
                                 .Attribute("value")!.Value.Split('\'')[1]).ToHashSet(StringComparer.Ordinal);

                Countries = Codes("countries");
                Languages = Codes("languages");
            }
        }

        private static String[] Tokens(String value)
            => value.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries);

        private static String Normalize(String value)
            => String.Join(' ', Tokens(value));

        /// <summary>
        /// Evaluates a certificate's original XML with DTDs and external resolution prohibited.
        /// Use DCCSchema.Validate separately to check XSD conformance.
        /// </summary>
        /// <exception cref="XmlException">Malformed XML, prohibited DTD or unexpected document root.</exception>
        public static DCCSchematronResult Validate(String xml)
            => Validate(ReadXml(xml));

        /// <summary>Evaluates a parsed DCC without changing its XML tree or validating its XSD.</summary>
        /// <exception cref="XmlException">Prohibited DTD or unexpected document root.</exception>
        public static DCCSchematronResult Validate(XDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);
            if (document.DocumentType is not null || document.Root is not { } root || root.Name != DCCSchema.RootElementName)
                throw new XmlException("Expected a DCC digitalCalibrationCertificate root without a DTD.");

            DCCResourceLimits.Default.CheckXml(document);
            var profile = Catalog.Value;
            var findings = new List<DCCSchematronFinding>();
            var ids = new HashSet<String>(StringComparer.Ordinal);
            var references = new HashSet<String>(StringComparer.Ordinal);
            var languages = new HashSet<String>(StringComparer.Ordinal);
            var units = new HashSet<String>(StringComparer.Ordinal);
            var identifiers = new HashSet<String>(StringComparer.Ordinal);
            var positions = new Dictionary<XElement, Int32> { [root] = 1 };
            var duplicateLanguages = new HashSet<XElement>();
            foreach (var el in root.DescendantsAndSelf())
            {
                if (el.HasElements)
                {
                    var counters = new Dictionary<XName, Int32>();
                    HashSet<String>? seen = null;
                    foreach (var child in el.Elements())
                    {
                        positions[child] = counters[child.Name] = counters.GetValueOrDefault(child.Name) + 1;
                        if (child.Name == D + "usedLangCodeISO639_1")
                        {
                            seen ??= new(StringComparer.Ordinal);
                            if (!seen.Add(child.Value))
                                duplicateLanguages.Add(child);
                            if (el.Name == D + "coreData")
                                languages.Add(child.Value);
                        }
                    }
                }
                if (el.Name == S + "uniqueID" || el.Name == S + "uniqueIDXMLList")
                    identifiers.UnionWith(Tokens(el.Value));
                if (el.Name.Namespace != D)
                    continue;
                if (el.Attribute("id") is { } id)
                    ids.Add(Normalize(id.Value));
                if (el.Attribute("refId") is { } refs)
                    references.UnionWith(Tokens(refs.Value));
                if (el.Name == D + "statement")
                    units.UnionWith(el.Elements(D + "nonSIUnit").Select(u => u.Value));
            }

            foreach (var el in root.DescendantsAndSelf())
            {
                String? path = null;
                void ReportAt(String id, String? attribute)
                {
                    path ??= String.Concat(el.AncestorsAndSelf().Reverse().Select(e =>
                        FormattableString.Invariant($"/Q{{{e.Name.NamespaceName}}}{e.Name.LocalName}[{positions[e]}]")));
                    var (role, message) = profile.Rules[id];
                    findings.Add(new(id, role, attribute is null ? path : path + "/@Q{}" + attribute, message));
                }
                void Report(String id) => ReportAt(id, null);

                var parent = el.Parent;
                var grand = parent?.Parent;
                if (el == root && (String?) el.Attribute("schemaVersion") != DCCSchema.SchemaVersion)
                    Report("VERSION");

                if (el.Name.Namespace == D)
                {
                    if (el.Attribute("id") is { } id && !references.Contains(Normalize(id.Value)))
                        ReportAt("ID-UNUSED", "id");
                    if (el.Attribute("refId") is { } refs)
                    {
                        var targets = Tokens(refs.Value);
                        if (targets.Any(token => !ids.Contains(token)))
                            ReportAt("REF-UNKNOWN", "refId");
                        if (refs.Value.Length == 0 || refs.Value != String.Join(' ', targets))
                            ReportAt("SPACE-REFID", "refId");
                    }
                    if (el.Attribute("refType") is { } type && (type.Value.Length == 0 || type.Value != Normalize(type.Value)))
                        ReportAt("SPACE-REFTYPE", "refType");

                    switch (el.Name.LocalName)
                    {
                        case "measurementResults" or "measurementResult" or "list" or "quantity":
                            MeasurementContext(el, Report);
                            break;
                        case "usedLangCodeISO639_1":
                            if (!profile.Languages.Contains(el.Value)) Report("LANG-USED");
                            if (duplicateLanguages.Contains(el)) Report("LANG-DUPLICATE");
                            break;
                        case "mandatoryLangCodeISO639_1" when !profile.Languages.Contains(el.Value):
                            Report("LANG-MANDATORY");
                            break;
                        case "countryCodeISO3166_1" when !profile.Countries.Contains(el.Value):
                            Report("COUNTRY");
                            break;
                        case "content":
                            if (el.Attribute("lang") is { } lang)
                            {
                                if (!languages.Contains(lang.Value)) Report("LANG-UNKNOWN");
                            }
                            else if (grand?.Element(D + "name") is null && grand?.Element(D + "further") is null &&
                                     grand?.Element(D + "referral") is null)
                                Report("LANG-ABSENT");
                            break;
                        case "endPerformanceDate" when parent?.Name == D + "coreData":
                            if (DateMinutes(parent.Element(D + "beginPerformanceDate")?.Value) is not { } begin ||
                                DateMinutes(el.Value) is not { } end || end < begin)
                                Report("DATE-ORDER");
                            break;
                        case "release" when !ReleasePattern().IsMatch(el.Value):
                            Report("RELEASE");
                            break;
                        case "nonSIUnit" when parent?.Element(D + "nonSIDefinition") is null:
                            Report("UNIT-DEFINITION");
                            break;
                        case "nonSIDefinition" when parent?.Element(D + "nonSIUnit") is null:
                            Report("UNIT-NAME");
                            break;
                        case "relativeUncertainty":
                            if (parent?.Name == D + "uncertainty" && el.Elements().Count(e => e.Name.Namespace == S &&
                                e.Name.LocalName is "coverageFactor" or "coverageProbability" or "distribution" or
                                "coverageFactorXMLList" or "coverageProbabilityXMLList" or "distributionXMLList") is not (0 or 3))
                                Report("REL-COVERAGE");
                            var q = parent?.Name == D + "uncertainty" && grand?.Name == D + "uncertainties" ? grand.Parent : parent;
                            if (q?.Name == D + "quantity") Relative(el, q, Report);
                            break;
                    }
                    if (el.Name != D + "content" && el.Element(D + "content") is not null)
                    {
                        var translations = el.Elements(D + "content").Attributes("lang").Select(a => a.Value).ToArray();
                        if (translations.Length > 0)
                        {
                            var present = translations.ToHashSet(StringComparer.Ordinal);
                            if (!languages.IsSubsetOf(present)) Report("LANG-INCOMPLETE");
                            if (present.Count != translations.Length) Report("LANG-REPEATED");
                        }
                    }
                }
                else if (el.Name.Namespace == S)
                {
                    Metrology(el, identifiers, Report);
                    switch (el.Name.LocalName)
                    {
                        case "realListXMLList":
                            Uncertainties(el, Report);
                            break;
                        case "unit" when parent?.Name == S + "real":
                            if (el.Value.Length == 0 || el.Value.IndexOfAny(Whitespace) >= 0) Report("UNIT-SCALAR");
                            if (grand?.Name == S + "hybrid" && el.Value.StartsWith('|') && !units.Contains(el.Value))
                                Report("UNIT-UNDECLARED");
                            break;
                        case "unitXMLList" when parent?.Element(S + "valueXMLList") is { } values:
                            var symbols = Tokens(el.Value);
                            if (symbols.Length != 1 && symbols.Length != Tokens(values.Value).Length) Report("UNIT-COUNT");
                            if (symbols.Length > 1 && symbols.All(unit => unit == symbols[0])) Report("UNIT-REPEATED");
                            break;
                    }
                }
                if (profile.Spacing.TryGetValue(el.Name, out var spacing) && (el.Value.Length == 0 || el.Value != Normalize(el.Value)))
                    Report(spacing);
            }
            return new DCCSchematronResult(findings);
        }

        private static void MeasurementContext(XElement el, Action<String> report)
        {
            var global = el.Name == D + "measurementResults" || el.Name == D + "measurementResult";
            var local = el.Name == D + "quantity" && el.Parent?.Name == D + "data" && el.Parent.Parent?.Name == D + "result";
            var inResults = el.Ancestors(D + "measurementResults").Any() && !el.Ancestors(D + "metaData").Any();
            var list = inResults && el.Name == D + "list";
            var item = inResults && el.Name == D + "quantity" && el.Parent?.Name == D + "list";
            if (!global && !local && !list && !item)
                return;

            foreach (var (id, field) in ContextFields)
            {
                if (el.Element(D + field) is not null)
                    report(id + (global ? "-GLOBAL" : list ? "-LIST" : local ? "-LOCAL" : "-ITEM"));
                else if (local || list)
                {
                    var inherited = el.Ancestors().Any(a =>
                        (a.Name == D + "measurementResults" || a.Name == D + "measurementResult" || (list && a.Name == D + "list")) &&
                        a.Element(D + field) is not null);
                    if (!inherited && (local || el.Elements(D + "quantity").Any(q => q.Element(D + field) is null)))
                        report(id + (list ? "-LIST-MISSING" : "-MISSING"));
                }
            }
        }

        private static Boolean WrongLength(XElement el, Int32 size)
        {
            var length = Tokens(el.Value).Length;
            return length != 1 && length != size;
        }

        private static void Uncertainties(XElement list, Action<String> report)
        {
            var size = Tokens(list.Element(S + "valueXMLList")?.Value ?? "").Length;
            var containers = list.Elements().Where(e => e.Name == S + "expandedUncXMLList" || e.Name == S + "coverageIntervalXMLList")
                                 .Concat(list.Elements(S + "measurementUncertaintyUnivariateXMLList").Elements());
            var mismatches = containers.Elements().Where(v => v.Name.Namespace == S && WrongLength(v, size))
                                       .Select(v => v.Name.LocalName).ToArray();
            if (mismatches.Any(n => n is "uncertaintyXMLList" or "standardUncXMLList" or "valueExpandedMUXMLList" or "valueStandardMUXMLList"))
                report("MU-COUNT");
            if (mismatches.Any(n => n is "coverageFactorXMLList" or "coverageProbabilityXMLList" or "distributionXMLList" or
                                          "distrParameter1XMLList" or "distrParameter2XMLList" or
                                          "degreesOfFreedomXMLList" or "intervalMinXMLList" or "intervalMaxXMLList"))
                report("MU-PARAMETERS");
        }

        private static void Relative(XElement el, XElement q, Action<String> report)
        {
            var real = q.Element(S + "real");
            var list = q.Element(S + "realListXMLList");
            var size = Tokens(list?.Element(S + "valueXMLList")?.Value ?? "").Length;
            var single = el.Element(D + "relativeUncertaintySingle");
            var legacy = el.Element(D + "relativeUncertaintyXmlList");
            var current = el.Element(D + "relativeUncertaintyValue");
            var series = legacy?.Element(S + "valueXMLList") ?? el.Element(D + "relativeUncertaintyValueXMLList");
            var absolute = real?.Element(S + "expandedUnc")?.Element(S + "uncertainty")
                        ?? real?.Element(S + "measurementUncertaintyUnivariate")?.Element(S + "expandedMU")?.Element(S + "valueExpandedMU");
            if (legacy is not null && list?.Element(S + "expandedUncXMLList") is null &&
                list?.Element(S + "measurementUncertaintyUnivariateXMLList")?.Element(S + "expandedMUXMLList") is null)
                report("REL-LIST-BASE");
            if (single?.Element(S + "value") is not null && absolute is null) report("REL-BASE");
            if ((single ?? current) is not null && real is null) report("REL-SCALAR");
            if (series is not null && list is null) report("REL-LIST");
            if (single is not null && RatioMismatch(single, real, absolute)) report("REL-RATIO");
            if (series is not null && size > 0 && WrongLength(series, size)) report("REL-COUNT");
            if (el.Elements().Any(p => p.Name.Namespace == S &&
                p.Name.LocalName is "unitRelativeUncertaintyXMLList" or "coverageFactorXMLList" or "coverageProbabilityXMLList" or "distributionXMLList"
                && WrongLength(p, size)))
                report("REL-PARAMETERS");

            var values = Tokens(series?.Value ?? "").Append(current?.Value ?? "").Append(single?.Element(S + "value")?.Value ?? "");
            if (values.Any(v => NegativePattern().IsMatch(Normalize(v)))) report("REL-SIGN");
        }

        // Compare the signed relative uncertainty against the magnitude of the reading.
        // Keep the exponent separate so scientific notation never needs a large power of ten.
        private static Boolean RatioMismatch(XElement single, XElement? real, XElement? absolute)
        {
            var shift = single.Element(S + "unit")?.Value switch
            {
                @"\one"     =>  0,
                @"\percent" => -2,
                @"\ppm"     => -6,
                _           => (Int32?) null
            };
            if (shift is null ||
                DSIExactDecimal.Parse(Normalize(real?.Element(S + "value")?.Value ?? "")) is not { } x ||
                DSIExactDecimal.Parse(Normalize(single.Element(S + "value")?.Value ?? ""), shift.Value) is not { } r ||
                DSIExactDecimal.Parse(Normalize(absolute?.Value ?? "")) is not { } a)
                return false;

            return x.N.IsZero || r.Times(x with { N = BigInteger.Abs(x.N) }).Order(a) != 0;
        }

        // A Gregorian ordinal avoids local time zone conversion and supports years outside DateTime's range.
        private static BigInteger? DateMinutes(String? value)
        {
            var match = DatePattern().Match(Normalize(value ?? ""));
            if (!match.Success)
                return null;
            Int32 Part(Int32 i) => match.Groups[i].Success ? Int32.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
            var month = Part(2);
            DCCSimulationLimits.NumericToken(match.Groups[1].Value);
            var year = BigInteger.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) - (month < 3 ? 1 : 0);
            var era = (year.Sign < 0 ? year - 399 : year) / 400;
            var y = year - era * 400;
            var marchMonth = month < 3 ? month + 9 : month - 3;
            var days = era * 146097 + y * 365 + y / 4 - y / 100 + (153 * marchMonth + 2) / 5 + Part(3);
            var offset = (Part(5) * 60 + Part(6)) * (match.Groups[4].Value == "-" ? -1 : 1);
            return days * 1440 - offset;
        }

        [GeneratedRegex(@"^[A-Za-z] ?[0-9]{1,3}(\.[0-9]{1,3}){0,3}\z")]
        private static partial Regex ReleasePattern();

        [GeneratedRegex(@"^-[0.]*[1-9]")]
        private static partial Regex NegativePattern();

        [GeneratedRegex(@"^(-?[0-9]{4,})-([0-9]{2})-([0-9]{2})(?:Z|([+-])([0-9]{2}):([0-9]{2}))?\z")]
        private static partial Regex DatePattern();
    }

}
