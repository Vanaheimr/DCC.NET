using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Allowed D-SI relative uncertainty units (<c>si:unitRelativeUncertaintyType</c>: <c>\one</c>, <c>\percent</c>, <c>\ppm</c>).
    /// </summary>
    public enum DCCRelativeUncertaintyUnit : Byte
    {
        /// <summary><c>\one</c> (dimensionless ratio)</summary>
        One = 0,
        /// <summary><c>\percent</c> (<c>10^-2</c>)</summary>
        Percent = 1,
        /// <summary><c>\ppm</c> (<c>10^-6</c>)</summary>
        Ppm = 2
    }

    /// <summary>
    /// DCC v3.4.0 relative measurement uncertainty (<c>dcc:relativeUncertaintyType</c>),
    /// supporting both single scalar (<c>relativeUncertaintyValue</c>) and vector (<c>relativeUncertaintyValueXMLList</c>) forms.
    /// </summary>
    public sealed record DCCRelativeUncertainty
    {
        /// <summary>Gets a value indicating whether this uncertainty uses the vector (<c>*XMLList</c>) form.</summary>
        public Boolean IsXmlList { get; }

        /// <summary>Gets the relative uncertainty value(s).</summary>
        public IReadOnlyList<Decimal> Values { get; }

        /// <summary>Gets the relative uncertainty unit(s) (<c>\one</c>, <c>\percent</c>, or <c>\ppm</c>).</summary>
        public IReadOnlyList<DCCRelativeUncertaintyUnit> Units { get; }

        /// <summary>Gets optional coverage factor(s) (<c>&gt;= 1</c>).</summary>
        public IReadOnlyList<Decimal>? CoverageFactors { get; }

        /// <summary>Gets optional coverage probabilities in <c>[0, 1]</c> (<c>null</c> entries represent <c>NaN</c>).</summary>
        public IReadOnlyList<Double?>? CoverageProbabilities { get; }

        /// <summary>Gets optional probability distribution name(s).</summary>
        public IReadOnlyList<String>? Distributions { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        private DCCRelativeUncertainty(Boolean                                   isXmlList,
                                       IReadOnlyList<Decimal>                    values,
                                       IReadOnlyList<DCCRelativeUncertaintyUnit> units,
                                       IReadOnlyList<Decimal>?                   coverageFactors,
                                       IReadOnlyList<Double?>?                   coverageProbabilities,
                                       IReadOnlyList<String>?                    distributions,
                                       DCCReferenceAttributes?                   references)
        {
            IsXmlList             = isXmlList;
            Values                = values;
            Units                 = units;
            CoverageFactors       = coverageFactors;
            CoverageProbabilities = coverageProbabilities;
            Distributions         = distributions;
            References            = references;
        }

        /// <summary>Creates a single scalar <see cref="DCCRelativeUncertainty"/> for use with <c>si:real</c>.</summary>
        public static DCCRelativeUncertainty FromScalar(Decimal                    value,
                                                    DCCRelativeUncertaintyUnit unit,
                                                    Decimal?                   coverageFactor      = null,
                                                    Double?                    coverageProbability = null,
                                                    String?                    distribution        = null,
                                                    DCCReferenceAttributes?    references          = null)
        {
            if (coverageFactor is < 1m)
                throw new ArgumentOutOfRangeException(nameof(coverageFactor), "coverageFactor must be >= 1.");

            return new(
                false,
                [value],
                [unit],
                coverageFactor.HasValue      ? [coverageFactor.Value] : null,
                coverageProbability.HasValue ? [coverageProbability]  : null,
                !String.IsNullOrWhiteSpace(distribution) ? [distribution.Trim()] : null,
                references);
        }

        /// <summary>Creates a vector <see cref="DCCRelativeUncertainty"/> for use with <c>si:realListXMLList</c>.</summary>
        public static DCCRelativeUncertainty FromXmlList(IEnumerable<Decimal>                    values,
                                                         IEnumerable<DCCRelativeUncertaintyUnit> units,
                                                         IEnumerable<Decimal>?                   coverageFactors       = null,
                                                         IEnumerable<Double?>?                   coverageProbabilities = null,
                                                         IEnumerable<String>?                    distributions         = null,
                                                         DCCReferenceAttributes?                 references            = null)
        {
            var v = values.ToArray();
            var u = units.ToArray();
            if (v.Length == 0 || (u.Length != 1 && u.Length != v.Length))
                throw new ArgumentException("Values must be non-empty and Units must have count 1 or Values.Count.");

            return new(
                true,
                v,
                u,
                coverageFactors       is not null ? [.. coverageFactors]       : null,
                coverageProbabilities is not null ? [.. coverageProbabilities] : null,
                distributions         is not null ? [.. distributions]         : null,
                references);
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;
            var el  = new XElement(elementName);

            if (!IsXmlList)
            {
                el.Add(new XElement(dcc + "relativeUncertaintyValue", DSIXmlFormatting.FormatDecimal(Values[0])));
                el.Add(new XElement(si + "unitRelativeUncertainty",   FormatRelUnit(Units[0])));

                if (CoverageFactors is { Count: > 0 })
                    el.Add(new XElement(si + "coverageFactor", DSIXmlFormatting.FormatDecimal(CoverageFactors[0])));

                if (CoverageProbabilities is { Count: > 0 })
                    el.Add(new XElement(si + "coverageProbability", DSIXmlFormatting.FormatProbability(CoverageProbabilities[0])));

                if (Distributions is { Count: > 0 })
                    el.Add(new XElement(si + "distribution", Distributions[0]));
            }
            else
            {
                el.Add(new XElement(dcc + "relativeUncertaintyValueXMLList", DSIXmlFormatting.JoinXmlList(Values.Select(DSIXmlFormatting.FormatDecimal))));
                el.Add(new XElement(si + "unitRelativeUncertaintyXMLList",   DSIXmlFormatting.JoinXmlList(Units.Select(FormatRelUnit))));

                if (CoverageFactors is { Count: > 0 })
                    el.Add(new XElement(si + "coverageFactorXMLList", DSIXmlFormatting.JoinXmlList(CoverageFactors.Select(DSIXmlFormatting.FormatDecimal))));

                if (CoverageProbabilities is { Count: > 0 })
                    el.Add(new XElement(si + "coverageProbabilityXMLList", DSIXmlFormatting.JoinXmlList(CoverageProbabilities.Select(DSIXmlFormatting.FormatProbability))));

                if (Distributions is { Count: > 0 })
                    el.Add(new XElement(si + "distributionXMLList", DSIXmlFormatting.JoinXmlList(Distributions)));
            }

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCRelativeUncertainty? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;

            if (element.Element(dcc + "relativeUncertaintyValue") is { } singleValEl)
            {
                if (!DSIXmlFormatting.TryParseDecimal(singleValEl.Value, out var v) ||
                    !TryParseRelUnit(element.Element(si + "unitRelativeUncertainty")?.Value, out var u))
                {
                    return false;
                }

                Decimal? k = null;
                if (element.Element(si + "coverageFactor") is { } kEl)
                {
                    if (!DSIXmlFormatting.TryParseDecimal(kEl.Value, out var pk) || pk < 1m)
                        return false;
                    k = pk;
                }

                Double? p = null;
                var hasProb = false;
                if (element.Element(si + "coverageProbability") is { } pEl)
                {
                    if (!DSIXmlFormatting.TryParseOptionalProbability(pEl.Value, out p))
                        return false;
                    hasProb = true;
                }

                result = new(
                    false,
                    [v],
                    [u],
                    k.HasValue ? [k.Value] : null,
                    hasProb    ? [p]       : null,
                    element.Element(si + "distribution") is { } dEl ? [dEl.Value.Trim()] : null,
                    DCCReferenceAttributes.ReadFrom(element));
                return true;
            }

            if (element.Element(dcc + "relativeUncertaintyValueXMLList") is { } listValEl)
            {
                if (!DSIXmlFormatting.TryParseDecimalList(listValEl.Value, out var vals))
                    return false;

                var uTokens = DSIXmlFormatting.SplitXmlList(element.Element(si + "unitRelativeUncertaintyXMLList")?.Value);
                if (uTokens.Length != 1 && uTokens.Length != vals.Length)
                    return false;

                var units = new DCCRelativeUncertaintyUnit[uTokens.Length];
                for (var i = 0; i < uTokens.Length; i++)
                {
                    if (!TryParseRelUnit(uTokens[i], out units[i]))
                        return false;
                }

                Decimal[]? ks = null;
                if (element.Element(si + "coverageFactorXMLList") is { } kEl &&
                    (!DSIXmlFormatting.TryParseDecimalList(kEl.Value, out ks) || ks.Any(x => x < 1m)))
                {
                    return false;
                }

                Double?[]? ps = null;
                if (element.Element(si + "coverageProbabilityXMLList") is { } pEl)
                {
                    var pToks = DSIXmlFormatting.SplitXmlList(pEl.Value);
                    ps = new Double?[pToks.Length];
                    for (var i = 0; i < pToks.Length; i++)
                    {
                        if (!DSIXmlFormatting.TryParseOptionalProbability(pToks[i], out ps[i]))
                            return false;
                    }
                }

                var dists = element.Element(si + "distributionXMLList") is { } dEl ? DSIXmlFormatting.SplitXmlList(dEl.Value) : null;
                result = FromXmlList(vals, units, ks, ps, dists, DCCReferenceAttributes.ReadFrom(element));
                return true;
            }

            return false;
        }

        private static String FormatRelUnit(DCCRelativeUncertaintyUnit unit) => unit switch
        {
            DCCRelativeUncertaintyUnit.Percent => @"\percent",
            DCCRelativeUncertaintyUnit.Ppm     => @"\ppm",
            _                                  => @"\one"
        };

        private static Boolean TryParseRelUnit(String? text, out DCCRelativeUncertaintyUnit unit)
        {
            switch (text?.Trim())
            {
                case @"\one":     unit = DCCRelativeUncertaintyUnit.One;     return true;
                case @"\percent": unit = DCCRelativeUncertaintyUnit.Percent; return true;
                case @"\ppm":     unit = DCCRelativeUncertaintyUnit.Ppm;     return true;
                default:          unit = default;                            return false;
            }
        }
    }

    /// <summary>
    /// DCC v3.4.0 formula-based measurement uncertainty (<c>dcc:formulaUncertaintyType</c>).
    /// </summary>
    public sealed record DCCFormulaUncertainty(
        DCCFormula              Formula,
        Decimal?                CoverageFactor      = null,
        Double?                 CoverageProbability = null,
        DCCReferenceAttributes? References          = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;
            var el  = new XElement(elementName, Formula.ToXml(dcc + "formula"));

            if (CoverageFactor.HasValue)
                el.Add(new XElement(si + "coverageFactor", DSIXmlFormatting.FormatDecimal(CoverageFactor.Value)));

            if (CoverageProbability.HasValue)
                el.Add(new XElement(si + "coverageProbability", DSIXmlFormatting.FormatProbability(CoverageProbability.Value)));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCFormulaUncertainty? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;

            if (!DCCFormula.TryParse(element.Element(dcc + "formula"), out var formula))
                return false;

            Decimal? k = null;
            if (element.Element(si + "coverageFactor") is { } kEl)
            {
                if (!DSIXmlFormatting.TryParseDecimal(kEl.Value, out var pk) || pk < 1m)
                    return false;
                k = pk;
            }

            Double? p = null;
            if (element.Element(si + "coverageProbability") is { } pEl)
            {
                if (!DSIXmlFormatting.TryParseOptionalProbability(pEl.Value, out var parsedProb))
                    return false;

                p = parsedProb ?? Double.NaN;
            }

            result = new DCCFormulaUncertainty(formula, k, p, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// An entry inside a DCC v3.4.0 <c>&lt;dcc:uncertainties&gt;</c> container (<c>dcc:uncertaintyType</c>),
    /// holding either a <see cref="DCCRelativeUncertainty"/> or a <see cref="DCCFormulaUncertainty"/>.
    /// </summary>
    public sealed record DCCUncertaintyEntry
    {
        /// <summary>Gets an optional uncertainty name.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets an optional description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets the relative uncertainty when specified.</summary>
        public DCCRelativeUncertainty? RelativeUncertainty { get; }

        /// <summary>Gets the formula uncertainty when specified.</summary>
        public DCCFormulaUncertainty? FormulaUncertainty { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        private DCCUncertaintyEntry(DCCText?                name,
                                    DCCRichContent?         description,
                                    DCCRelativeUncertainty? relativeUncertainty,
                                    DCCFormulaUncertainty?  formulaUncertainty,
                                    DCCReferenceAttributes? references)
        {
            Name                = name;
            Description         = description;
            RelativeUncertainty = relativeUncertainty;
            FormulaUncertainty  = formulaUncertainty;
            References          = references;
        }

        /// <summary>Creates an uncertainty entry from a <see cref="DCCRelativeUncertainty"/>.</summary>
        public static DCCUncertaintyEntry FromRelative(DCCRelativeUncertainty  relative,
                                                       DCCText?                name        = null,
                                                       DCCRichContent?         description = null,
                                                       DCCReferenceAttributes? references  = null)
            => new(name, description, relative, null, references);

        /// <summary>Creates an uncertainty entry from a <see cref="DCCFormulaUncertainty"/>.</summary>
        public static DCCUncertaintyEntry FromFormula(DCCFormulaUncertainty   formula,
                                                      DCCText?                name        = null,
                                                      DCCRichContent?         description = null,
                                                      DCCReferenceAttributes? references  = null)
            => new(name, description, null, formula, references);

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (RelativeUncertainty is not null)
                el.Add(RelativeUncertainty.ToXml(dcc + "relativeUncertainty"));
            else if (FormulaUncertainty is not null)
                el.Add(FormulaUncertainty.ToXml(dcc + "formulaUncertainty"));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCUncertaintyEntry? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            if (element.Element(dcc + "relativeUncertainty") is { } rEl)
            {
                if (!DCCRelativeUncertainty.TryParse(rEl, out var rel))
                    return false;
                result = FromRelative(rel, name, desc, DCCReferenceAttributes.ReadFrom(element));
                return true;
            }

            if (element.Element(dcc + "formulaUncertainty") is { } fEl)
            {
                if (!DCCFormulaUncertainty.TryParse(fEl, out var fm))
                    return false;
                result = FromFormula(fm, name, desc, DCCReferenceAttributes.ReadFrom(element));
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Deprecated relative measurement uncertainty (<c>dcc:relativeUncertaintyDeprecatedType</c>)
    /// permitted directly under <c>&lt;dcc:quantity&gt;</c> (<c>&lt;dcc:relativeUncertaintySingle&gt;</c> or <c>&lt;dcc:relativeUncertaintyXmlList&gt;</c>).
    /// </summary>
    public sealed record DCCRelativeUncertaintyDeprecated
    {
        /// <summary>Gets the scalar <see cref="DSIReal"/> payload when represented via <c>&lt;dcc:relativeUncertaintySingle&gt;</c>.</summary>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Matches PTB DCC XSD relativeUncertaintySingle / single choice.")]
        public DSIReal? Single { get; }

        /// <summary>Gets the vector <see cref="DSIRealListXmlList"/> payload when represented via <c>&lt;dcc:relativeUncertaintyXmlList&gt;</c>.</summary>
        public DSIRealListXmlList? XmlList { get; }

        private DCCRelativeUncertaintyDeprecated(DSIReal? singleValue, DSIRealListXmlList? xmlList)
        {
            Single  = singleValue;
            XmlList = xmlList;
        }

        /// <summary>Creates a deprecated scalar relative uncertainty (<c>&lt;dcc:relativeUncertaintySingle&gt;</c>).</summary>
        public static DCCRelativeUncertaintyDeprecated FromSingle(DSIReal realValue)
        {
            ArgumentNullException.ThrowIfNull(realValue);
            return new(realValue, null);
        }

        /// <summary>Creates a deprecated vector relative uncertainty (<c>&lt;dcc:relativeUncertaintyXmlList&gt;</c>).</summary>
        public static DCCRelativeUncertaintyDeprecated FromXmlList(DSIRealListXmlList xmlList)
        {
            ArgumentNullException.ThrowIfNull(xmlList);
            return new(null, xmlList);
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            return Single is not null
                ? new XElement(elementName, new XElement(dcc + "relativeUncertaintySingle",  Single.ToXml().Elements()))
                : new XElement(elementName, new XElement(dcc + "relativeUncertaintyXmlList", XmlList!.ToXml().Elements()));
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCRelativeUncertaintyDeprecated? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc      = DCCSchema.Namespace;
            var singleEl = element.Element(dcc + "relativeUncertaintySingle");
            var listEl   = element.Element(dcc + "relativeUncertaintyXmlList");

            if (singleEl is not null && listEl is not null)
                return false;

            if (singleEl is not null)
            {
                if (!DSIReal.TryParse(new XElement(DSIReal.XmlName, singleEl.Elements()), out var real))
                    return false;

                result = FromSingle(real);
                return true;
            }

            if (listEl is not null)
            {
                if (!DSIRealListXmlList.TryParse(new XElement(DSIRealListXmlList.XmlName, listEl.Elements()), out var list))
                    return false;

                result = FromXmlList(list);
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Container for non-D-SI relative and formula uncertainties (<c>dcc:uncertaintyListType</c>, added in DCC v3.4.0).
    /// </summary>
    public sealed record DCCUncertaintyList
    {
        /// <summary>Gets the non-empty list of uncertainty entries.</summary>
        public IReadOnlyList<DCCUncertaintyEntry> Entries { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Creates a validated <see cref="DCCUncertaintyList"/>.</summary>
        public DCCUncertaintyList(IEnumerable<DCCUncertaintyEntry> entries, DCCReferenceAttributes? references = null)
        {
            ArgumentNullException.ThrowIfNull(entries);
            var arr = entries.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("At least one <dcc:uncertainty> entry is required.", nameof(entries));

            Entries    = arr;
            References = references;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Entries.Select(e => e.ToXml(dcc + "uncertainty")));
            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCUncertaintyList? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc  = DCCSchema.Namespace;
            var list = new List<DCCUncertaintyEntry>();
            foreach (var uEl in element.Elements(dcc + "uncertainty"))
            {
                if (!DCCUncertaintyEntry.TryParse(uEl, out var entry))
                    return false;
                list.Add(entry);
            }

            if (list.Count == 0)
                return false;

            result = new DCCUncertaintyList(list, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Calibration method description (<c>dcc:usedMethodType</c>).
    /// </summary>
    public sealed record DCCUsedMethod(
        DCCText                              Name,
        DCCRichContent?                      Description          = null,
        IReadOnlyList<String>?               Norms                = null,
        IReadOnlyList<String>?               ReferenceTexts       = null,
        IReadOnlyList<Uri>?                  Links                = null,
        IReadOnlyList<DCCPrimitiveQuantity>? UsedMethodQuantities = null,
        DCCReferenceAttributes?              References           = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (Norms is { Count: > 0 })
                el.Add(Norms.Select(n => new XElement(dcc + "norm", n.Trim())));

            if (ReferenceTexts is { Count: > 0 })
                el.Add(ReferenceTexts.Select(r => new XElement(dcc + "reference", r.Trim())));

            if (Links is { Count: > 0 })
                el.Add(Links.Select(l => new XElement(dcc + "link", l.OriginalString)));

            if (UsedMethodQuantities is { Count: > 0 })
                el.Add(new XElement(dcc + "usedMethodQuantities", UsedMethodQuantities.Select(q => q.ToXml(dcc + "usedMethodQuantity"))));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCUsedMethod? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            var links = new List<Uri>();
            foreach (var lEl in element.Elements(dcc + "link"))
            {
                if (!Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out var uri))
                    return false;
                links.Add(uri);
            }

            List<DCCPrimitiveQuantity>? qList = null;
            if (element.Element(dcc + "usedMethodQuantities") is { } qListEl)
            {
                qList = [];
                foreach (var qEl in qListEl.Elements(dcc + "usedMethodQuantity"))
                {
                    if (!DCCPrimitiveQuantity.TryParse(qEl, out var pq))
                        return false;
                    qList.Add(pq);
                }
                if (qList.Count == 0)
                    return false;
            }

            var norms = element.Elements(dcc + "norm").Select(e => e.Value.Trim()).Where(s => s.Length > 0).ToArray();
            var refs  = element.Elements(dcc + "reference").Select(e => e.Value.Trim()).Where(s => s.Length > 0).ToArray();

            result = new DCCUsedMethod(
                name,
                desc,
                norms.Length > 0 ? norms : null,
                refs.Length > 0 ? refs : null,
                links.Count > 0 ? links : null,
                qList,
                DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Reference standard / measuring equipment used during calibration (<c>dcc:measuringEquipmentType</c>).
    /// </summary>
    public sealed record DCCMeasuringEquipment(
        DCCText                               Name,
        IReadOnlyList<DCCEquipmentClass>?     EquipmentClasses             = null,
        DCCRichContent?                       Description                  = null,
        DCCHash?                              Certificate                  = null,
        DCCContactNotStrict?                  Manufacturer                 = null,
        String?                               Model                        = null,
        IReadOnlyList<DCCIdentification>?     Identifications              = null,
        IReadOnlyList<DCCInstrumentQuantity>? MeasuringEquipmentQuantities = null,
        IReadOnlyList<DCCSoftware>?           InstalledSoftware            = null,
        DCCReferenceAttributes?               References                   = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (EquipmentClasses is { Count: > 0 })
                el.Add(EquipmentClasses.Select(ec => ec.ToXml(dcc + "equipmentClass")));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (Certificate is not null)
                el.Add(Certificate.ToXml(dcc + "certificate"));

            if (Manufacturer is not null)
                el.Add(Manufacturer.ToXml(dcc + "manufacturer"));

            if (!String.IsNullOrWhiteSpace(Model))
                el.Add(new XElement(dcc + "model", Model.Trim()));

            if (Identifications is { Count: > 0 })
                el.Add(new XElement(dcc + "identifications", Identifications.Select(i => i.ToXml(dcc + "identification"))));

            if (MeasuringEquipmentQuantities is { Count: > 0 })
                el.Add(new XElement(dcc + "measuringEquipmentQuantities", MeasuringEquipmentQuantities.Select(q => q.ToXml(dcc + "measuringEquipmentQuantity"))));

            if (InstalledSoftware is { Count: > 0 })
                el.Add(new XElement(dcc + "installedSoftware", InstalledSoftware.Select(s => s.ToXml(dcc + "software"))));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCMeasuringEquipment? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name))
                return false;

            var eqClasses = new List<DCCEquipmentClass>();
            foreach (var ecEl in element.Elements(dcc + "equipmentClass"))
            {
                if (!DCCEquipmentClass.TryParse(ecEl, out var ec))
                    return false;
                eqClasses.Add(ec);
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DCCHash? cert = null;
            if (element.Element(dcc + "certificate") is { } cEl && !DCCHash.TryParse(cEl, out cert))
                return false;

            DCCContactNotStrict? mfr = null;
            if (element.Element(dcc + "manufacturer") is { } mEl && !DCCContactNotStrict.TryParse(mEl, out mfr))
                return false;

            List<DCCIdentification>? ids = null;
            if (element.Element(dcc + "identifications") is { } idEl && !DCCCoreData.TryParseIdentificationList(idEl, out ids))
                return false;

            List<DCCInstrumentQuantity>? qList = null;
            if (element.Element(dcc + "measuringEquipmentQuantities") is { } qListEl)
            {
                qList = [];
                foreach (var qEl in qListEl.Elements(dcc + "measuringEquipmentQuantity"))
                {
                    if (!DCCInstrumentQuantity.TryParse(qEl, out var iq))
                        return false;
                    qList.Add(iq);
                }
                if (qList.Count == 0)
                    return false;
            }

            List<DCCSoftware>? swList = null;
            if (element.Element(dcc + "installedSoftware") is { } swListEl)
            {
                swList = [];
                foreach (var sEl in swListEl.Elements(dcc + "software"))
                {
                    if (!DCCSoftware.TryParse(sEl, out var sw))
                        return false;
                    swList.Add(sw);
                }
                if (swList.Count == 0)
                    return false;
            }

            result = new DCCMeasuringEquipment(
                name,
                eqClasses.Count > 0 ? eqClasses : null,
                desc,
                cert,
                mfr,
                element.Element(dcc + "model")?.Value.Trim(),
                ids,
                qList,
                swList,
                DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Collection of measuring equipment (<c>dcc:measuringEquipmentListType</c>).
    /// </summary>
    public sealed record DCCMeasuringEquipmentList
    {
        /// <summary>Gets the non-empty list of measuring equipment entries.</summary>
        public IReadOnlyList<DCCMeasuringEquipment> Equipments { get; }

        /// <summary>Gets an optional list name.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets optional list-level equipment classifications.</summary>
        public IReadOnlyList<DCCEquipmentClass>? EquipmentClasses { get; }

        /// <summary>Gets an optional list-level description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets an optional owner contact.</summary>
        public DCCContact? Owner { get; }

        /// <summary>Gets optional list-level identifications.</summary>
        public IReadOnlyList<DCCIdentification>? Identifications { get; }

        /// <summary>Creates a validated <see cref="DCCMeasuringEquipmentList"/>.</summary>
        public DCCMeasuringEquipmentList(IEnumerable<DCCMeasuringEquipment> equipments,
                                         DCCText?                           name             = null,
                                         IEnumerable<DCCEquipmentClass>?    equipmentClasses = null,
                                         DCCRichContent?                    description      = null,
                                         DCCContact?                        owner            = null,
                                         IEnumerable<DCCIdentification>?    identifications  = null)
        {
            ArgumentNullException.ThrowIfNull(equipments);
            var arr = equipments.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("At least one <dcc:measuringEquipment> entry is required.", nameof(equipments));

            Equipments       = arr;
            Name             = name;
            EquipmentClasses = equipmentClasses is not null ? [.. equipmentClasses] : null;
            Description      = description;
            Owner            = owner;
            Identifications  = identifications  is not null ? [.. identifications]  : null;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (EquipmentClasses is { Count: > 0 })
                el.Add(EquipmentClasses.Select(ec => ec.ToXml(dcc + "equipmentClass")));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (Owner is not null)
                el.Add(Owner.ToXml(dcc + "owner"));

            if (Identifications is { Count: > 0 })
                el.Add(new XElement(dcc + "identifications", Identifications.Select(i => i.ToXml(dcc + "identification"))));

            el.Add(Equipments.Select(e => e.ToXml(dcc + "measuringEquipment")));
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCMeasuringEquipmentList? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            var eqClasses = new List<DCCEquipmentClass>();
            foreach (var ecEl in element.Elements(dcc + "equipmentClass"))
            {
                if (!DCCEquipmentClass.TryParse(ecEl, out var ec))
                    return false;
                eqClasses.Add(ec);
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DCCContact? owner = null;
            if (element.Element(dcc + "owner") is { } oEl && !DCCContact.TryParse(oEl, out owner))
                return false;

            List<DCCIdentification>? ids = null;
            if (element.Element(dcc + "identifications") is { } idEl && !DCCCoreData.TryParseIdentificationList(idEl, out ids))
                return false;

            var list = new List<DCCMeasuringEquipment>();
            foreach (var eqEl in element.Elements(dcc + "measuringEquipment"))
            {
                if (!DCCMeasuringEquipment.TryParse(eqEl, out var eq))
                    return false;
                list.Add(eq);
            }
            if (list.Count == 0)
                return false;

            result = new DCCMeasuringEquipmentList(list, name, eqClasses.Count > 0 ? eqClasses : null, desc, owner, ids);
            return true;
        }
    }

    /// <summary>
    /// Environmental or operational influence condition (<c>dcc:conditionType</c>, with optional <see cref="Data"/> in DCC v3.4.0-rc.4).
    /// </summary>
    public sealed record DCCInfluenceCondition(
        DCCText                 Name,
        DCCDataBlock?           Data        = null,
        DCCRichContent?         Description = null,
        DCCItemStatus?          Status      = null,
        DCCHash?                Certificate = null,
        DCCReferenceAttributes? References  = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (Status.HasValue)
                el.Add(new XElement(dcc + "status", DCCEnumFormatting.ToXml(Status.Value)));

            if (Certificate is not null)
                el.Add(Certificate.ToXml(dcc + "certificate"));

            if (Data is not null)
                el.Add(Data.ToXml(dcc + "data"));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCInfluenceCondition? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DCCItemStatus? status = null;
            if (element.Element(dcc + "status") is { } stEl)
            {
                if (!DCCEnumFormatting.TryParseItemStatus(stEl.Value, out var parsedSt))
                    return false;
                status = parsedSt;
            }

            DCCHash? cert = null;
            if (element.Element(dcc + "certificate") is { } cEl && !DCCHash.TryParse(cEl, out cert))
                return false;

            DCCDataBlock? data = null;
            if (element.Element(dcc + "data") is { } dataEl && !DCCDataBlock.TryParse(dataEl, out data))
                return false;

            result = new DCCInfluenceCondition(name, data, desc, status, cert, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// A measured calibration quantity (<c>dcc:quantityType</c>) combining a D-SI v2.3.0 quantity (or text/chars value)
    /// with optional DCC v3.4.0 uncertainties, measurands, methods, software, equipment, influence conditions, and metadata.
    /// </summary>
    public sealed record DCCQuantity(
        DCCQuantityValue                     Value,
        DCCText?                             Name                          = null,
        DCCRichContent?                      Description                   = null,
        DCCUncertaintyList?                  Uncertainties                 = null,
        IReadOnlyList<DCCMeasurand>?         Measurands                    = null,
        IReadOnlyList<DCCUsedMethod>?        UsedMethods                   = null,
        IReadOnlyList<DCCSoftware>?          UsedSoftware                  = null,
        DCCMeasuringEquipmentList?           MeasuringEquipments           = null,
        IReadOnlyList<DCCInfluenceCondition>? InfluenceConditions           = null,
        IReadOnlyList<DCCStatementMetaData>? MeasurementMetaData           = null,
        DCCReferenceAttributes?              References                    = null,
        Int32?                               Index                         = null,
        DCCRelativeUncertaintyDeprecated?    RelativeUncertaintyDeprecated = null,
        DCCReferenceAttributes?              MeasurandsReferences          = null)
    {
        /// <summary>
        /// Creates a <see cref="DCCQuantity"/> directly from a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/>.
        /// </summary>
        public static DCCQuantity FromMetrological(MetrologicalValue value,
                                                   DCCText?          name    = null,
                                                   String?           refType = null,
                                                   String?           id      = null)
            => new(
                Value:      DCCQuantityValue.FromMetrological(value),
                Name:       name,
                References: (!String.IsNullOrWhiteSpace(refType) || !String.IsNullOrWhiteSpace(id))
                                ? new DCCReferenceAttributes(id, null, refType is not null ? [refType] : null)
                                : null);

        /// <summary>
        /// Creates a <see cref="DCCQuantity"/> directly from any D-SI v2.3.0 <see cref="IDSIQuantity"/>.
        /// </summary>
        public static DCCQuantity FromDSI(IDSIQuantity quantity,
                                          DCCText?     name    = null,
                                          String?      refType = null,
                                          String?      id      = null)
            => new(
                Value:      DCCQuantityValue.FromDSI(quantity),
                Name:       name,
                References: (!String.IsNullOrWhiteSpace(refType) || !String.IsNullOrWhiteSpace(id))
                                ? new DCCReferenceAttributes(id, null, refType is not null ? [refType] : null)
                                : null);

        /// <summary>
        /// Attempts to extract a scalar <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/> from this quantity
        /// (supporting both <see cref="DSIReal"/> and <see cref="DSIHybrid"/>, e.g. preferring <paramref name="preferredHybridUnit"/>).
        /// </summary>
        public Boolean TryToMetrologicalValue([NotNullWhen(true)] out MetrologicalValue value,
                                              UnitOfMeasure?                            preferredHybridUnit = null)
        {
            value = default;
            return Value.DSIQuantityValue switch
            {
                DSIReal real     => real.TryToMetrologicalValue(out value, allowStandardUncertaintyFallback: true),
                DSIHybrid hybrid => hybrid.TryGetMetrologicalValue(out value, preferredHybridUnit),
                DSIConstant c    => c.TryToMetrologicalValue(out value),
                _                => false
            };
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            el.Add(Value.ToXml(allowSIList: true));

            if (RelativeUncertaintyDeprecated is not null && Uncertainties is not null)
                throw new InvalidOperationException("dcc:quantityType permits either <dcc:relativeUncertainty> or <dcc:uncertainties>, not both.");

            if (RelativeUncertaintyDeprecated is not null)
                el.Add(RelativeUncertaintyDeprecated.ToXml(dcc + "relativeUncertainty"));
            else if (Uncertainties is not null)
                el.Add(Uncertainties.ToXml(dcc + "uncertainties"));

            DCCContextSections.WriteTo(el, Measurands, UsedMethods, UsedSoftware, MeasuringEquipments, InfluenceConditions, MeasurementMetaData, metaDataAtEnd: true, measurandsReferences: MeasurandsReferences);

            References?.WriteTo(el);
            if (Index.HasValue)
                el.SetAttributeValue("index", Index.Value.ToString(CultureInfo.InvariantCulture));

            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCQuantity? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            if (!DCCQuantityValue.TryExtractFromParent(element, allowSIList: true, out var val))
                return false;

            var relDeprEl = element.Element(dcc + "relativeUncertainty");
            var uncListEl = element.Element(dcc + "uncertainties");
            if (relDeprEl is not null && uncListEl is not null)
                return false;

            DCCRelativeUncertaintyDeprecated? relDepr = null;
            if (relDeprEl is not null && !DCCRelativeUncertaintyDeprecated.TryParse(relDeprEl, out relDepr))
                return false;

            DCCUncertaintyList? uncs = null;
            if (uncListEl is not null && !DCCUncertaintyList.TryParse(uncListEl, out uncs))
                return false;

            if (!DCCContextSections.TryReadFrom(element, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta))
                return false;

            Int32? idx = null;
            if (element.Attribute("index") is { } idxAttr)
            {
                if (!Int32.TryParse(idxAttr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIdx) || parsedIdx < 0)
                    return false;
                idx = parsedIdx;
            }

            result = new DCCQuantity(val, name, desc, uncs, measurands, methods, sw, equip, conds, meta, DCCReferenceAttributes.ReadFrom(element), idx, relDepr, measurandsRefs);
            return true;
        }
    }

    /// <summary>
    /// Discriminated child item inside a recursive DCC v3.4.0 <see cref="DCCResultDataList"/> (<c>list</c>, <c>quantity</c>, or <c>refList</c>).
    /// </summary>
    public sealed record DCCListEntry
    {
        /// <summary>Gets the nested list when this entry is <c>&lt;dcc:list&gt;</c>.</summary>
        public DCCResultDataList? List { get; }

        /// <summary>Gets the quantity when this entry is <c>&lt;dcc:quantity&gt;</c>.</summary>
        public DCCQuantity? Quantity { get; }

        /// <summary>Gets the reference list when this entry is <c>&lt;dcc:refList&gt;</c>.</summary>
        public DCCRefList? RefList { get; }

        private DCCListEntry(DCCResultDataList? list, DCCQuantity? quantity, DCCRefList? refList)
        {
            List     = list;
            Quantity = quantity;
            RefList  = refList;
        }

        /// <summary>Wraps a nested <see cref="DCCResultDataList"/>.</summary>
        public static DCCListEntry FromList(DCCResultDataList list) => new(list, null, null);

        /// <summary>Wraps a <see cref="DCCQuantity"/>.</summary>
        public static DCCListEntry FromQuantity(DCCQuantity quantity) => new(null, quantity, null);

        /// <summary>Wraps a <see cref="DCCRefList"/>.</summary>
        public static DCCListEntry FromRefList(DCCRefList refList) => new(null, null, refList);

        /// <summary>Implicitly wraps a <see cref="DCCQuantity"/>.</summary>
        public static implicit operator DCCListEntry(DCCQuantity quantity) => FromQuantity(quantity);

        internal XElement ToXml()
        {
            var dcc = DCCSchema.Namespace;
            if (List is not null)     return List.ToXml(dcc + "list");
            if (Quantity is not null) return Quantity.ToXml(dcc + "quantity");
            return RefList!.ToXml(dcc + "refList");
        }
    }

    /// <summary>
    /// Recursive multi-dimensional DCC v3.4.0 table/list (<c>dcc:listType</c>, supporting the new <c>listDimension</c> attribute).
    /// </summary>
    public sealed record DCCResultDataList
    {
        /// <summary>Gets the non-empty child entries (<c>quantity</c>, nested <c>list</c>, or <c>refList</c>).</summary>
        public IReadOnlyList<DCCListEntry> Entries { get; }

        /// <summary>Gets an optional list name.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets an optional description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets an optional single timestamp (<c>&lt;dcc:dateTime&gt;</c>).</summary>
        public DateTimeOffset? DateTime { get; }

        /// <summary>Gets an optional vector of timestamps (<c>&lt;dcc:dateTimeXMLList&gt;</c>).</summary>
        public IReadOnlyList<DateTimeOffset>? DateTimeXmlList { get; }

        /// <summary>Gets optional measurands.</summary>
        public IReadOnlyList<DCCMeasurand>? Measurands { get; }

        /// <summary>Gets optional XML reference attributes on the <c>&lt;dcc:measurands&gt;</c> container.</summary>
        public DCCReferenceAttributes? MeasurandsReferences { get; init; }

        /// <summary>Gets optional used methods.</summary>
        public IReadOnlyList<DCCUsedMethod>? UsedMethods { get; }

        /// <summary>Gets optional used software.</summary>
        public IReadOnlyList<DCCSoftware>? UsedSoftware { get; }

        /// <summary>Gets optional measuring equipments.</summary>
        public DCCMeasuringEquipmentList? MeasuringEquipments { get; }

        /// <summary>Gets optional influence conditions.</summary>
        public IReadOnlyList<DCCInfluenceCondition>? InfluenceConditions { get; }

        /// <summary>Gets optional measurement metadata.</summary>
        public IReadOnlyList<DCCStatementMetaData>? MeasurementMetaData { get; }

        /// <summary>Gets optional list-level uncertainties.</summary>
        public DCCUncertaintyList? Uncertainties { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Gets the optional positive <c>listDimension</c> attribute (added in DCC v3.4.0, replacing legacy <c>tableDimension</c>).</summary>
        public Int32? ListDimension { get; }

        /// <summary>Creates a validated <see cref="DCCResultDataList"/>.</summary>
        public DCCResultDataList(IEnumerable<DCCListEntry>             entries,
                                 DCCText?                              name                 = null,
                                 DCCRichContent?                       description          = null,
                                 DateTimeOffset?                       dateTime             = null,
                                 IEnumerable<DateTimeOffset>?          dateTimeXmlList      = null,
                                 IEnumerable<DCCMeasurand>?            measurands           = null,
                                 IEnumerable<DCCUsedMethod>?           usedMethods          = null,
                                 IEnumerable<DCCSoftware>?             usedSoftware         = null,
                                 DCCMeasuringEquipmentList?            measuringEquipments  = null,
                                 IEnumerable<DCCInfluenceCondition>?   influenceConditions  = null,
                                 IEnumerable<DCCStatementMetaData>?    measurementMetaData  = null,
                                 DCCUncertaintyList?                   uncertainties        = null,
                                 DCCReferenceAttributes?               references           = null,
                                 Int32?                                listDimension        = null,
                                 DCCReferenceAttributes?               measurandsReferences = null)
        {
            ArgumentNullException.ThrowIfNull(entries);
            var arr = entries.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A <dcc:list> must contain at least one quantity, list, or refList.", nameof(entries));

            if (listDimension is <= 0)
                throw new ArgumentOutOfRangeException(nameof(listDimension), "listDimension must be a positive integer.");

            Entries              = arr;
            Name                 = name;
            Description          = description;
            DateTime             = dateTime;
            DateTimeXmlList      = dateTimeXmlList     is not null ? [.. dateTimeXmlList]     : null;
            Measurands           = measurands          is not null ? [.. measurands]          : null;
            MeasurandsReferences = measurandsReferences;
            UsedMethods          = usedMethods         is not null ? [.. usedMethods]         : null;
            UsedSoftware         = usedSoftware        is not null ? [.. usedSoftware]        : null;
            MeasuringEquipments  = measuringEquipments;
            InfluenceConditions  = influenceConditions is not null ? [.. influenceConditions] : null;
            MeasurementMetaData  = measurementMetaData is not null ? [.. measurementMetaData] : null;
            Uncertainties        = uncertainties;
            References           = references;
            ListDimension        = listDimension;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (DateTime.HasValue)
                el.Add(new XElement(dcc + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));
            else if (DateTimeXmlList is { Count: > 0 })
                el.Add(new XElement(dcc + "dateTimeXMLList", DSIXmlFormatting.JoinXmlList(DateTimeXmlList.Select(DSIXmlFormatting.FormatDateTime))));

            foreach (var entry in Entries)
                el.Add(entry.ToXml());

            DCCContextSections.WriteTo(el, Measurands, UsedMethods, UsedSoftware, MeasuringEquipments, InfluenceConditions, MeasurementMetaData, metaDataAtEnd: true, measurandsReferences: MeasurandsReferences);

            if (Uncertainties is not null)
                el.Add(Uncertainties.ToXml(dcc + "uncertainties"));

            References?.WriteTo(el);
            if (ListDimension.HasValue)
                el.SetAttributeValue("listDimension", ListDimension.Value.ToString(CultureInfo.InvariantCulture));

            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCResultDataList? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DateTimeOffset? dt = null;
            if (element.Element(dcc + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;
                dt = parsedDt;
            }

            DateTimeOffset[]? dtList = null;
            if (element.Element(dcc + "dateTimeXMLList") is { } dtlEl &&
                !DSIXmlFormatting.TryParseDateTimeList(dtlEl.Value, out dtList))
            {
                return false;
            }

            var entries = new List<DCCListEntry>();
            foreach (var child in element.Elements())
            {
                if (child.Name == dcc + "list")
                {
                    if (!TryParse(child, out var nested))
                        return false;
                    entries.Add(DCCListEntry.FromList(nested));
                }
                else if (child.Name == dcc + "quantity")
                {
                    if (!DCCQuantity.TryParse(child, out var qty))
                        return false;
                    entries.Add(DCCListEntry.FromQuantity(qty));
                }
                else if (child.Name == dcc + "refList")
                {
                    if (!DCCRefList.TryParse(child, out var rl))
                        return false;
                    entries.Add(DCCListEntry.FromRefList(rl));
                }
            }

            if (entries.Count == 0)
                return false;

            if (!DCCContextSections.TryReadFrom(element, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta))
                return false;

            DCCUncertaintyList? uncs = null;
            if (element.Element(dcc + "uncertainties") is { } uEl && !DCCUncertaintyList.TryParse(uEl, out uncs))
                return false;

            Int32? dim = null;
            if (element.Attribute("listDimension") is { } dimAttr)
            {
                if (!Int32.TryParse(dimAttr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDim) || parsedDim <= 0)
                    return false;
                dim = parsedDim;
            }

            result = new DCCResultDataList(entries, name, desc, dt, dtList, measurands, methods, sw, equip, conds, meta, uncs, DCCReferenceAttributes.ReadFrom(element), dim, measurandsRefs);
            return true;
        }
    }

    /// <summary>
    /// Discriminated data item inside a <see cref="DCCDataBlock"/> (<c>text</c>, <c>formula</c>, <c>byteData</c>, <c>xml</c>, <c>quantity</c>, or <c>list</c>).
    /// </summary>
    public sealed record DCCDataItem
    {
        /// <summary>Gets the rich text when this item is <c>&lt;dcc:text&gt;</c>.</summary>
        public DCCRichContent? Text { get; }
        /// <summary>Gets the formula when this item is <c>&lt;dcc:formula&gt;</c>.</summary>
        public DCCFormula? Formula { get; }
        /// <summary>Gets the binary attachment when this item is <c>&lt;dcc:byteData&gt;</c>.</summary>
        public DCCByteData? ByteData { get; }
        /// <summary>Gets the custom XML when this item is <c>&lt;dcc:xml&gt;</c>.</summary>
        public DCCCustomXml? CustomXml { get; }
        /// <summary>Gets the quantity when this item is <c>&lt;dcc:quantity&gt;</c>.</summary>
        public DCCQuantity? Quantity { get; }
        /// <summary>Gets the table/list when this item is <c>&lt;dcc:list&gt;</c>.</summary>
        public DCCResultDataList? List { get; }

        private DCCDataItem(DCCRichContent? text, DCCFormula? formula, DCCByteData? byteData, DCCCustomXml? customXml, DCCQuantity? quantity, DCCResultDataList? list)
        {
            Text      = text;
            Formula   = formula;
            ByteData  = byteData;
            CustomXml = customXml;
            Quantity  = quantity;
            List      = list;
        }

        /// <summary>Wraps a <see cref="DCCRichContent"/> text item.</summary>
        public static DCCDataItem FromText(DCCRichContent text) => new(text, null, null, null, null, null);
        /// <summary>Wraps a <see cref="DCCFormula"/> item.</summary>
        public static DCCDataItem FromFormula(DCCFormula formula) => new(null, formula, null, null, null, null);
        /// <summary>Wraps a <see cref="DCCByteData"/> item.</summary>
        public static DCCDataItem FromByteData(DCCByteData byteData) => new(null, null, byteData, null, null, null);
        /// <summary>Wraps a <see cref="DCCCustomXml"/> item.</summary>
        public static DCCDataItem FromCustomXml(DCCCustomXml xml) => new(null, null, null, xml, null, null);
        /// <summary>Wraps a <see cref="DCCQuantity"/> item.</summary>
        public static DCCDataItem FromQuantity(DCCQuantity quantity) => new(null, null, null, null, quantity, null);
        /// <summary>Wraps a <see cref="DCCResultDataList"/> item.</summary>
        public static DCCDataItem FromList(DCCResultDataList list) => new(null, null, null, null, null, list);

        /// <summary>Implicitly wraps a <see cref="DCCQuantity"/>.</summary>
        public static implicit operator DCCDataItem(DCCQuantity quantity) => FromQuantity(quantity);

        /// <summary>Implicitly wraps a <see cref="DCCResultDataList"/>.</summary>
        public static implicit operator DCCDataItem(DCCResultDataList list) => FromList(list);

        internal XElement ToXml()
        {
            var dcc = DCCSchema.Namespace;
            if (Text is not null)      return Text.ToXml(dcc + "text");
            if (Formula is not null)   return Formula.ToXml(dcc + "formula");
            if (ByteData is not null)  return ByteData.ToXml(dcc + "byteData");
            if (CustomXml is not null) return CustomXml.ToXml(dcc + "xml");
            if (Quantity is not null)  return Quantity.ToXml(dcc + "quantity");
            return List!.ToXml(dcc + "list");
        }
    }

    /// <summary>
    /// Data container (<c>dcc:dataType</c>) holding one or more quantities, lists, formulas, texts, files, or custom XML blocks.
    /// </summary>
    public sealed record DCCDataBlock
    {
        /// <summary>Gets the non-empty ordered sequence of data items.</summary>
        public IReadOnlyList<DCCDataItem> Items { get; }

        /// <summary>Gets optional data-block-level uncertainties (<c>&lt;dcc:uncertainties&gt;</c>).</summary>
        public DCCUncertaintyList? Uncertainties { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Creates a validated <see cref="DCCDataBlock"/>.</summary>
        public DCCDataBlock(IEnumerable<DCCDataItem> items,
                            DCCUncertaintyList?      uncertainties = null,
                            DCCReferenceAttributes?  references    = null)
        {
            ArgumentNullException.ThrowIfNull(items);
            var arr = items.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A <dcc:data> block requires at least one item.", nameof(items));

            Items         = arr;
            Uncertainties = uncertainties;
            References    = references;
        }

        /// <summary>Creates a <see cref="DCCDataBlock"/> from one or more <see cref="DCCQuantity"/> items.</summary>
        public static DCCDataBlock FromQuantities(params DCCQuantity[] quantities)
            => new(quantities.Select(DCCDataItem.FromQuantity));

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Items.Select(i => i.ToXml()));

            if (Uncertainties is not null)
                el.Add(Uncertainties.ToXml(dcc + "uncertainties"));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCDataBlock? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc   = DCCSchema.Namespace;
            var items = new List<DCCDataItem>();
            DCCUncertaintyList? uncs = null;

            foreach (var child in element.Elements())
            {
                if (child.Name == dcc + "text")
                {
                    if (!DCCRichContent.TryParse(child, out var rc)) return false;
                    items.Add(DCCDataItem.FromText(rc));
                }
                else if (child.Name == dcc + "formula")
                {
                    if (!DCCFormula.TryParse(child, out var fm)) return false;
                    items.Add(DCCDataItem.FromFormula(fm));
                }
                else if (child.Name == dcc + "byteData")
                {
                    if (!DCCByteData.TryParse(child, out var bd)) return false;
                    items.Add(DCCDataItem.FromByteData(bd));
                }
                else if (child.Name == dcc + "xml")
                {
                    if (!DCCCustomXml.TryParse(child, out var cx)) return false;
                    items.Add(DCCDataItem.FromCustomXml(cx));
                }
                else if (child.Name == dcc + "quantity")
                {
                    if (!DCCQuantity.TryParse(child, out var qty)) return false;
                    items.Add(DCCDataItem.FromQuantity(qty));
                }
                else if (child.Name == dcc + "list")
                {
                    if (!DCCResultDataList.TryParse(child, out var lst)) return false;
                    items.Add(DCCDataItem.FromList(lst));
                }
                else if (child.Name == dcc + "uncertainties")
                {
                    if (!DCCUncertaintyList.TryParse(child, out uncs)) return false;
                }
                else
                {
                    return false;
                }
            }

            if (items.Count == 0)
                return false;

            result = new DCCDataBlock(items, uncs, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// A named calibration result section (<c>dcc:resultType</c>).
    /// </summary>
    public sealed record DCCResult(
        DCCText                 Name,
        DCCDataBlock            Data,
        DCCRichContent?         Description = null,
        DCCReferenceAttributes? References  = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            el.Add(Data.ToXml(dcc + "data"));
            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCResult? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name) ||
                !DCCDataBlock.TryParse(element.Element(dcc + "data"), out var data))
            {
                return false;
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            result = new DCCResult(name, data, desc, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// A measurement result block (<c>dcc:measurementResultType</c>) grouping calibration results with their methods,
    /// software, reference standards, influence conditions, and metadata.
    /// </summary>
    public sealed record DCCMeasurementResult
    {
        /// <summary>Gets the measurement result title.</summary>
        public DCCText Name { get; }

        /// <summary>Gets an optional description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets optional measurands.</summary>
        public IReadOnlyList<DCCMeasurand>? Measurands { get; }

        /// <summary>Gets optional XML reference attributes on the <c>&lt;dcc:measurands&gt;</c> container.</summary>
        public DCCReferenceAttributes? MeasurandsReferences { get; init; }

        /// <summary>Gets optional used methods.</summary>
        public IReadOnlyList<DCCUsedMethod>? UsedMethods { get; }

        /// <summary>Gets optional used software.</summary>
        public IReadOnlyList<DCCSoftware>? UsedSoftware { get; }

        /// <summary>Gets optional measuring equipments.</summary>
        public DCCMeasuringEquipmentList? MeasuringEquipments { get; }

        /// <summary>Gets optional influence conditions.</summary>
        public IReadOnlyList<DCCInfluenceCondition>? InfluenceConditions { get; }

        /// <summary>Gets the non-empty list of calibration results (<c>&lt;dcc:results&gt;</c>).</summary>
        public IReadOnlyList<DCCResult> Results { get; }

        /// <summary>Gets optional measurement metadata.</summary>
        public IReadOnlyList<DCCStatementMetaData>? MeasurementMetaData { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Creates a validated <see cref="DCCMeasurementResult"/>.</summary>
        public DCCMeasurementResult(DCCText                             name,
                                    IEnumerable<DCCResult>              results,
                                    DCCRichContent?                     description          = null,
                                    IEnumerable<DCCMeasurand>?          measurands           = null,
                                    IEnumerable<DCCUsedMethod>?         usedMethods          = null,
                                    IEnumerable<DCCSoftware>?           usedSoftware         = null,
                                    DCCMeasuringEquipmentList?          measuringEquipments  = null,
                                    IEnumerable<DCCInfluenceCondition>? influenceConditions  = null,
                                    IEnumerable<DCCStatementMetaData>?  measurementMetaData  = null,
                                    DCCReferenceAttributes?             references           = null,
                                    DCCReferenceAttributes?             measurandsReferences = null)
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(results);
            var arr = results.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A <dcc:measurementResult> requires at least one <dcc:result>.", nameof(results));

            Name                 = name;
            Results              = arr;
            Description          = description;
            Measurands           = measurands          is not null ? [.. measurands]          : null;
            MeasurandsReferences = measurandsReferences;
            UsedMethods          = usedMethods         is not null ? [.. usedMethods]         : null;
            UsedSoftware         = usedSoftware        is not null ? [.. usedSoftware]        : null;
            MeasuringEquipments  = measuringEquipments;
            InfluenceConditions  = influenceConditions is not null ? [.. influenceConditions] : null;
            MeasurementMetaData  = measurementMetaData is not null ? [.. measurementMetaData] : null;
            References           = references;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            DCCContextSections.WriteTo(el, Measurands, UsedMethods, UsedSoftware, MeasuringEquipments, InfluenceConditions, measurementMetaData: null, metaDataAtEnd: false, measurandsReferences: MeasurandsReferences);

            el.Add(new XElement(dcc + "results", Results.Select(r => r.ToXml(dcc + "result"))));

            if (MeasurementMetaData is { Count: > 0 })
                el.Add(new XElement(dcc + "measurementMetaData", MeasurementMetaData.Select(m => m.ToXml(dcc + "metaData"))));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCMeasurementResult? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name) ||
                element.Element(dcc + "results") is not { } resListEl)
            {
                return false;
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            if (!DCCContextSections.TryReadFrom(element, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta))
                return false;

            var resList = new List<DCCResult>();
            foreach (var rEl in resListEl.Elements(dcc + "result"))
            {
                if (!DCCResult.TryParse(rEl, out var r))
                    return false;
                resList.Add(r);
            }
            if (resList.Count == 0)
                return false;

            result = new DCCMeasurementResult(name, resList, desc, measurands, methods, sw, equip, conds, meta, DCCReferenceAttributes.ReadFrom(element), measurandsRefs);
            return true;
        }
    }

    /// <summary>
    /// Ring 2 of a PTB Digital Calibration Certificate (<c>dcc:measurementResultListType</c>),
    /// holding one or more <see cref="DCCMeasurementResult"/> blocks plus optional shared calibration context.
    /// </summary>
    public sealed record DCCMeasurementResultList
    {
        /// <summary>Gets the non-empty list of measurement result blocks.</summary>
        public IReadOnlyList<DCCMeasurementResult> MeasurementResults { get; }

        /// <summary>Gets optional global measurands shared across all measurement results.</summary>
        public IReadOnlyList<DCCMeasurand>? Measurands { get; }

        /// <summary>Gets optional XML reference attributes on the <c>&lt;dcc:measurands&gt;</c> container.</summary>
        public DCCReferenceAttributes? MeasurandsReferences { get; init; }

        /// <summary>Gets optional global calibration methods.</summary>
        public IReadOnlyList<DCCUsedMethod>? UsedMethods { get; }

        /// <summary>Gets optional global software.</summary>
        public IReadOnlyList<DCCSoftware>? UsedSoftware { get; }

        /// <summary>Gets optional global measuring equipment / reference standards.</summary>
        public DCCMeasuringEquipmentList? MeasuringEquipments { get; }

        /// <summary>Gets optional global influence conditions.</summary>
        public IReadOnlyList<DCCInfluenceCondition>? InfluenceConditions { get; }

        /// <summary>Gets optional global measurement metadata.</summary>
        public IReadOnlyList<DCCStatementMetaData>? MeasurementMetaData { get; }

        /// <summary>Creates a validated <see cref="DCCMeasurementResultList"/>.</summary>
        public DCCMeasurementResultList(IEnumerable<DCCMeasurementResult>   measurementResults,
                                        IEnumerable<DCCMeasurand>?          measurands           = null,
                                        IEnumerable<DCCUsedMethod>?         usedMethods          = null,
                                        IEnumerable<DCCSoftware>?           usedSoftware         = null,
                                        DCCMeasuringEquipmentList?          measuringEquipments  = null,
                                        IEnumerable<DCCInfluenceCondition>? influenceConditions  = null,
                                        IEnumerable<DCCStatementMetaData>?  measurementMetaData  = null,
                                        DCCReferenceAttributes?             measurandsReferences = null)
        {
            ArgumentNullException.ThrowIfNull(measurementResults);
            var arr = measurementResults.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("Ring 2 <dcc:measurementResults> requires at least one <dcc:measurementResult>.", nameof(measurementResults));

            MeasurementResults   = arr;
            Measurands           = measurands          is not null ? [.. measurands]          : null;
            MeasurandsReferences = measurandsReferences;
            UsedMethods          = usedMethods         is not null ? [.. usedMethods]         : null;
            UsedSoftware         = usedSoftware        is not null ? [.. usedSoftware]        : null;
            MeasuringEquipments  = measuringEquipments;
            InfluenceConditions  = influenceConditions is not null ? [.. influenceConditions] : null;
            MeasurementMetaData  = measurementMetaData is not null ? [.. measurementMetaData] : null;
        }

        /// <summary>
        /// Enumerates all <see cref="DCCQuantity"/> elements across all results and nested <see cref="DCCResultDataList"/> tables.
        /// </summary>
        public IEnumerable<DCCQuantity> EnumerateAllQuantities()
        {
            foreach (var mr in MeasurementResults)
            {
                foreach (var r in mr.Results)
                {
                    foreach (var item in r.Data.Items)
                    {
                        if (item.Quantity is not null)
                            yield return item.Quantity;
                        else if (item.List is not null)
                        {
                            foreach (var nested in EnumerateListQuantities(item.List))
                                yield return nested;
                        }
                    }
                }
            }
        }

        private static IEnumerable<DCCQuantity> EnumerateListQuantities(DCCResultDataList list)
        {
            foreach (var entry in list.Entries)
            {
                if (entry.Quantity is not null)
                    yield return entry.Quantity;
                else if (entry.List is not null)
                {
                    foreach (var q in EnumerateListQuantities(entry.List))
                        yield return q;
                }
            }
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            DCCContextSections.WriteTo(el, Measurands, UsedMethods, UsedSoftware, MeasuringEquipments, InfluenceConditions, MeasurementMetaData, metaDataAtEnd: true, measurandsReferences: MeasurandsReferences);
            el.Add(MeasurementResults.Select(mr => mr.ToXml(dcc + "measurementResult")));
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCMeasurementResultList? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            if (!DCCContextSections.TryReadFrom(element, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta))
                return false;

            var mrList = new List<DCCMeasurementResult>();
            foreach (var mrEl in element.Elements(dcc + "measurementResult"))
            {
                if (!DCCMeasurementResult.TryParse(mrEl, out var mr))
                    return false;
                mrList.Add(mr);
            }
            if (mrList.Count == 0)
                return false;

            result = new DCCMeasurementResultList(mrList, measurands, methods, sw, equip, conds, meta, measurandsRefs);
            return true;
        }
    }

    /// <summary>
    /// Ring 3 of a PTB Digital Calibration Certificate (<c>&lt;dcc:comment&gt;</c>),
    /// holding arbitrary bilateral / unregulated custom XML elements.
    /// </summary>
    public sealed record DCCComment
    {
        /// <summary>Gets the custom XML elements inside <c>&lt;dcc:comment&gt;</c>.</summary>
        public IReadOnlyList<XElement> Elements { get; }

        /// <summary>Creates a <see cref="DCCComment"/>.</summary>
        public DCCComment(IEnumerable<XElement> elements)
        {
            ArgumentNullException.ThrowIfNull(elements);
            Elements = [.. elements.Select(e => new XElement(e))];
        }

        internal static DCCComment FromParentElement(XElement commentElement)
            => new(commentElement.Elements().Select(el => DCCCustomXml.CloneAndHoistForeignNamespaces(el, stripIndentationWhitespace: true)));

        internal XElement ToXml(XName elementName)
            => new(elementName, Elements.Select(e => new XElement(e)));
    }

    internal static class DCCContextSections
    {
        internal static void WriteTo(XElement                             target,
                                     IReadOnlyList<DCCMeasurand>?         measurands,
                                     IReadOnlyList<DCCUsedMethod>?        usedMethods,
                                     IReadOnlyList<DCCSoftware>?          usedSoftware,
                                     DCCMeasuringEquipmentList?           measuringEquipments,
                                     IReadOnlyList<DCCInfluenceCondition>? influenceConditions,
                                     IReadOnlyList<DCCStatementMetaData>? measurementMetaData,
                                     Boolean                              metaDataAtEnd,
                                     DCCReferenceAttributes?              measurandsReferences = null)
        {
            var dcc = DCCSchema.Namespace;

            if (measurands is { Count: > 0 })
            {
                var mListEl = new XElement(dcc + "measurands", measurands.Select(m => m.ToXml(dcc + "measurand")));
                measurandsReferences?.WriteTo(mListEl);
                target.Add(mListEl);
            }

            if (usedMethods is { Count: > 0 })
                target.Add(new XElement(dcc + "usedMethods", usedMethods.Select(m => m.ToXml(dcc + "usedMethod"))));

            if (usedSoftware is { Count: > 0 })
                target.Add(new XElement(dcc + "usedSoftware", usedSoftware.Select(s => s.ToXml(dcc + "software"))));

            if (measuringEquipments is not null)
                target.Add(measuringEquipments.ToXml(dcc + "measuringEquipments"));

            if (influenceConditions is { Count: > 0 })
                target.Add(new XElement(dcc + "influenceConditions", influenceConditions.Select(c => c.ToXml(dcc + "influenceCondition"))));

            if (metaDataAtEnd && measurementMetaData is { Count: > 0 })
                target.Add(new XElement(dcc + "measurementMetaData", measurementMetaData.Select(m => m.ToXml(dcc + "metaData"))));
        }

        internal static Boolean TryReadFrom(XElement                             element,
                                            out List<DCCMeasurand>?              measurands,
                                            out DCCReferenceAttributes?          measurandsReferences,
                                            out List<DCCUsedMethod>?             usedMethods,
                                            out List<DCCSoftware>?               usedSoftware,
                                            out DCCMeasuringEquipmentList?       measuringEquipments,
                                            out List<DCCInfluenceCondition>?     influenceConditions,
                                            out List<DCCStatementMetaData>?      measurementMetaData)
        {
            measurands           = null;
            measurandsReferences = null;
            usedMethods          = null;
            usedSoftware         = null;
            measuringEquipments  = null;
            influenceConditions  = null;
            measurementMetaData  = null;

            var dcc = DCCSchema.Namespace;

            if (element.Element(dcc + "measurands") is { } mListEl)
            {
                measurands = [];
                foreach (var mEl in mListEl.Elements(dcc + "measurand"))
                {
                    if (!DCCMeasurand.TryParse(mEl, out var m)) return false;
                    measurands.Add(m);
                }
                if (measurands.Count == 0) return false;
                measurandsReferences = DCCReferenceAttributes.ReadFrom(mListEl);
            }

            if (element.Element(dcc + "usedMethods") is { } umListEl)
            {
                usedMethods = [];
                foreach (var umEl in umListEl.Elements(dcc + "usedMethod"))
                {
                    if (!DCCUsedMethod.TryParse(umEl, out var um)) return false;
                    usedMethods.Add(um);
                }
                if (usedMethods.Count == 0) return false;
            }

            if (element.Element(dcc + "usedSoftware") is { } swListEl)
            {
                usedSoftware = [];
                foreach (var sEl in swListEl.Elements(dcc + "software"))
                {
                    if (!DCCSoftware.TryParse(sEl, out var sw)) return false;
                    usedSoftware.Add(sw);
                }
                if (usedSoftware.Count == 0) return false;
            }

            if (element.Element(dcc + "measuringEquipments") is { } eqEl &&
                !DCCMeasuringEquipmentList.TryParse(eqEl, out measuringEquipments))
            {
                return false;
            }

            if (element.Element(dcc + "influenceConditions") is { } icListEl)
            {
                influenceConditions = [];
                foreach (var icEl in icListEl.Elements(dcc + "influenceCondition"))
                {
                    if (!DCCInfluenceCondition.TryParse(icEl, out var ic)) return false;
                    influenceConditions.Add(ic);
                }
                if (influenceConditions.Count == 0) return false;
            }

            if (element.Element(dcc + "measurementMetaData") is { } mmEl &&
                !DCCStatementMetaData.TryParseList(mmEl, "metaData", out measurementMetaData))
            {
                return false;
            }

            return true;
        }
    }

}
