using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Binary-encoded file attachment (<c>dcc:byteDataType</c>), used both for embedded files in rich content / data blocks
    /// and for the human-readable Ring 4 <c>&lt;dcc:document&gt;</c> (e.g. a PDF or HTML calibration report).
    /// </summary>
    public sealed record DCCByteData
    {
        /// <summary>Gets the file name (e.g. <c>calibration-report.pdf</c>).</summary>
        public String FileName { get; }

        /// <summary>Gets the MIME type (e.g. <c>application/pdf</c>).</summary>
        public String MimeType { get; }

        /// <summary>Gets the raw binary payload (serialized as Base64 in <c>&lt;dcc:dataBase64&gt;</c>).</summary>
        public Byte[] Data { get; }

        /// <summary>Gets an optional localized title.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets an optional rich description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Creates a validated <see cref="DCCByteData"/>.</summary>
        public DCCByteData(String                  fileName,
                           String                  mimeType,
                           Byte[]                  data,
                           DCCText?                name        = null,
                           DCCRichContent?         description = null,
                           DCCReferenceAttributes? references  = null)
        {
            ArgumentNullException.ThrowIfNull(fileName);
            ArgumentNullException.ThrowIfNull(data);

            FileName    = fileName;
            MimeType    = DCCEnumFormatting.RequireNotEmpty(mimeType, nameof(mimeType));
            Data        = [.. data];
            Name        = name;
            Description = description;
            References  = references;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            el.Add(new XElement(dcc + "fileName",   FileName));
            el.Add(new XElement(dcc + "mimeType",   MimeType));
            el.Add(new XElement(dcc + "dataBase64", Convert.ToBase64String(Data)));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCByteData? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc      = DCCSchema.Namespace;
            var fileName = element.Element(dcc + "fileName")?.Value;
            var mimeType = element.Element(dcc + "mimeType")?.Value;
            var b64      = element.Element(dcc + "dataBase64")?.Value;

            if (fileName is null || String.IsNullOrWhiteSpace(mimeType) || b64 is null)
                return false;

            Byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(b64.Trim());
            }
            catch (FormatException)
            {
                return false;
            }

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            result = new DCCByteData(fileName, mimeType.Trim(), bytes, name, desc, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Application-specific foreign-namespace XML container (<c>dcc:xmlType</c>).
    /// </summary>
    public sealed record DCCCustomXml(
        XElement?               Content    = null,
        DCCReferenceAttributes? References = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var el = new XElement(elementName);
            if (Content is not null)
            {
                if (Content.Name.Namespace == DCCSchema.Namespace)
                    throw new InvalidOperationException("dcc:xmlType requires child elements from a foreign (##other) XML namespace.");

                el.Add(new XElement(Content));
            }

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCCustomXml? result)
        {
            result = null;
            if (element is null)
                return false;

            var child = element.Elements().FirstOrDefault();
            if (child is not null && child.Name.Namespace == DCCSchema.Namespace)
                return false;

            result = new DCCCustomXml(child is not null ? CloneAndHoistForeignNamespaces(child, stripIndentationWhitespace: true) : null, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }

        internal static XElement CloneAndHoistForeignNamespaces(XElement source)
            => CloneAndHoistForeignNamespaces(source, stripIndentationWhitespace: false);

        internal static XElement CloneAndHoistForeignNamespaces(XElement source, Boolean stripIndentationWhitespace)
        {
            var clone = new XElement(source);

            static void HoistNode(XElement liveNode, XElement cloneNode, Dictionary<String, String> inheritedPrefixes)
            {
                var active = new Dictionary<String, String>(inheritedPrefixes, StringComparer.Ordinal);
                foreach (var attr in cloneNode.Attributes())
                {
                    if (attr.IsNamespaceDeclaration && !(attr.Name.Namespace == XNamespace.None && attr.Name.LocalName == "xmlns"))
                        active[attr.Name.LocalName] = attr.Value;
                }

                if (liveNode.Name.Namespace != XNamespace.None)
                {
                    var prefix = liveNode.GetPrefixOfNamespace(liveNode.Name.Namespace);
                    if (!String.IsNullOrEmpty(prefix) &&
                        (!active.TryGetValue(prefix, out var boundUri) || !String.Equals(boundUri, liveNode.Name.NamespaceName, StringComparison.Ordinal)))
                    {
                        cloneNode.SetAttributeValue(XNamespace.Xmlns + prefix, liveNode.Name.NamespaceName);
                        active[prefix] = liveNode.Name.NamespaceName;
                    }
                }

                foreach (var attr in liveNode.Attributes())
                {
                    if (attr.IsNamespaceDeclaration ||
                        attr.Name.Namespace == XNamespace.None ||
                        attr.Name.Namespace == XNamespace.Xml)
                    {
                        continue;
                    }

                    var prefix = liveNode.GetPrefixOfNamespace(attr.Name.Namespace);
                    if (!String.IsNullOrEmpty(prefix) &&
                        (!active.TryGetValue(prefix, out var boundUri) || !String.Equals(boundUri, attr.Name.NamespaceName, StringComparison.Ordinal)))
                    {
                        cloneNode.SetAttributeValue(XNamespace.Xmlns + prefix, attr.Name.NamespaceName);
                        active[prefix] = attr.Name.NamespaceName;
                    }
                }

                using var liveEnum  = liveNode.Elements().GetEnumerator();
                using var cloneEnum = cloneNode.Elements().GetEnumerator();
                while (liveEnum.MoveNext() && cloneEnum.MoveNext())
                    HoistNode(liveEnum.Current, cloneEnum.Current, active);
            }

            var rootScope = new Dictionary<String, String>(StringComparer.Ordinal)
            {
                ["dcc"] = DCCSchema.NamespaceUri,
                ["si"]  = DCCSchema.SINamespaceUri,
                ["xml"] = XNamespace.Xml.NamespaceName
            };
            HoistNode(source, clone, rootScope);

            if (stripIndentationWhitespace)
                StripIndentationWhitespace(clone, inheritedPreserve: false);

            return clone;
        }

        private static void StripIndentationWhitespace(XElement element, Boolean inheritedPreserve)
        {
            var xmlSpace = element.Attribute(XNamespace.Xml + "space")?.Value;
            var preserve = xmlSpace switch
            {
                "preserve" => true,
                "default"  => false,
                _          => inheritedPreserve
            };

            if (!preserve && element.Elements().Any())
            {
                var hasNonWhitespaceText = element.Nodes().Any(n => n is XText t and not XCData && !String.IsNullOrWhiteSpace(t.Value));
                if (!hasNonWhitespaceText)
                {
                    var indentNodes = element.Nodes().Where(n => n is XText t and not XCData && String.IsNullOrWhiteSpace(t.Value)).ToArray();
                    foreach (var n in indentNodes)
                        n.Remove();
                }
            }

            foreach (var child in element.Elements())
                StripIndentationWhitespace(child, preserve);
        }
    }

    /// <summary>
    /// List of <c>xs:IDREF</c> element references (<c>dcc:refListType</c>).
    /// </summary>
    public sealed record DCCRefList
    {
        /// <summary>Gets the non-empty list of optional <c>refId</c> entries (each <c>&lt;dcc:ref refId="..."/&gt;</c>).</summary>
        public IReadOnlyList<String?> TargetRefIds { get; }

        /// <summary>Gets an optional name.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets an optional description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets an optional <c>id</c> attribute (added in DCC v3.4.0-rc.4).</summary>
        public String? Id { get; }

        /// <summary>Gets optional <c>refType</c> tokens.</summary>
        public IReadOnlyList<String> RefTypes { get; }

        /// <summary>Gets an optional non-negative <c>index</c> attribute.</summary>
        public Int32? Index { get; }

        /// <summary>Creates a validated <see cref="DCCRefList"/>.</summary>
        public DCCRefList(IEnumerable<String?> targetRefIds,
                          DCCText?             name        = null,
                          DCCRichContent?      description = null,
                          String?              id          = null,
                          IEnumerable<String>? refTypes    = null,
                          Int32?               index       = null)
        {
            ArgumentNullException.ThrowIfNull(targetRefIds);
            var arr = targetRefIds.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("dcc:refListType requires at least one <dcc:ref> entry.", nameof(targetRefIds));

            if (index is < 0)
                throw new ArgumentOutOfRangeException(nameof(index), "Index must be non-negative.");

            TargetRefIds = arr;
            Name         = name;
            Description  = description;
            Id           = String.IsNullOrWhiteSpace(id) ? null : id.Trim();
            RefTypes     = refTypes is not null ? [.. refTypes.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim())] : [];
            Index        = index;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            foreach (var refId in TargetRefIds)
            {
                var refEl = new XElement(dcc + "ref");
                if (!String.IsNullOrWhiteSpace(refId))
                    refEl.SetAttributeValue("refId", refId.Trim());
                el.Add(refEl);
            }

            if (!String.IsNullOrWhiteSpace(Id))
                el.SetAttributeValue("id", Id);

            if (RefTypes.Count > 0)
                el.SetAttributeValue("refType", DSIXmlFormatting.JoinXmlList(RefTypes));

            if (Index.HasValue)
                el.SetAttributeValue("index", Index.Value.ToString(CultureInfo.InvariantCulture));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCRefList? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc    = DCCSchema.Namespace;
            var refEls = element.Elements(dcc + "ref").ToArray();
            if (refEls.Length == 0)
                return false;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            Int32? idx = null;
            if (element.Attribute("index") is { } idxAttr)
            {
                if (!Int32.TryParse(idxAttr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIdx) || parsedIdx < 0)
                    return false;

                idx = parsedIdx;
            }

            result = new DCCRefList(
                refEls.Select(r => r.Attribute("refId")?.Value),
                name,
                desc,
                element.Attribute("id")?.Value,
                DSIXmlFormatting.SplitXmlList(element.Attribute("refType")?.Value),
                idx);
            return true;
        }
    }

    /// <summary>
    /// Discriminated union representing the value payload of <c>dcc:primitiveQuantityGroup</c>
    /// (plus <c>si:list</c> when used inside <c>dcc:quantityType</c>):
    /// either a D-SI v2.3.0 <see cref="IDSIQuantity"/>, a <c>&lt;dcc:noQuantity&gt;</c> rich block,
    /// or a <c>&lt;dcc:charsXMLList&gt;</c> token list.
    /// </summary>
    public sealed record DCCQuantityValue
    {
        /// <summary>Gets the D-SI v2.3.0 quantity payload when this value holds a numeric/SI quantity.</summary>
        public IDSIQuantity? DSIQuantityValue { get; }

        /// <summary>Gets the <c>&lt;dcc:noQuantity&gt;</c> rich content when no numeric quantity applies.</summary>
        public DCCRichContent? NoQuantity { get; }

        /// <summary>Gets the whitespace-free character tokens when represented as <c>&lt;dcc:charsXMLList&gt;</c>.</summary>
        public IReadOnlyList<String>? CharsXmlList { get; }

        private DCCQuantityValue(IDSIQuantity? dsi, DCCRichContent? noQty, IReadOnlyList<String>? chars)
        {
            DSIQuantityValue = dsi;
            NoQuantity       = noQty;
            CharsXmlList     = chars;
        }

        /// <summary>Wraps a D-SI v2.3.0 <see cref="IDSIQuantity"/>.</summary>
        public static DCCQuantityValue FromDSI(IDSIQuantity quantity)
        {
            ArgumentNullException.ThrowIfNull(quantity);
            return new(quantity, null, null);
        }

        /// <summary>Wraps a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/> as a D-SI <see cref="DSIReal"/>.</summary>
        public static DCCQuantityValue FromMetrological(MetrologicalValue value)
            => FromDSI(value.ToDSIReal());

        /// <summary>Creates a <c>&lt;dcc:noQuantity&gt;</c> value.</summary>
        public static DCCQuantityValue FromNoQuantity(DCCRichContent content)
        {
            ArgumentNullException.ThrowIfNull(content);
            return new(null, content, null);
        }

        /// <summary>Creates a <c>&lt;dcc:charsXMLList&gt;</c> value from whitespace-free tokens.</summary>
        public static DCCQuantityValue FromCharsXmlList(IEnumerable<String> tokens)
        {
            ArgumentNullException.ThrowIfNull(tokens);
            var arr = tokens.ToArray();
            if (arr.Any(t => String.IsNullOrWhiteSpace(t) || t.Any(Char.IsWhiteSpace)))
                throw new ArgumentException("Each token in dcc:charsXMLList must be non-empty and free of whitespace.", nameof(tokens));

            return new(null, null, arr);
        }

        /// <summary>Implicitly wraps a <see cref="DSIReal"/>.</summary>
        public static implicit operator DCCQuantityValue(DSIReal real)
            => FromDSI(real);

        /// <summary>Implicitly wraps a <see cref="MetrologicalValue"/>.</summary>
        public static implicit operator DCCQuantityValue(MetrologicalValue value)
            => FromMetrological(value);

        internal XElement ToXml(Boolean allowSIList)
        {
            var dcc = DCCSchema.Namespace;

            if (NoQuantity is not null)
                return NoQuantity.ToXml(dcc + "noQuantity");

            if (CharsXmlList is not null)
                return new XElement(dcc + "charsXMLList", DSIXmlFormatting.JoinXmlList(CharsXmlList));

            var dsi = DSIQuantityValue!;
            if (!allowSIList && dsi is DSIList)
                throw new InvalidOperationException("si:list is only permitted in dcc:quantityType, not in dcc:primitiveQuantityGroup.");

            if (dsi is DSIRealList or DSIRealIntervalXmlList or DSIComplexList)
                throw new InvalidOperationException($"D-SI element '{dsi.ElementName.LocalName}' must be wrapped inside <si:list> or <si:hybrid> when placed in a DCC quantity.");

            return dsi.ToXml();
        }

        internal static Boolean TryExtractFromParent(XElement                                parent,
                                                     Boolean                                 allowSIList,
                                                     [NotNullWhen(true)] out DCCQuantityValue? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;

            if (parent.Element(dcc + "noQuantity") is { } noQtyEl)
            {
                if (!DCCRichContent.TryParse(noQtyEl, out var rc))
                    return false;

                result = FromNoQuantity(rc);
                return true;
            }

            if (parent.Element(dcc + "charsXMLList") is { } charsEl)
            {
                result = FromCharsXmlList(DSIXmlFormatting.SplitXmlList(charsEl.Value));
                return true;
            }

            String[] allowedSiNames = allowSIList
                ? ["real", "realInterval", "hybrid", "complex", "constant", "realListXMLList", "complexListXMLList", "list"]
                : ["real", "realInterval", "hybrid", "complex", "constant", "realListXMLList", "complexListXMLList"];

            foreach (var localName in allowedSiNames)
            {
                if (parent.Element(si + localName) is { } siEl)
                {
                    if (!DSIQuantity.TryParse(siEl, out var parsedDsi))
                        return false;

                    result = FromDSI(parsedDsi);
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Primitive quantity (<c>dcc:primitiveQuantityType</c>) used in formulas and used-method parameters.
    /// </summary>
    public sealed record DCCPrimitiveQuantity(
        DCCQuantityValue        Value,
        DCCText?                Name        = null,
        DCCRichContent?         Description = null,
        DCCReferenceAttributes? References  = null,
        Int32?                  Index       = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            el.Add(Value.ToXml(allowSIList: false));

            References?.WriteTo(el);
            if (Index.HasValue)
                el.SetAttributeValue("index", Index.Value.ToString(CultureInfo.InvariantCulture));

            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCPrimitiveQuantity? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            if (!DCCQuantityValue.TryExtractFromParent(element, allowSIList: false, out var val))
                return false;

            Int32? idx = null;
            if (element.Attribute("index") is { } idxAttr)
            {
                if (!Int32.TryParse(idxAttr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIdx) || parsedIdx < 0)
                    return false;

                idx = parsedIdx;
            }

            result = new DCCPrimitiveQuantity(val, name, desc, DCCReferenceAttributes.ReadFrom(element), idx);
            return true;
        }
    }

    /// <summary>
    /// Variable definition (<c>dcc:variableType</c>) inside a DCC v3.4.0 <see cref="DCCFormula"/>.
    /// Requires either a <c>si:unit</c> or a <c>dcc:domain</c> of primitive quantities.
    /// </summary>
    public sealed record DCCFormulaVariable
    {
        /// <summary>Gets an optional variable name.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets an optional description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets an optional reference list pointing to input quantities.</summary>
        public DCCRefList? InputQuantityRefList { get; }

        /// <summary>Gets the D-SI unit when the variable domain is specified via <c>&lt;si:unit&gt;</c>.</summary>
        public DSIUnit? Unit { get; }

        /// <summary>Gets the discrete/interval domain quantities when specified via <c>&lt;dcc:domain&gt;</c>.</summary>
        public IReadOnlyList<DCCPrimitiveQuantity>? Domain { get; }

        /// <summary>Gets optional XML reference attributes on the <c>&lt;dcc:domain&gt;</c> container.</summary>
        public DCCReferenceAttributes? DomainReferences { get; init; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        private DCCFormulaVariable(DCCText?                             name,
                                   DCCRichContent?                      description,
                                   DCCRefList?                          inputRefs,
                                   DSIUnit?                             unit,
                                   IReadOnlyList<DCCPrimitiveQuantity>? domain,
                                   DCCReferenceAttributes?              references,
                                   DCCReferenceAttributes?              domainReferences = null)
        {
            Name                 = name;
            Description          = description;
            InputQuantityRefList = inputRefs;
            Unit                 = unit;
            Domain               = domain;
            References           = references;
            DomainReferences     = domainReferences;
        }

        /// <summary>Creates a formula variable typed by a <see cref="DSIUnit"/>.</summary>
        public static DCCFormulaVariable FromUnit(DSIUnit                 unit,
                                                  DCCText?                name                 = null,
                                                  DCCRichContent?         description          = null,
                                                  DCCRefList?             inputQuantityRefList = null,
                                                  DCCReferenceAttributes? references           = null)
            => new(name, description, inputQuantityRefList, unit, null, references);

        /// <summary>Creates a formula variable typed by a <c>&lt;dcc:domain&gt;</c> list.</summary>
        public static DCCFormulaVariable FromDomain(IEnumerable<DCCPrimitiveQuantity> domain,
                                                    DCCText?                          name                 = null,
                                                    DCCRichContent?                   description          = null,
                                                    DCCRefList?                       inputQuantityRefList = null,
                                                    DCCReferenceAttributes?           references           = null,
                                                    DCCReferenceAttributes?           domainReferences     = null)
        {
            var arr = domain.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("Variable domain must contain at least one primitiveQuantity.", nameof(domain));

            return new(name, description, inputQuantityRefList, null, arr, references, domainReferences);
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (InputQuantityRefList is not null)
                el.Add(InputQuantityRefList.ToXml(dcc + "inputQuantityRefList"));

            if (Unit is not null)
            {
                el.Add(new XElement(si + "unit", Unit.Text));
            }
            else if (Domain is not null)
            {
                var domEl = new XElement(dcc + "domain", Domain.Select(q => q.ToXml(dcc + "primitiveQuantity")));
                DomainReferences?.WriteTo(domEl);
                el.Add(domEl);
            }

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCFormulaVariable? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DCCRefList? refs = null;
            if (element.Element(dcc + "inputQuantityRefList") is { } rEl && !DCCRefList.TryParse(rEl, out refs))
                return false;

            if (element.Element(si + "unit") is { } uEl && !String.IsNullOrWhiteSpace(uEl.Value))
            {
                result = FromUnit(new DSIUnit(uEl.Value), name, desc, refs, DCCReferenceAttributes.ReadFrom(element));
                return true;
            }

            if (element.Element(dcc + "domain") is { } domEl)
            {
                var pEls = domEl.Elements(dcc + "primitiveQuantity").ToArray();
                if (pEls.Length == 0)
                    return false;

                var list = new List<DCCPrimitiveQuantity>(pEls.Length);
                foreach (var pEl in pEls)
                {
                    if (!DCCPrimitiveQuantity.TryParse(pEl, out var pq))
                        return false;
                    list.Add(pq);
                }

                result = FromDomain(list, name, desc, refs, DCCReferenceAttributes.ReadFrom(element), DCCReferenceAttributes.ReadFrom(domEl));
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Mathematical formula or calibration curve equation (<c>dcc:formulaType</c>), expressed in LaTeX or MathML,
    /// with optional DCC v3.4.0 parameters, variables, and codomain/unit metadata.
    /// </summary>
    public sealed record DCCFormula
    {
        /// <summary>Gets the LaTeX expression when represented via <c>&lt;dcc:latex&gt;</c>.</summary>
        public String? Latex { get; }

        /// <summary>Gets the MathML XML container when represented via <c>&lt;dcc:mathml&gt;</c>.</summary>
        public DCCCustomXml? MathML { get; }

        /// <summary>Gets optional formula parameters (<c>&lt;dcc:parameters&gt;</c>).</summary>
        public IReadOnlyList<DCCPrimitiveQuantity>? Parameters { get; }

        /// <summary>Gets optional XML reference attributes on the <c>&lt;dcc:parameters&gt;</c> container.</summary>
        public DCCReferenceAttributes? ParametersReferences { get; init; }

        /// <summary>Gets optional formula variables (<c>&lt;dcc:variables&gt;</c>).</summary>
        public IReadOnlyList<DCCFormulaVariable>? Variables { get; }

        /// <summary>Gets an optional result unit (<c>&lt;si:unit&gt;</c>).</summary>
        public DSIUnit? CodomainUnit { get; }

        /// <summary>Gets an optional result codomain (<c>&lt;dcc:codomain&gt;</c>).</summary>
        public IReadOnlyList<DCCPrimitiveQuantity>? Codomain { get; }

        /// <summary>Gets optional XML reference attributes on the <c>&lt;dcc:codomain&gt;</c> container.</summary>
        public DCCReferenceAttributes? CodomainReferences { get; init; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        private DCCFormula(String?                              latex,
                           DCCCustomXml?                        mathMl,
                           IReadOnlyList<DCCPrimitiveQuantity>? parameters,
                           IReadOnlyList<DCCFormulaVariable>?   variables,
                           DSIUnit?                             codomainUnit,
                           IReadOnlyList<DCCPrimitiveQuantity>? codomain,
                           DCCReferenceAttributes?              references,
                           DCCReferenceAttributes?              parametersReferences = null,
                           DCCReferenceAttributes?              codomainReferences   = null)
        {
            Latex                = latex;
            MathML               = mathMl;
            Parameters           = parameters;
            Variables            = variables;
            CodomainUnit         = codomainUnit;
            Codomain             = codomain;
            References           = references;
            ParametersReferences = parametersReferences;
            CodomainReferences   = codomainReferences;
        }

        /// <summary>Creates a LaTeX-based <see cref="DCCFormula"/>.</summary>
        public static DCCFormula FromLatex(String                             latex,
                                           IEnumerable<DCCPrimitiveQuantity>? parameters           = null,
                                           IEnumerable<DCCFormulaVariable>?   variables            = null,
                                           DSIUnit?                           codomainUnit         = null,
                                           IEnumerable<DCCPrimitiveQuantity>? codomain             = null,
                                           DCCReferenceAttributes?            references           = null,
                                           DCCReferenceAttributes?            parametersReferences = null,
                                           DCCReferenceAttributes?            codomainReferences   = null)
        {
            ArgumentNullException.ThrowIfNull(latex);
            return new(
                latex,
                null,
                parameters is not null ? [.. parameters] : null,
                variables  is not null ? [.. variables]  : null,
                codomainUnit,
                codomain   is not null ? [.. codomain]   : null,
                references,
                parametersReferences,
                codomainReferences);
        }

        /// <summary>Creates a MathML-based <see cref="DCCFormula"/>.</summary>
        public static DCCFormula FromMathML(DCCCustomXml                       mathMl,
                                            IEnumerable<DCCPrimitiveQuantity>? parameters           = null,
                                            IEnumerable<DCCFormulaVariable>?   variables            = null,
                                            DSIUnit?                           codomainUnit         = null,
                                            IEnumerable<DCCPrimitiveQuantity>? codomain             = null,
                                            DCCReferenceAttributes?            references           = null,
                                            DCCReferenceAttributes?            parametersReferences = null,
                                            DCCReferenceAttributes?            codomainReferences   = null)
        {
            ArgumentNullException.ThrowIfNull(mathMl);
            return new(
                null,
                mathMl,
                parameters is not null ? [.. parameters] : null,
                variables  is not null ? [.. variables]  : null,
                codomainUnit,
                codomain   is not null ? [.. codomain]   : null,
                references,
                parametersReferences,
                codomainReferences);
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;
            var el  = new XElement(elementName);

            if (Latex is not null)
                el.Add(new XElement(dcc + "latex", Latex));
            else if (MathML is not null)
                el.Add(MathML.ToXml(dcc + "mathml"));

            if (Parameters is { Count: > 0 })
            {
                var paramsEl = new XElement(dcc + "parameters", Parameters.Select(p => p.ToXml(dcc + "parameter")));
                ParametersReferences?.WriteTo(paramsEl);
                el.Add(paramsEl);
            }

            if (Variables is { Count: > 0 })
                el.Add(new XElement(dcc + "variables", Variables.Select(v => v.ToXml(dcc + "variable"))));

            if (CodomainUnit is not null)
            {
                el.Add(new XElement(si + "unit", CodomainUnit.Text));
            }
            else if (Codomain is { Count: > 0 })
            {
                var codEl = new XElement(dcc + "codomain", Codomain.Select(c => c.ToXml(dcc + "primitiveQuantity")));
                CodomainReferences?.WriteTo(codEl);
                el.Add(codEl);
            }

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCFormula? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;

            String?       latex  = element.Element(dcc + "latex")?.Value;
            DCCCustomXml? mathMl = null;
            if (latex is null)
            {
                if (element.Element(dcc + "mathml") is not { } mEl || !DCCCustomXml.TryParse(mEl, out mathMl))
                    return false;
            }

            List<DCCPrimitiveQuantity>? parameters     = null;
            DCCReferenceAttributes?     parametersRefs = null;
            if (element.Element(dcc + "parameters") is { } paramsEl)
            {
                parameters = [];
                foreach (var pEl in paramsEl.Elements(dcc + "parameter"))
                {
                    if (!DCCPrimitiveQuantity.TryParse(pEl, out var pq))
                        return false;
                    parameters.Add(pq);
                }
                if (parameters.Count == 0)
                    return false;

                parametersRefs = DCCReferenceAttributes.ReadFrom(paramsEl);
            }

            List<DCCFormulaVariable>? variables = null;
            if (element.Element(dcc + "variables") is { } varsEl)
            {
                variables = [];
                foreach (var vEl in varsEl.Elements(dcc + "variable"))
                {
                    if (!DCCFormulaVariable.TryParse(vEl, out var fv))
                        return false;
                    variables.Add(fv);
                }
                if (variables.Count == 0)
                    return false;
            }

            DSIUnit? codomainUnit = null;
            if (element.Element(si + "unit") is { } uEl && !String.IsNullOrWhiteSpace(uEl.Value))
                codomainUnit = new DSIUnit(uEl.Value);

            List<DCCPrimitiveQuantity>? codomain     = null;
            DCCReferenceAttributes?     codomainRefs = null;
            if (element.Element(dcc + "codomain") is { } codEl)
            {
                codomain = [];
                foreach (var cEl in codEl.Elements(dcc + "primitiveQuantity"))
                {
                    if (!DCCPrimitiveQuantity.TryParse(cEl, out var pq))
                        return false;
                    codomain.Add(pq);
                }
                if (codomain.Count == 0)
                    return false;

                codomainRefs = DCCReferenceAttributes.ReadFrom(codEl);
            }

            result = new DCCFormula(latex, mathMl, parameters, variables, codomainUnit, codomain, DCCReferenceAttributes.ReadFrom(element), parametersRefs, codomainRefs);
            return true;
        }
    }

    /// <summary>
    /// A single content item inside a <see cref="DCCRichContent"/> block (<c>content</c>, <c>file</c>, or <c>formula</c>).
    /// </summary>
    public sealed record DCCRichContentPart
    {
        /// <summary>Gets the localized text part if this item is <c>&lt;dcc:content&gt;</c>.</summary>
        public DCCLocalizedString? Text { get; }

        /// <summary>Gets the embedded binary file if this item is <c>&lt;dcc:file&gt;</c>.</summary>
        public DCCByteData? File { get; }

        /// <summary>Gets the mathematical formula if this item is <c>&lt;dcc:formula&gt;</c>.</summary>
        public DCCFormula? Formula { get; }

        private DCCRichContentPart(DCCLocalizedString? text, DCCByteData? file, DCCFormula? formula)
        {
            Text    = text;
            File    = file;
            Formula = formula;
        }

        /// <summary>Creates a localized text part.</summary>
        public static DCCRichContentPart FromText(DCCLocalizedString text)
            => new(text, null, null);

        /// <summary>Creates a localized text part.</summary>
        public static DCCRichContentPart FromText(String text, ISO639LanguageCode? language = null)
            => new(new DCCLocalizedString(text, language), null, null);

        /// <summary>Creates an embedded file part.</summary>
        public static DCCRichContentPart FromFile(DCCByteData file)
            => new(null, file, null);

        /// <summary>Creates an embedded formula part.</summary>
        public static DCCRichContentPart FromFormula(DCCFormula formula)
            => new(null, null, formula);

        internal XElement ToXml()
        {
            var dcc = DCCSchema.Namespace;
            if (Text is not null)
                return Text.ToXml(dcc + "content");
            if (File is not null)
                return File.ToXml(dcc + "file");
            return Formula!.ToXml(dcc + "formula");
        }
    }

    /// <summary>
    /// Rich content block (<c>dcc:richContentType</c>) combining localized text paragraphs, embedded files, and formulas.
    /// </summary>
    public sealed record DCCRichContent
    {
        /// <summary>Gets an optional title.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets the ordered rich-content parts.</summary>
        public IReadOnlyList<DCCRichContentPart> Parts { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Creates a <see cref="DCCRichContent"/> block.</summary>
        public DCCRichContent(IEnumerable<DCCRichContentPart> parts,
                              DCCText?                        name       = null,
                              DCCReferenceAttributes?         references = null)
        {
            ArgumentNullException.ThrowIfNull(parts);
            Parts      = [.. parts];
            Name       = name;
            References = references;
        }

        /// <summary>Creates a single-paragraph <see cref="DCCRichContent"/>.</summary>
        public static DCCRichContent FromText(String text, ISO639LanguageCode? language = null, DCCText? name = null)
            => new([DCCRichContentPart.FromText(text, language)], name);

        /// <summary>Implicitly creates a <see cref="DCCRichContent"/> from a plain string.</summary>
        public static implicit operator DCCRichContent(String text)
            => FromText(text);

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            foreach (var part in Parts)
                el.Add(part.ToXml());

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCRichContent? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            var parts = new List<DCCRichContentPart>();
            foreach (var child in element.Elements())
            {
                if (child.Name == dcc + "name")
                    continue;

                if (child.Name == dcc + "content")
                {
                    if (!DCCLocalizedString.TryParse(child, out var ls))
                        return false;
                    parts.Add(DCCRichContentPart.FromText(ls));
                }
                else if (child.Name == dcc + "file")
                {
                    if (!DCCByteData.TryParse(child, out var bd))
                        return false;
                    parts.Add(DCCRichContentPart.FromFile(bd));
                }
                else if (child.Name == dcc + "formula")
                {
                    if (!DCCFormula.TryParse(child, out var fm))
                        return false;
                    parts.Add(DCCRichContentPart.FromFormula(fm));
                }
                else
                {
                    return false;
                }
            }

            result = new DCCRichContent(parts, name, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

}
