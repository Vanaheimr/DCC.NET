#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Lossless deterministic <b>mCBOR-DCC (v1)</b> encoder and decoder (<c>application/vnd.ptb.dcc+cbor</c>),
    /// converting <see cref="DigitalCalibrationCertificate"/> instances bijectively between PTB DCC v3.4.0 / D-SI v2.3.0
    /// and RFC 8949 Core Deterministic CBOR with first-class IANA CBOR Tag <c>44252</c> (<c>0xACDC</c>) metrology.
    /// </summary>
    public static class DCCMcborCodec
    {
        /// <summary>The official media type for binary mCBOR-DCC payloads (<c>application/vnd.ptb.dcc+cbor</c>).</summary>
        public const String MediaType = "application/vnd.ptb.dcc+cbor";

        /// <summary>The normative root <c>format</c> discriminator value (<c>mCBOR-DCC</c>).</summary>
        public const String FormatIdentifier = "mCBOR-DCC";

        /// <summary>The normative root <c>formatVersion</c> integer (<c>1</c>).</summary>
        public const Int32 FormatVersion = 1;

        private static readonly CBORJSONOptions CompactJsonOptions = new()
        {
            Indent       = false,
            UnknownItems = CBORJSONUnknownItems.Diagnostic
        };

        private static readonly CBORJSONOptions IndentedJsonOptions = new()
        {
            Indent       = true,
            UnknownItems = CBORJSONUnknownItems.Diagnostic
        };

        #region Public Entry Points

        /// <summary>
        /// Converts a <see cref="DigitalCalibrationCertificate"/> into a tagged <see cref="CBORValue"/>
        /// (<c>#6.55799(DccRootMap)</c>).
        /// </summary>
        /// <param name="certificate">The certificate to encode.</param>
        /// <param name="stripNonCanonicalXmlSignatures">
        /// When <c>false</c> (default), throws <see cref="InvalidOperationException"/> if the certificate carries XMLDSig
        /// signatures that were computed over non-canonical XML whitespace/element ordering. When <c>true</c>, omits
        /// non-canonical XML signatures from the encoded mCBOR document.
        /// </param>
        public static CBORValue EncodeToValue(DigitalCalibrationCertificate certificate,
                                              Boolean                       stripNonCanonicalXmlSignatures = false)
        {
            ArgumentNullException.ThrowIfNull(certificate);

            if (certificate.HasNonCanonicalXmlSignatures && !stripNonCanonicalXmlSignatures)
            {
                throw new InvalidOperationException(
                    "Cannot encode DigitalCalibrationCertificate with non-canonical XML signatures to mCBOR-DCC because reconstructing Canonical DCC-XML would alter the signed Exclusive-C14N XML digest. Sign Canonical DCC-XML (ToCanonicalXmlString) or pass stripNonCanonicalXmlSignatures: true.");
            }

            var includeXmlSigs = !(certificate.HasNonCanonicalXmlSignatures && stripNonCanonicalXmlSignatures);
            var rootMap        = EncodeRootMap(certificate, includeXmlSigs);
            return CBORValue.Tagged(CBORTag.SelfDescribedCBOR, rootMap);
        }

        /// <summary>
        /// Encodes a <see cref="DigitalCalibrationCertificate"/> into deterministic RFC 8949 binary <c>mCBOR-DCC</c> bytes
        /// (<c>CBORWriterOptions.Canonical</c>, outer IANA Self-Described CBOR Tag <c>55799</c>).
        /// </summary>
        public static Byte[] EncodeToBytes(DigitalCalibrationCertificate certificate,
                                           Boolean                       stripNonCanonicalXmlSignatures = false)
        {
            var encoded = EncodeToValue(certificate, stripNonCanonicalXmlSignatures).ToByteArray(CBORWriterOptions.Canonical);
            DCCResourceLimits.Default.CheckCbor(encoded);
            return encoded;
        }

        /// <summary>
        /// Renders a <see cref="DigitalCalibrationCertificate"/> as human-readable <c>mJSON-DCC</c> text via <see cref="CBORJSON"/>,
        /// where all CBOR Tag <c>44252</c> readings appear as canonical metrological strings.
        /// </summary>
        public static String EncodeToJsonString(DigitalCalibrationCertificate certificate,
                                                Boolean                       indented                       = false,
                                                Boolean                       stripNonCanonicalXmlSignatures = false)
        {
            var cbor = EncodeToValue(certificate, stripNonCanonicalXmlSignatures);
            return CBORJSON.ToJSONText(cbor, indented ? IndentedJsonOptions : CompactJsonOptions);
        }

        /// <summary>
        /// Decodes a <see cref="DigitalCalibrationCertificate"/> from a <see cref="CBORValue"/> (<c>#6.55799(DccRootMap)</c>).
        /// </summary>
        public static DigitalCalibrationCertificate DecodeFromValue(CBORValue value, DCCResourceLimits? limits = null)
        {
            limits ??= DCCResourceLimits.Default;
            limits.CheckTree(value);
            return DecodeParsed(value, limits);
        }

        internal static DigitalCalibrationCertificate DecodeParsed(CBORValue value, DCCResourceLimits limits)
        {
            var rootMapVal = value.HasTag(CBORTag.SelfDescribedCBOR) ? value.UntaggedValue : value;
            if (rootMapVal.Kind != CBORValueKind.Map)
                throw new FormatException($"Expected mCBOR-DCC root map, but found CBOR '{rootMapVal.Kind}'.");

            return DecodeRootMap(rootMapVal, limits);
        }

        /// <summary>
        /// Decodes a <see cref="DigitalCalibrationCertificate"/> from deterministic binary <c>mCBOR-DCC</c> bytes,
        /// strictly enforcing RFC 8949 §4.2.1 / §4.2.2 deterministic encoding (<see cref="CBORReaderOptions.Canonical"/>).
        /// </summary>
        public static DigitalCalibrationCertificate DecodeFromBytes(ReadOnlySpan<Byte> mcborBytes, DCCResourceLimits? limits = null)
        {
            var parsed = (limits ?? DCCResourceLimits.Default).ParseCbor(mcborBytes);
            if (!parsed.HasTag(CBORTag.SelfDescribedCBOR))
                throw new FormatException("Unsigned mCBOR-DCC payload must be wrapped in IANA Self-Described CBOR Tag 55799 (0xd9d9f7).");

            return DecodeParsed(parsed, limits ?? DCCResourceLimits.Default);
        }

        /// <summary>
        /// Automatically detects and parses an unsigned <c>mCBOR-DCC</c> document (Tag <c>55799</c>),
        /// a signed <c>mCBOR-DCC</c> <c>COSE_Sign</c> envelope (Tag <c>98</c>, optionally preceded by Tag <c>55799</c>, unwrapping its payload),
        /// or a UTF-8 <c>DCC-XML</c> document.
        /// </summary>
        /// <remarks>
        /// Note that when <paramref name="data"/> is a Tag <c>98</c> <c>COSE_Sign</c> envelope, <see cref="ParseAuto"/>
        /// extracts and decodes the inner payload without verifying cryptographic signatures; use <see cref="DCCMcborSignature.Verify(ReadOnlySpan{Byte}, DCCSignaturePolicy, ReadOnlySpan{Byte})"/>
        /// to verify signatures.
        /// </remarks>
        public static DigitalCalibrationCertificate ParseAuto(ReadOnlySpan<Byte> data,
                                                              Boolean            validateXmlSchema = false, DCCResourceLimits? limits = null)
        {
            limits ??= DCCResourceLimits.Default;
            limits.Bytes(data.Length);
            if (data.IsEmpty)
                throw new FormatException("Cannot parse an empty DCC payload.");

            // 1. Self-Described CBOR Tag 55799 (0xD9 0xD9 0xF7)
            if (data.Length >= 3 && data[0] == 0xD9 && data[1] == 0xD9 && data[2] == 0xF7)
            {
                var cbor  = limits.ParseCbor(data);
                var inner = cbor.UntaggedValue;
                if (inner.HasTag(CBORTag.COSESign))
                    return ExtractCertificateFromCoseSign(inner.UntaggedValue, limits);

                return DecodeParsed(cbor, limits);
            }

            // 2. COSE_Sign Tag 98 (0xD8 0x62)
            if (data.Length >= 2 && data[0] == 0xD8 && data[1] == 0x62)
            {
                var cbor = limits.ParseCbor(data);
                return ExtractCertificateFromCoseSign(cbor.UntaggedValue, limits);
            }

            // 3. UTF-8 DCC-XML (after optional UTF-8 BOM and leading XML whitespace)
            var slice = data;
            if (slice.Length >= 3 && slice[0] == 0xEF && slice[1] == 0xBB && slice[2] == 0xBF)
                slice = slice[3..];

            var idx = 0;
            while (idx < slice.Length && slice[idx] is (Byte) ' ' or (Byte) '\t' or (Byte) '\r' or (Byte) '\n')
                idx++;

            if (idx < slice.Length && slice[idx] == (Byte) '<')
            {
                var xmlText = Encoding.UTF8.GetString(slice);
                return DigitalCalibrationCertificate.Parse(xmlText, validateSchema: validateXmlSchema, limits: limits);
            }

            throw new FormatException("Unrecognized DCC payload format (expected Tag 55799 mCBOR-DCC, Tag 98 COSE_Sign mCBOR-DCC, or UTF-8 DCC-XML).");
        }

        private static DigitalCalibrationCertificate ExtractCertificateFromCoseSign(CBORValue coseArray, DCCResourceLimits limits)
        {
            if (coseArray.Kind != CBORValueKind.Array || coseArray.Count != 4)
                throw new FormatException("COSE_Sign (Tag 98) must wrap a 4-element CBOR array.");

            var payloadItem = coseArray.ItemAt(2);
            if (payloadItem.Kind != CBORValueKind.ByteString)
                throw new FormatException("COSE_Sign payload in mCBOR-DCC must be a non-null byte string.");

            var slots = coseArray.ItemAt(3);
            if (slots.Kind != CBORValueKind.Array) throw new FormatException("Expected COSE signatures.");
            limits.Signatures(slots.Count);
            if (coseArray.ItemAt(0).Kind == CBORValueKind.ByteString)
                limits.CheckCbor(coseArray.ItemAt(0).AsBytes());
            foreach (var slot in slots.AsArray())
                if (slot.Kind == CBORValueKind.Array && slot.Count > 0 && slot.ItemAt(0).Kind == CBORValueKind.ByteString)
                    limits.CheckCbor(slot.ItemAt(0).AsBytes());

            return DecodeFromBytes(payloadItem.AsBytes(), limits);
        }

        #endregion

        #region 1. Primitives: DsiNumber, Attributes, AttributedList, XmlAstNode

        internal static CBORValue EncodeDsiDecimal(Decimal value)
        {
            // Neither an integer nor a Tag 4 mantissa can carry the sign of zero.
            if (DSIXmlFormatting.IsNegativeZero(value))
                return CBORValue.FromText(DSIXmlFormatting.FormatDecimal(value));

            Span<Int32> bits = stackalloc Int32[4];
            Decimal.GetBits(value, bits);
            var scale = (Byte) ((bits[3] >> 16) & 0xFF);

            return scale == 0
                ? CBORValue.FromBigInteger(new BigInteger(value))
                : CBORValue.FromDecimal(value);
        }

        internal static Decimal DecodeDsiDecimal(CBORValue value, String fieldName)
        {
            if (value.Kind == CBORValueKind.TextString)
            {
                var token = value.AsText();
                if (token.Length <= 31 &&
                    DSIXmlFormatting.TryParseDecimal(token, out var zero) &&
                    DSIXmlFormatting.IsNegativeZero(zero) &&
                    token == DSIXmlFormatting.FormatDecimal(zero))
                    return zero;

                throw new FormatException($"Invalid negative zero at '{fieldName}'.");
            }

            try
            {
                return value.AsDecimal();
            }
            catch (Exception ex) when (ex is CBORException or OverflowException)
            {
                throw new FormatException($"Invalid DsiNumber decimal at '{fieldName}': {ex.Message}", ex);
            }
        }

        internal static CBORValue EncodeDsiDouble(Double value)
        {
            if (Double.IsNaN(value))
                return CBORValue.FromHalf(Half.NaN);

            if (Double.IsPositiveInfinity(value))
                return CBORValue.FromHalf(Half.PositiveInfinity);

            if (Double.IsNegativeInfinity(value))
                return CBORValue.FromHalf(Half.NegativeInfinity);

            if (value == 0 && Double.IsNegative(value))
                return CBORValue.FromText("-0");

            var text = value.ToString(CultureInfo.InvariantCulture);
            if (Decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dec))
                return EncodeDsiDecimal(dec);

            return EncodeScientificStringAsTag4(text);
        }

        private static CBORValue EncodeScientificStringAsTag4(String text)
        {
            var eIdx = text.IndexOfAny(['e', 'E']);
            if (eIdx < 0)
                throw new FormatException($"Cannot encode numeric token '{text}' as DsiNumber.");

            var mantissaPart = text[..eIdx];
            var expPart      = Int32.Parse(text[(eIdx + 1)..], CultureInfo.InvariantCulture);
            var dotIdx       = mantissaPart.IndexOf('.');
            Int32 fracDigits = 0;
            String digitsOnly;
            if (dotIdx >= 0)
            {
                fracDigits = mantissaPart.Length - dotIdx - 1;
                digitsOnly = String.Concat(mantissaPart.AsSpan(0, dotIdx), mantissaPart.AsSpan(dotIdx + 1));
            }
            else
            {
                digitsOnly = mantissaPart;
            }

            var mantissa = BigInteger.Parse(digitsOnly, CultureInfo.InvariantCulture);
            var exponent = expPart - fracDigits;
            return exponent == 0
                ? CBORValue.FromBigInteger(mantissa)
                : CBORValue.Tagged(CBORTag.DecimalFraction, CBORValue.FromArray(CBORValue.FromInt64(exponent), CBORValue.FromBigInteger(mantissa)));
        }

        internal static Double DecodeDsiDouble(CBORValue value, String fieldName)
        {
            if (value.Kind is CBORValueKind.HalfFloat or CBORValueKind.SingleFloat or CBORValueKind.DoubleFloat)
                return value.AsDouble();

            if (value.Kind == CBORValueKind.TextString && value.AsText() == "-0")
                return -0.0;

            try
            {
                return (Double) value.AsDecimal();
            }
            catch (OverflowException)
            {
                if (value.HasTag(CBORTag.DecimalFraction) && value.UntaggedValue.Kind == CBORValueKind.Array && value.UntaggedValue.Count == 2)
                {
                    var exp  = (Int64) value.UntaggedValue.ItemAt(0).AsInt128();
                    var mant = value.UntaggedValue.ItemAt(1).AsBigInteger();
                    var str  = $"{mant}e{exp}";
                    if (Double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                        return parsed;
                }
                throw new FormatException($"DsiNumber at '{fieldName}' overflows IEEE-754 Double.");
            }
            catch (CBORException ex)
            {
                throw new FormatException($"Invalid DsiNumber at '{fieldName}': {ex.Message}", ex);
            }
        }

        private static void AddReferences(List<KeyValuePair<CBORValue, CBORValue>> entries, DCCReferenceAttributes? refs, Boolean allowRefType = true)
        {
            if (refs is null || refs.IsEmpty)
                return;

            if (!String.IsNullOrWhiteSpace(refs.Id))
                AddText(entries, "id", refs.Id);

            if (refs.RefIds.Count > 0)
                AddTextArray(entries, "refId", refs.RefIds);

            if (allowRefType && refs.RefTypes.Count > 0)
                AddTextArray(entries, "refType", refs.RefTypes);
        }

        private static DCCReferenceAttributes? ReadReferences(Dictionary<String, CBORValue> map, Boolean allowRefType = true)
        {
            var id       = OptionalText(map, "id");
            var refIds   = OptionalTextArray(map, "refId");
            var refTypes = allowRefType ? OptionalTextArray(map, "refType") : null;

            if (id is null && refIds is null && refTypes is null)
                return null;

            var attrs = new DCCReferenceAttributes(id, refIds, refTypes);
            return attrs.IsEmpty ? null : attrs;
        }

        private static CBORValue EncodeAttributedList<T>(IReadOnlyList<T>        items,
                                                         DCCReferenceAttributes? refs,
                                                         Func<T, CBORValue>      itemEncoder)
        {
            var encodedItems = CBORValue.FromArray(items.Select(itemEncoder));
            if (refs is null || refs.IsEmpty)
                return encodedItems;

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(4)
            {
                new(CBORValue.FromText("items"), encodedItems)
            };
            AddReferences(entries, refs);
            return CBORValue.FromMap(entries);
        }

        private static (List<T> Items, DCCReferenceAttributes? References) DecodeAttributedList<T>(
            CBORValue          container,
            String             fieldName,
            Func<CBORValue, T> itemDecoder)
        {
            if (container.Kind == CBORValueKind.Array)
            {
                var arr  = container.AsArray();
                var list = new List<T>(arr.Count);
                foreach (var el in arr)
                    list.Add(itemDecoder(el));
                return (list, null);
            }

            if (container.Kind == CBORValueKind.Map)
            {
                var map      = IndexMap(container, fieldName);
                var itemsVal = RequireField(map, "items", fieldName);
                if (itemsVal.Kind != CBORValueKind.Array)
                    throw new FormatException($"Expected 'items' array in attributed list '{fieldName}'.");

                var arr  = itemsVal.AsArray();
                var list = new List<T>(arr.Count);
                foreach (var el in arr)
                    list.Add(itemDecoder(el));
                return (list, ReadReferences(map));
            }

            throw new FormatException($"Expected array or attributed-list map at '{fieldName}', found '{container.Kind}'.");
        }

        private static Dictionary<String, String> CreateRootXmlScope()
            => new(StringComparer.Ordinal)
            {
                ["dcc"] = DCCSchema.NamespaceUri,
                ["si"]  = DCCSchema.SINamespaceUri,
                ["xml"] = XNamespace.Xml.NamespaceName
            };

        internal static CBORValue EncodeXmlAstNode(XElement element)
            => EncodeXmlAstNode(element, inheritedDefaultNs: String.Empty, inheritedPrefixes: CreateRootXmlScope());

        private static CBORValue EncodeXmlAstNode(XElement                            element,
                                                  String                              inheritedDefaultNs,
                                                  IReadOnlyDictionary<String, String> inheritedPrefixes)
        {
            var entries      = new List<KeyValuePair<CBORValue, CBORValue>>(6);
            var localName    = element.Name.LocalName;
            var nsUri        = element.Name.NamespaceName;
            var prefix       = !String.IsNullOrEmpty(nsUri) ? element.GetPrefixOfNamespace(element.Name.Namespace) : null;
            var nextDefault  = inheritedDefaultNs;
            var nextPrefixes = new Dictionary<String, String>(inheritedPrefixes, StringComparer.Ordinal);
            var nsDecls      = new List<(String Prefix, String Uri)>();
            var attrs        = new List<CBORValue>();

            foreach (var attr in element.Attributes())
            {
                if (attr.IsNamespaceDeclaration)
                {
                    var declPrefix = attr.Name.Namespace == XNamespace.None && attr.Name.LocalName == "xmlns"
                                         ? String.Empty
                                         : attr.Name.LocalName;
                    nsDecls.Add((declPrefix, attr.Value));
                    if (declPrefix.Length == 0)
                        nextDefault = attr.Value;
                    else
                        nextPrefixes[declPrefix] = attr.Value;
                }
            }

            // Detached DCCCustomXml subtrees no longer have the certificate root as an
            // ancestor. Reuse its implicit bindings unless a local declaration wins.
            if (String.IsNullOrEmpty(prefix) && nsUri != nextDefault)
            {
                var rootPrefix = nsUri == DCCSchema.SINamespaceUri ? "si" :
                                 nsUri == DCCSchema.NamespaceUri   ? "dcc" : null;
                if (rootPrefix is not null && nextPrefixes.TryGetValue(rootPrefix, out var uri) && uri == nsUri)
                    prefix = rootPrefix;
            }

            // Ensure element namespace is declared if constructed programmatically in C# without explicit xmlns XAttribute
            if (!String.IsNullOrEmpty(nsUri))
            {
                if (String.IsNullOrEmpty(prefix))
                {
                    if (!String.Equals(nextDefault, nsUri, StringComparison.Ordinal))
                    {
                        nsDecls.Add((String.Empty, nsUri));
                        nextDefault = nsUri;
                    }
                }
                else if (!nextPrefixes.TryGetValue(prefix, out var boundUri) || !String.Equals(boundUri, nsUri, StringComparison.Ordinal))
                {
                    nsDecls.Add((prefix, nsUri));
                    nextPrefixes[prefix] = nsUri;
                }
            }

            foreach (var attr in element.Attributes())
            {
                if (attr.IsNamespaceDeclaration)
                    continue;

                var attrEntries = new List<KeyValuePair<CBORValue, CBORValue>>(4)
                {
                    new(CBORValue.FromText("name"),  CBORValue.FromText(attr.Name.LocalName)),
                    new(CBORValue.FromText("value"), CBORValue.FromText(attr.Value))
                };

                var attrNs = attr.Name.NamespaceName;
                if (!String.IsNullOrEmpty(attrNs))
                {
                    AddText(attrEntries, "ns", attrNs);
                    var attrPrefix = attr.Name.Namespace == XNamespace.Xml
                                         ? "xml"
                                         : element.GetPrefixOfNamespace(attr.Name.Namespace);
                    if (!String.IsNullOrEmpty(attrPrefix))
                    {
                        AddText(attrEntries, "prefix", attrPrefix);
                        if (attrPrefix != "xml" &&
                            (!nextPrefixes.TryGetValue(attrPrefix, out var boundAttrUri) || !String.Equals(boundAttrUri, attrNs, StringComparison.Ordinal)))
                        {
                            nsDecls.Add((attrPrefix, attrNs));
                            nextPrefixes[attrPrefix] = attrNs;
                        }
                    }
                }

                attrs.Add(CBORValue.FromMap(attrEntries));
            }

            AddText(entries, "name", localName);
            if (!String.IsNullOrEmpty(nsUri))
                AddText(entries, "ns", nsUri);
            if (!String.IsNullOrEmpty(prefix))
                AddText(entries, "prefix", prefix);

            if (nsDecls.Count > 0)
            {
                var nsEntries = new List<KeyValuePair<CBORValue, CBORValue>>(nsDecls.Count);
                foreach (var (declPrefix, declUri) in nsDecls)
                    nsEntries.Add(new(CBORValue.FromText(declPrefix), CBORValue.FromText(declUri)));
                entries.Add(new(CBORValue.FromText("nsDecls"), CBORValue.FromMap(nsEntries)));
            }

            if (attrs.Count > 0)
                entries.Add(new(CBORValue.FromText("attrs"), CBORValue.FromArray(attrs)));

            var children = new List<CBORValue>();
            foreach (var node in element.Nodes())
            {
                switch (node)
                {
                    case XElement childEl:
                        children.Add(EncodeXmlAstNode(childEl, nextDefault, nextPrefixes));
                        break;

                    case XCData cdata:
                        children.Add(CBORValue.FromMap([new(CBORValue.FromText("cdata"), CBORValue.FromText(cdata.Value))]));
                        break;

                    case XText text:
                        children.Add(CBORValue.FromText(text.Value));
                        break;

                    case XComment comment:
                        children.Add(CBORValue.FromMap([new(CBORValue.FromText("comment"), CBORValue.FromText(comment.Value))]));
                        break;
                }
            }

            if (children.Count > 0)
                entries.Add(new(CBORValue.FromText("children"), CBORValue.FromArray(children)));

            return CBORValue.FromMap(entries);
        }

        internal static XElement DecodeXmlAstNode(CBORValue nodeValue)
            => DecodeXmlAstNode(nodeValue, parentElement: null);

        private static XElement DecodeXmlAstNode(CBORValue nodeValue, XElement? parentElement)
        {
            var map    = IndexMap(nodeValue, "XmlAstNode");
            var name   = RequireText(map, "name", "XmlAstNode");
            var ns     = OptionalText(map, "ns");
            var prefix = OptionalText(map, "prefix");

            XName xName = !String.IsNullOrEmpty(ns) ? XNamespace.Get(ns) + name : XName.Get(name);
            var el      = new XElement(xName);
            parentElement?.Add(el);

            if (map.TryGetValue("nsDecls", out var nsDeclsVal))
            {
                var declMap = IndexMap(nsDeclsVal, "XmlAstNode.nsDecls");
                foreach (var (declPrefix, declUriVal) in declMap)
                {
                    var declUri = declUriVal.AsText();
                    if (declPrefix.Length == 0)
                        el.SetAttributeValue("xmlns", declUri);
                    else
                        el.SetAttributeValue(XNamespace.Xmlns + declPrefix, declUri);
                }
            }

            if (!String.IsNullOrEmpty(prefix) &&
                !String.IsNullOrEmpty(ns) &&
                prefix is not ("dcc" or "si" or "xml") &&
                el.GetPrefixOfNamespace(XNamespace.Get(ns)) != prefix)
            {
                el.SetAttributeValue(XNamespace.Xmlns + prefix, ns);
            }

            if (map.TryGetValue("attrs", out var attrsVal))
            {
                if (attrsVal.Kind != CBORValueKind.Array)
                    throw new FormatException("XmlAstNode.attrs must be an array.");

                foreach (var attrItem in attrsVal.AsArray())
                {
                    var attrMap    = IndexMap(attrItem, "XmlAstAttr");
                    var attrName   = RequireText(attrMap, "name", "XmlAstAttr");
                    var attrValue  = RequireText(attrMap, "value", "XmlAstAttr");
                    var attrNs     = OptionalText(attrMap, "ns");
                    var attrPrefix = OptionalText(attrMap, "prefix");

                    if (!String.IsNullOrEmpty(attrPrefix) &&
                        !String.IsNullOrEmpty(attrNs) &&
                        attrPrefix is not ("dcc" or "si" or "xml") &&
                        el.GetPrefixOfNamespace(XNamespace.Get(attrNs)) is null)
                    {
                        el.SetAttributeValue(XNamespace.Xmlns + attrPrefix, attrNs);
                    }

                    XName xAttrName = !String.IsNullOrEmpty(attrNs) ? XNamespace.Get(attrNs) + attrName : XName.Get(attrName);
                    el.SetAttributeValue(xAttrName, attrValue);
                }
            }

            if (map.TryGetValue("children", out var childrenVal))
            {
                if (childrenVal.Kind != CBORValueKind.Array)
                    throw new FormatException("XmlAstNode.children must be an array.");

                foreach (var child in childrenVal.AsArray())
                {
                    if (child.Kind == CBORValueKind.TextString)
                    {
                        el.Add(new XText(child.AsText()));
                    }
                    else if (child.Kind == CBORValueKind.Map)
                    {
                        var childMap = IndexMap(child, "XmlAstChild");
                        if (childMap.TryGetValue("cdata", out var cdataVal))
                            el.Add(new XCData(cdataVal.AsText()));
                        else if (childMap.TryGetValue("comment", out var commentVal))
                            el.Add(new XComment(commentVal.AsText()));
                        else
                            _ = DecodeXmlAstNode(child, parentElement: el);
                    }
                    else
                    {
                        throw new FormatException($"Unsupported XmlAstChild CBOR kind '{child.Kind}'.");
                    }
                }
            }

            return el;
        }

        #endregion

        #region 2. D-SI v2.3.0 Quantities & Uncertainties (§3.5)

        private static CBORValue EncodeDsiUnitPid(DSIUnitPid pid)
            => CBORValue.FromMap(
            [
                new(CBORValue.FromText("framework"), CBORValue.FromText(pid.Framework == DSIPidFramework.SIDF ? "SIDF" : "QUDT")),
                new(CBORValue.FromText("pid"),       CBORValue.FromText(pid.Pid))
            ]);

        private static CBORValue EncodeDsiQuantityKindPid(DSIQuantityKindPid pid)
            => CBORValue.FromMap(
            [
                new(CBORValue.FromText("framework"), CBORValue.FromText(pid.Framework == DSIPidFramework.SIDF ? "SIDF" : "QUDT")),
                new(CBORValue.FromText("pid"),       CBORValue.FromText(pid.Pid))
            ]);

        private static DSIUnitPid DecodeDsiUnitPid(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            var fw  = ParsePidFramework(RequireText(map, "framework", fieldName), fieldName);
            var pid = RequireText(map, "pid", fieldName);
            return new DSIUnitPid(fw, pid);
        }

        private static DSIQuantityKindPid DecodeDsiQuantityKindPid(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            var fw  = ParsePidFramework(RequireText(map, "framework", fieldName), fieldName);
            var pid = RequireText(map, "pid", fieldName);
            return new DSIQuantityKindPid(fw, pid);
        }

        private static DSIPidFramework ParsePidFramework(String text, String fieldName) => text switch
        {
            "SIDF" => DSIPidFramework.SIDF,
            "QUDT" => DSIPidFramework.QUDT,
            _      => throw new FormatException($"Invalid DsiPid framework '{text}' at '{fieldName}'.")
        };

        private static CBORValue EncodeDsiQuantity(IDSIQuantity quantity) => quantity switch
        {
            DSIReal real                          => EncodeDsiReal(real),
            DSIRealInterval interval              => EncodeDsiRealInterval(interval),
            DSIConstant constant                  => EncodeDsiConstant(constant),
            DSIComplex complex                    => EncodeDsiComplex(complex),
            DSIHybrid hybrid                      => EncodeDsiHybrid(hybrid),
            DSIRealList realList                  => EncodeDsiRealList(realList),
            DSIRealListXmlList realXmlList        => EncodeDsiRealListXmlList(realXmlList),
            DSIRealIntervalXmlList intervalList   => EncodeDsiRealIntervalXmlList(intervalList),
            DSIComplexList complexList            => EncodeDsiComplexList(complexList),
            DSIComplexListXmlList complexXmlList  => EncodeDsiComplexListXmlList(complexXmlList),
            DSIList list                          => EncodeDsiList(list),
            _                                     => throw new NotSupportedException($"Unsupported D-SI quantity type '{quantity.GetType().Name}'.")
        };

        private static IDSIQuantity DecodeDsiQuantity(CBORValue value, String fieldName)
        {
            if (value.HasTag(CBORTag.MetrologicalValue))
            {
                if (!MetrologicalValue.TryParse(value, out var mv, out var err))
                    throw new FormatException($"Invalid CBOR Tag 44252 MetrologicalValue at '{fieldName}': {err}");

                return DSIReal.FromMetrologicalValue(mv);
            }

            var map     = IndexMap(value, fieldName);
            var dsiKind = RequireText(map, "dsi", fieldName);
            return dsiKind switch
            {
                "real"                => DecodeDsiRealMap(map, fieldName),
                "realInterval"        => DecodeDsiRealInterval(map, fieldName),
                "constant"            => DecodeDsiConstant(map, fieldName),
                "complex"             => DecodeDsiComplex(map, fieldName),
                "hybrid"              => DecodeDsiHybrid(map, fieldName),
                "realList"            => DecodeDsiRealList(map, fieldName),
                "realListXMLList"     => DecodeDsiRealListXmlList(map, fieldName),
                "realIntervalXMLList" => DecodeDsiRealIntervalXmlList(map, fieldName),
                "complexList"         => DecodeDsiComplexList(map, fieldName),
                "complexListXMLList"  => DecodeDsiComplexListXmlList(map, fieldName),
                "list"                => DecodeDsiList(map, fieldName),
                _                     => throw new FormatException($"Unsupported D-SI discriminator '{dsiKind}' at '{fieldName}'.")
            };
        }

        /// <summary>Encode one mCBOR-DCC reading as Tag 44252 or a lossless DsiRealMap.</summary>
        public static Byte[] EncodeReading(DSIReal real)
        {
            var bytes = EncodeDsiReal(real).ToByteArray(CBORWriterOptions.Canonical);
            DCCResourceLimits.Default.CheckCbor(bytes);
            return bytes;
        }

        /// <summary>Read a single deterministic mCBOR-DCC reading, including signed zero.</summary>
        public static DSIReal DecodeReading(ReadOnlySpan<Byte> bytes, DCCResourceLimits? limits = null)
        {
            var value = (limits ?? DCCResourceLimits.Default).ParseCbor(bytes);
            var real  = DecodeDsiRealOrTag44252(value, "reading");
            if (!bytes.SequenceEqual(EncodeReading(real)))
                throw new FormatException("Noncanonical mCBOR-DCC reading.");

            return real;
        }

        internal static CBORValue EncodeDsiReal(DSIReal real)
        {
            // MCBOR-DCC.md §3.5.1 Direct CBOR Tag 44252 Bijectivity Check
            if (real.UniqueId is null &&
                real.Label is null &&
                real.UnitPid is null &&
                real.SignificantDigit is null &&
                real.DateTime is null &&
                real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: false))
            {
                var tagged = mv.ToCBOR();
                if (MetrologicalValue.TryParse(tagged, out var parsedMv, out _))
                {
                    var rt = DSIReal.FromMetrologicalValue(parsedMv);
                    if (String.Equals(
                            rt.ToXml().ToString(SaveOptions.DisableFormatting),
                            real.ToXml().ToString(SaveOptions.DisableFormatting),
                            StringComparison.Ordinal))
                    {
                        return tagged;
                    }
                }
            }

            // Extended DsiRealMap fallback (§3.5.2)
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("dsi"),   CBORValue.FromText("real")),
                new(CBORValue.FromText("value"), EncodeDsiDecimal(real.Value)),
                new(CBORValue.FromText("unit"),  CBORValue.FromText(real.Unit.Text))
            };

            if (!String.IsNullOrWhiteSpace(real.UniqueId))
                AddText(entries, "uniqueId", real.UniqueId);
            if (!String.IsNullOrWhiteSpace(real.Label))
                AddText(entries, "label", real.Label);
            if (real.QuantityKind.HasValue)
                entries.Add(new(CBORValue.FromText("quantityKind"), EncodeDsiQuantityKindPid(real.QuantityKind.Value)));
            if (real.UnitPid.HasValue)
                entries.Add(new(CBORValue.FromText("unitPid"), EncodeDsiUnitPid(real.UnitPid.Value)));
            if (real.SignificantDigit.HasValue)
                entries.Add(new(CBORValue.FromText("significantDigit"), CBORValue.FromInt64(real.SignificantDigit.Value)));
            if (real.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(real.DateTime.Value));
            if (real.Uncertainty is not null)
                entries.Add(new(CBORValue.FromText(real.LegacyRowWrapper ? "measurementUncertaintyUnivaraite" : "uncertainty"), EncodeDsiUnivariateUncertainty(real.Uncertainty)));

            return CBORValue.FromMap(entries);
        }

        private static DSIReal DecodeDsiRealOrTag44252(CBORValue val, String fieldName)
        {
            if (val.HasTag(CBORTag.MetrologicalValue))
            {
                if (!MetrologicalValue.TryParse(val, out var mv, out var err))
                    throw new FormatException($"Invalid CBOR Tag 44252 reading at '{fieldName}': {err}");

                return DSIReal.FromMetrologicalValue(mv);
            }

            var map = IndexMap(val, fieldName);
            var dsi = RequireText(map, "dsi", fieldName);
            if (dsi != "real")
                throw new FormatException($"Expected 'dsi: real' at '{fieldName}', found '{dsi}'.");

            return DecodeDsiRealMap(map, fieldName);
        }

        private static String Spelling(Dictionary<String, CBORValue> map, String current, String historic)
        {
            if (map.ContainsKey(current) && map.ContainsKey(historic))
                throw new FormatException($"Conflicting D-SI spellings for '{current}'.");

            return map.ContainsKey(historic) ? historic : current;
        }

        private static DSIReal DecodeDsiRealMap(Dictionary<String, CBORValue> map, String fieldName)
        {
            var val      = DecodeDsiDecimal(RequireField(map, "value", fieldName), $"{fieldName}.value");
            var unit     = new DSIUnit(RequireText(map, "unit", fieldName));
            var uniqueId = OptionalText(map, "uniqueId");
            var label    = OptionalText(map, "label");
            var qk       = map.TryGetValue("quantityKind", out var qkVal) ? DecodeDsiQuantityKindPid(qkVal, $"{fieldName}.quantityKind") : (DSIQuantityKindPid?) null;
            var upid     = map.TryGetValue("unitPid",      out var upVal) ? DecodeDsiUnitPid(upVal, $"{fieldName}.unitPid")              : (DSIUnitPid?) null;
            var sigDig   = OptionalInt32(map, "significantDigit", fieldName);
            var dt       = OptionalDateTimeOffset(map, "dateTime", fieldName);
            var unc      = map.TryGetValue(Spelling(map, "uncertainty", "measurementUncertaintyUnivaraite"), out var uVal)  ? DecodeDsiUnivariateUncertainty(uVal, $"{fieldName}.uncertainty") : null;

            return new DSIReal(val, unit, uniqueId, label, qk, upid, sigDig, dt, unc)
            {
                LegacyRowWrapper = map.ContainsKey("measurementUncertaintyUnivaraite")
            };
        }

        private static CBORValue EncodeDsiRealInterval(DSIRealInterval interval)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("dsi"),            CBORValue.FromText("realInterval")),
                new(CBORValue.FromText("lower"),          EncodeDsiDecimal(interval.LowerBound)),
                new(CBORValue.FromText("lowerInclusive"), CBORValue.FromBoolean(interval.LowerBoundInclusive)),
                new(CBORValue.FromText("upper"),          EncodeDsiDecimal(interval.UpperBound)),
                new(CBORValue.FromText("upperInclusive"), CBORValue.FromBoolean(interval.UpperBoundInclusive)),
                new(CBORValue.FromText("unit"),           CBORValue.FromText(interval.Unit.Text))
            };

            if (!String.IsNullOrWhiteSpace(interval.Label))
                AddText(entries, "label", interval.Label);
            if (interval.QuantityKind.HasValue)
                entries.Add(new(CBORValue.FromText("quantityKind"), EncodeDsiQuantityKindPid(interval.QuantityKind.Value)));
            if (interval.UnitPid.HasValue)
                entries.Add(new(CBORValue.FromText("unitPid"), EncodeDsiUnitPid(interval.UnitPid.Value)));
            if (interval.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(interval.DateTime.Value));

            return CBORValue.FromMap(entries);
        }

        private static DSIRealInterval DecodeDsiRealInterval(Dictionary<String, CBORValue> map, String fieldName)
            => new(
                LowerBound:          DecodeDsiDecimal(RequireField(map, "lower", fieldName), $"{fieldName}.lower"),
                UpperBound:          DecodeDsiDecimal(RequireField(map, "upper", fieldName), $"{fieldName}.upper"),
                Unit:                new DSIUnit(RequireText(map, "unit", fieldName)),
                LowerBoundInclusive: RequireBool(map, "lowerInclusive", fieldName),
                UpperBoundInclusive: RequireBool(map, "upperInclusive", fieldName),
                Label:               OptionalText(map, "label"),
                UnitPid:             map.TryGetValue("unitPid",      out var upVal) ? DecodeDsiUnitPid(upVal, $"{fieldName}.unitPid")              : null,
                QuantityKind:        map.TryGetValue("quantityKind", out var qkVal) ? DecodeDsiQuantityKindPid(qkVal, $"{fieldName}.quantityKind") : null,
                DateTime:            OptionalDateTimeOffset(map, "dateTime", fieldName));

        private static CBORValue EncodeDsiConstant(DSIConstant constant)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(15)
            {
                new(CBORValue.FromText("dsi"),   CBORValue.FromText("constant")),
                new(CBORValue.FromText("value"), EncodeDsiDecimal(constant.Value)),
                new(CBORValue.FromText("unit"),  CBORValue.FromText(constant.Unit.Text))
            };

            if (!String.IsNullOrWhiteSpace(constant.UniqueId))
                AddText(entries, "uniqueId", constant.UniqueId);
            if (!String.IsNullOrWhiteSpace(constant.Label))
                AddText(entries, "label", constant.Label);
            if (constant.QuantityKind.HasValue)
                entries.Add(new(CBORValue.FromText("quantityKind"), EncodeDsiQuantityKindPid(constant.QuantityKind.Value)));
            if (constant.UnitPid.HasValue)
                entries.Add(new(CBORValue.FromText("unitPid"), EncodeDsiUnitPid(constant.UnitPid.Value)));
            if (constant.SignificantDigit.HasValue)
                entries.Add(new(CBORValue.FromText("significantDigit"), CBORValue.FromInt64(constant.SignificantDigit.Value)));
            if (constant.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(constant.DateTime.Value));
            if (constant.LegacyUncertainty.HasValue)
                entries.Add(new(CBORValue.FromText("uncertainty"), EncodeDsiDecimal(constant.LegacyUncertainty.Value)));
            if (constant.ValueStandardMU.HasValue)
                entries.Add(new(CBORValue.FromText("valueStandardMU"), EncodeDsiDecimal(constant.ValueStandardMU.Value)));
            if (!String.IsNullOrWhiteSpace(constant.Distribution))
                AddText(entries, "distribution", constant.Distribution);
            if (constant.DistributionParameter1.HasValue)
                entries.Add(new(CBORValue.FromText("distributionParameter1"), EncodeDsiDecimal(constant.DistributionParameter1.Value)));
            if (constant.DistributionParameter2.HasValue)
                entries.Add(new(CBORValue.FromText("distributionParameter2"), EncodeDsiDecimal(constant.DistributionParameter2.Value)));
            if (constant.DegreesOfFreedom.HasValue)
                entries.Add(new(CBORValue.FromText("degreesOfFreedom"), EncodeDsiDouble(constant.DegreesOfFreedom.Value)));
            if (constant.Correlations is not null)
                entries.Add(new(CBORValue.FromText("correlations"), EncodeDsiCorrelations(constant.Correlations)));

            return CBORValue.FromMap(entries);
        }

        private static DSIConstant DecodeDsiConstant(Dictionary<String, CBORValue> map, String fieldName)
            => new(
                Value:                  DecodeDsiDecimal(RequireField(map, "value", fieldName), $"{fieldName}.value"),
                Unit:                   new DSIUnit(RequireText(map, "unit", fieldName)),
                UniqueId:               OptionalText(map, "uniqueId"),
                Label:                  OptionalText(map, "label"),
                QuantityKind:           map.TryGetValue("quantityKind", out var qkVal) ? DecodeDsiQuantityKindPid(qkVal, $"{fieldName}.quantityKind") : null,
                UnitPid:                map.TryGetValue("unitPid",      out var upVal) ? DecodeDsiUnitPid(upVal, $"{fieldName}.unitPid")              : null,
                SignificantDigit:       OptionalInt32(map, "significantDigit", fieldName),
                DateTime:               OptionalDateTimeOffset(map, "dateTime", fieldName),
                ValueStandardMU:        map.TryGetValue("valueStandardMU",        out var uVal)  ? DecodeDsiDecimal(uVal,  $"{fieldName}.valueStandardMU")        : null,
                Distribution:           OptionalText(map, "distribution"),
                DistributionParameter1: map.TryGetValue("distributionParameter1", out var p1Val) ? DecodeDsiDecimal(p1Val, $"{fieldName}.distributionParameter1") : null,
                DistributionParameter2: map.TryGetValue("distributionParameter2", out var p2Val) ? DecodeDsiDecimal(p2Val, $"{fieldName}.distributionParameter2") : null,
                DegreesOfFreedom:       map.TryGetValue("degreesOfFreedom",       out var dVal)  ? DecodeDsiDouble(dVal,   $"{fieldName}.degreesOfFreedom")       : null,
                Correlations:           map.TryGetValue("correlations",           out var cVal)  ? DecodeDsiCorrelations(cVal, $"{fieldName}.correlations")       : null)
            {
                LegacyUncertainty = map.TryGetValue("uncertainty", out var legacy) ? DecodeDsiDecimal(legacy, $"{fieldName}.uncertainty") : null
            };

        private static CBORValue EncodeDsiComplex(DSIComplex complex)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(13)
            {
                new(CBORValue.FromText("dsi"),    CBORValue.FromText("complex")),
                new(CBORValue.FromText("form"),   CBORValue.FromText(complex.Form == DSIComplexForm.Cartesian ? "cartesian" : "polar")),
                new(CBORValue.FromText("first"),  EncodeDsiDecimal(complex.FirstComponent)),
                new(CBORValue.FromText("second"), EncodeDsiDecimal(complex.SecondComponent)),
                new(CBORValue.FromText("unit"),   CBORValue.FromText(complex.Unit.Text))
            };

            if (complex.Form == DSIComplexForm.Polar && complex.UnitPhase is not null)
                AddText(entries, "unitPhase", complex.UnitPhase.Text);

            if (complex.ComponentUniqueIds is { } cIds)
                entries.Add(new(CBORValue.FromText("componentUniqueIds"), CBORValue.FromArray(CBORValue.FromText(cIds.FirstId), CBORValue.FromText(cIds.SecondId))));

            if (!String.IsNullOrWhiteSpace(complex.Label))
                AddText(entries, "label", complex.Label);
            if (complex.QuantityKind.HasValue)
                entries.Add(new(CBORValue.FromText("quantityKind"), EncodeDsiQuantityKindPid(complex.QuantityKind.Value)));
            if (complex.UnitPid.HasValue)
                entries.Add(new(CBORValue.FromText("unitPid"), EncodeDsiUnitPid(complex.UnitPid.Value)));
            if (complex.UnitPhasePid.HasValue)
                entries.Add(new(CBORValue.FromText("unitPhasePid"), EncodeDsiUnitPid(complex.UnitPhasePid.Value)));
            if (complex.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(complex.DateTime.Value));

            if (complex.BivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("bivariateUncertainty"), EncodeDsiRegionMU(complex.BivariateUncertainty)));
            else if (complex.BivariateDependencies is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("bivariateUncertainty"), EncodeDsiMultiDependenciesMU(complex.BivariateDependencies)));

            return CBORValue.FromMap(entries);
        }

        private static DSIComplex DecodeDsiComplex(Dictionary<String, CBORValue> map, String fieldName)
        {
            var form   = RequireText(map, "form", fieldName);
            var first  = DecodeDsiDecimal(RequireField(map, "first", fieldName),  $"{fieldName}.first");
            var second = DecodeDsiDecimal(RequireField(map, "second", fieldName), $"{fieldName}.second");
            var unit   = new DSIUnit(RequireText(map, "unit", fieldName));
            var label  = OptionalText(map, "label");
            var qk     = map.TryGetValue("quantityKind", out var qkVal) ? DecodeDsiQuantityKindPid(qkVal, $"{fieldName}.quantityKind") : (DSIQuantityKindPid?) null;
            var upid   = map.TryGetValue("unitPid",      out var upVal) ? DecodeDsiUnitPid(upVal, $"{fieldName}.unitPid")              : (DSIUnitPid?) null;
            var dt     = OptionalDateTimeOffset(map, "dateTime", fieldName);

            (String, String)? compIds = null;
            if (map.TryGetValue("componentUniqueIds", out var cIdsVal))
            {
                if (cIdsVal.Kind != CBORValueKind.Array || cIdsVal.Count != 2)
                    throw new FormatException($"Expected 2-element array at '{fieldName}.componentUniqueIds'.");
                compIds = (cIdsVal.ItemAt(0).AsText(), cIdsVal.ItemAt(1).AsText());
            }

            DSIRegionMU?                      bivReg  = null;
            IReadOnlyList<DSIDependenciesMU>? bivDeps = null;
            if (map.TryGetValue("bivariateUncertainty", out var bivVal))
                (bivReg, bivDeps) = DecodeDsiMultiUnc(bivVal, $"{fieldName}.bivariateUncertainty");

            if (form == "cartesian")
                return DSIComplex.FromCartesian(first, second, unit, label, compIds, qk, upid, dt, bivReg) with { BivariateDependencies = bivDeps };

            if (form == "polar")
            {
                var unitPhase = new DSIUnit(RequireText(map, "unitPhase", fieldName));
                var uphPid    = map.TryGetValue("unitPhasePid", out var uphVal) ? DecodeDsiUnitPid(uphVal, $"{fieldName}.unitPhasePid") : (DSIUnitPid?) null;
                return DSIComplex.FromPolar(first, second, unit, unitPhase, label, compIds, qk, upid, uphPid, dt, bivReg) with { BivariateDependencies = bivDeps };
            }

            throw new FormatException($"Invalid DSIComplex form '{form}' at '{fieldName}'.");
        }

        private static CBORValue EncodeDsiHybrid(DSIHybrid hybrid)
            => CBORValue.FromMap(
            [
                new(CBORValue.FromText("dsi"),             CBORValue.FromText("hybrid")),
                new(CBORValue.FromText("representations"), CBORValue.FromArray(hybrid.Representations.Select(EncodeDsiQuantity)))
            ]);

        private static DSIHybrid DecodeDsiHybrid(Dictionary<String, CBORValue> map, String fieldName)
        {
            var repsVal = RequireField(map, "representations", fieldName);
            if (repsVal.Kind != CBORValueKind.Array || repsVal.Count == 0)
                throw new FormatException($"Expected non-empty representations array at '{fieldName}'.");

            var arr  = repsVal.AsArray();
            var list = new IDSIQuantity[arr.Count];
            for (var i = 0; i < arr.Count; i++)
                list[i] = DecodeDsiQuantity(arr[i], $"{fieldName}.representations[{i}]");

            return new DSIHybrid(list);
        }

        private static CBORValue EncodeDsiRealList(DSIRealList list)
        {
            var encodedItems = new CBORValue[list.Items.Count];
            for (var i = 0; i < list.Items.Count; i++)
            {
                var item = list.Items[i];
                var stripped = item with
                {
                    QuantityKind     = list.ListQuantityKind.HasValue          && item.QuantityKind     == list.ListQuantityKind     ? null : item.QuantityKind,
                    UnitPid          = list.ListUnitPid.HasValue               && item.UnitPid          == list.ListUnitPid          ? null : item.UnitPid,
                    SignificantDigit = list.ListSignificantDigit.HasValue      && item.SignificantDigit == list.ListSignificantDigit ? null : item.SignificantDigit,
                    Uncertainty      = list.ListUnivariateUncertainty is not null && Equals(item.Uncertainty, list.ListUnivariateUncertainty) ? null : item.Uncertainty
                };
                encodedItems[i] = EncodeDsiReal(stripped);
            }

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("dsi"),   CBORValue.FromText("realList")),
                new(CBORValue.FromText("items"), CBORValue.FromArray(encodedItems))
            };

            if (!String.IsNullOrWhiteSpace(list.Label))
                AddText(entries, "label", list.Label);
            if (list.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(list.DateTime.Value));
            if (list.ListQuantityKind.HasValue)
                entries.Add(new(CBORValue.FromText("listQuantityKind"), EncodeDsiQuantityKindPid(list.ListQuantityKind.Value)));
            if (list.ListUnit is not null)
                AddText(entries, "listUnit", list.ListUnit.Text);
            if (list.ListUnitPid.HasValue)
                entries.Add(new(CBORValue.FromText("listUnitPid"), EncodeDsiUnitPid(list.ListUnitPid.Value)));
            if (list.ListSignificantDigit.HasValue)
                entries.Add(new(CBORValue.FromText(list.LegacyDigit ? "listsignificantDigit" : "listSignificantDigit"), CBORValue.FromInt64(list.ListSignificantDigit.Value)));
            if (list.ListUnivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText(list.LegacyListUncertainty ? "listUnivariateUnc" : "listUnivariateUncertainty"), EncodeDsiUnivariateUncertainty(list.ListUnivariateUncertainty)));
            if (list.MultivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("multivariateUncertainty"), EncodeDsiRegionMU(list.MultivariateUncertainty)));

            return CBORValue.FromMap(entries);
        }

        private static DSIRealList DecodeDsiRealList(Dictionary<String, CBORValue> map, String fieldName)
        {
            var label    = OptionalText(map, "label");
            var dt       = OptionalDateTimeOffset(map, "dateTime", fieldName);
            var listQk   = map.TryGetValue("listQuantityKind", out var qkVal) ? DecodeDsiQuantityKindPid(qkVal, $"{fieldName}.listQuantityKind") : (DSIQuantityKindPid?) null;
            var listUnit = OptionalText(map, "listUnit") is { } uText ? new DSIUnit(uText) : null;
            var listUpid = map.TryGetValue("listUnitPid", out var upVal) ? DecodeDsiUnitPid(upVal, $"{fieldName}.listUnitPid") : (DSIUnitPid?) null;
            var listSig  = OptionalInt32(map, Spelling(map, "listSignificantDigit", "listsignificantDigit"), fieldName);
            var listUnc  = map.TryGetValue(Spelling(map, "listUnivariateUncertainty", "listUnivariateUnc"), out var luVal) ? DecodeDsiUnivariateUncertainty(luVal, $"{fieldName}.listUnivariateUncertainty") : null;

            DSIRegionMU? multiUnc = null;
            if (map.TryGetValue("multivariateUncertainty", out var muVal))
            {
                var (reg, _) = DecodeDsiMultiUnc(muVal, $"{fieldName}.multivariateUncertainty");
                multiUnc = reg ?? throw new FormatException($"Expected regionMU at '{fieldName}.multivariateUncertainty'.");
            }

            var itemsVal = RequireField(map, "items", fieldName);
            if (itemsVal.Kind != CBORValueKind.Array || itemsVal.Count == 0)
                throw new FormatException($"Expected non-empty items array at '{fieldName}'.");

            var arr   = itemsVal.AsArray();
            var items = new DSIReal[arr.Count];
            for (var i = 0; i < arr.Count; i++)
            {
                var rawItem = DecodeDsiRealOrTag44252(arr[i], $"{fieldName}.items[{i}]");
                items[i] = rawItem with
                {
                    QuantityKind     = rawItem.QuantityKind     ?? listQk,
                    UnitPid          = rawItem.UnitPid          ?? listUpid,
                    SignificantDigit = rawItem.SignificantDigit ?? listSig,
                    Uncertainty      = rawItem.Uncertainty      ?? listUnc
                };
            }

            return new DSIRealList(items, label, dt, listQk, listUnit, listUpid, listSig, listUnc, multiUnc)
            {
                LegacyDigit           = map.ContainsKey("listsignificantDigit"),
                LegacyListUncertainty = map.ContainsKey("listUnivariateUnc")
            };
        }

        private static CBORValue EncodeDsiRealListXmlList(DSIRealListXmlList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(11)
            {
                new(CBORValue.FromText("dsi"),    CBORValue.FromText("realListXMLList")),
                new(CBORValue.FromText("values"), CBORValue.FromArray(list.Values.Select(EncodeDsiDecimal))),
                new(CBORValue.FromText("units"),  CBORValue.FromArray(list.Units.Select(u => CBORValue.FromText(u.Text))))
            };

            if (list.UniqueIds is { Count: > 0 })
                AddTextArray(entries, "uniqueIds", list.UniqueIds);
            if (list.Labels is { Count: > 0 })
                AddTextArray(entries, "labels", list.Labels);
            if (list.QuantityKinds is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("quantityKinds"), CBORValue.FromArray(list.QuantityKinds.Select(EncodeDsiQuantityKindPid))));
            if (list.UnitPids is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("unitPids"), CBORValue.FromArray(list.UnitPids.Select(EncodeDsiUnitPid))));
            if (list.SignificantDigits is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("significantDigits"), CBORValue.FromArray(list.SignificantDigits.Select(d => CBORValue.FromInt64(d)))));
            if (list.DateTimes is { Count: > 0 })
                AddTextArray(entries, "dateTimes", list.DateTimes.Select(DSIXmlFormatting.FormatDateTime));
            if (list.UnivariateUncertainties is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("univariateUncertainties"), CBORValue.FromArray(list.UnivariateUncertainties.Select(EncodeDsiUnivariateUncertainty))));

            if (list.MultivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("multivariateUncertainty"), EncodeDsiRegionMU(list.MultivariateUncertainty)));
            else if (list.MultivariateDependencies is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("multivariateUncertainty"), EncodeDsiMultiDependenciesMU(list.MultivariateDependencies)));

            return CBORValue.FromMap(entries);
        }

        private static DSIRealListXmlList DecodeDsiRealListXmlList(Dictionary<String, CBORValue> map, String fieldName)
        {
            var values    = DecodeDecimalArray(RequireField(map, "values", fieldName), $"{fieldName}.values");
            var units     = RequireTextArray(map, "units", fieldName).Select(u => new DSIUnit(u)).ToArray();
            var uniqueIds = OptionalTextArray(map, "uniqueIds");
            var labels    = OptionalTextArray(map, "labels");
            var qks       = map.TryGetValue("quantityKinds", out var qkVal) ? DecodeArray(qkVal, $"{fieldName}.quantityKinds", (v, p) => DecodeDsiQuantityKindPid(v, p)) : null;
            var upids     = map.TryGetValue("unitPids",      out var upVal) ? DecodeArray(upVal, $"{fieldName}.unitPids",      (v, p) => DecodeDsiUnitPid(v, p))         : null;
            var sigDigits = map.TryGetValue("significantDigits", out var sdVal) ? DecodeArray(sdVal, $"{fieldName}.significantDigits", (v, _) => checked((Int32) v.AsInt64())) : null;
            var dateTimes = OptionalDateTimeArray(map, "dateTimes", fieldName);
            var univUncs  = map.TryGetValue("univariateUncertainties", out var uuVal)
                                ? DecodeArray(uuVal, $"{fieldName}.univariateUncertainties", DecodeDsiUnivariateUncertainty)
                                : null;

            DSIRegionMU?                      multiReg  = null;
            IReadOnlyList<DSIDependenciesMU>? multiDeps = null;
            if (map.TryGetValue("multivariateUncertainty", out var muVal))
                (multiReg, multiDeps) = DecodeDsiMultiUnc(muVal, $"{fieldName}.multivariateUncertainty");

            return new DSIRealListXmlList(values, units, uniqueIds, labels, qks, upids, sigDigits, dateTimes, univUncs, multiReg)
                   { MultivariateDependencies = multiDeps };
        }

        private static CBORValue EncodeDsiRealIntervalXmlList(DSIRealIntervalXmlList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("dsi"),                  CBORValue.FromText("realIntervalXMLList")),
                new(CBORValue.FromText("lowerBounds"),          CBORValue.FromArray(list.LowerBounds.Select(EncodeDsiDecimal))),
                new(CBORValue.FromText("upperBounds"),          CBORValue.FromArray(list.UpperBounds.Select(EncodeDsiDecimal))),
                new(CBORValue.FromText("lowerBoundsInclusive"), CBORValue.FromBoolean(list.LowerBoundsInclusive)),
                new(CBORValue.FromText("upperBoundsInclusive"), CBORValue.FromBoolean(list.UpperBoundsInclusive)),
                new(CBORValue.FromText("units"),                CBORValue.FromArray(list.Units.Select(u => CBORValue.FromText(u.Text))))
            };

            if (list.Labels is { Count: > 0 })
                AddTextArray(entries, "labels", list.Labels);
            if (list.UnitPids is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("unitPids"), CBORValue.FromArray(list.UnitPids.Select(EncodeDsiUnitPid))));
            if (list.QuantityKinds is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("quantityKinds"), CBORValue.FromArray(list.QuantityKinds.Select(EncodeDsiQuantityKindPid))));
            if (list.DateTimes is { Count: > 0 })
                AddTextArray(entries, "dateTimes", list.DateTimes.Select(DSIXmlFormatting.FormatDateTime));

            return CBORValue.FromMap(entries);
        }

        private static DSIRealIntervalXmlList DecodeDsiRealIntervalXmlList(Dictionary<String, CBORValue> map, String fieldName)
            => new(
                lowerBounds:          DecodeDecimalArray(RequireField(map, "lowerBounds", fieldName), $"{fieldName}.lowerBounds"),
                upperBounds:          DecodeDecimalArray(RequireField(map, "upperBounds", fieldName), $"{fieldName}.upperBounds"),
                units:                RequireTextArray(map, "units", fieldName).Select(u => new DSIUnit(u)),
                lowerBoundsInclusive: RequireBool(map, "lowerBoundsInclusive", fieldName),
                upperBoundsInclusive: RequireBool(map, "upperBoundsInclusive", fieldName),
                labels:               OptionalTextArray(map, "labels"),
                unitPids:             map.TryGetValue("unitPids",      out var upVal) ? DecodeArray(upVal, $"{fieldName}.unitPids",      (v, p) => DecodeDsiUnitPid(v, p))         : null,
                quantityKinds:        map.TryGetValue("quantityKinds", out var qkVal) ? DecodeArray(qkVal, $"{fieldName}.quantityKinds", (v, p) => DecodeDsiQuantityKindPid(v, p)) : null,
                dateTimes:            OptionalDateTimeArray(map, "dateTimes", fieldName));

        private static CBORValue EncodeDsiComplexList(DSIComplexList list)
        {
            var encodedItems = new CBORValue[list.Items.Count];
            for (var i = 0; i < list.Items.Count; i++)
            {
                var item = list.Items[i];
                var sameBiv = (list.ListBivariateUncertainty is not null && Equals(item.BivariateUncertainty, list.ListBivariateUncertainty)) ||
                              (list.ListBivariateDependencies is not null && item.BivariateDependencies is not null && item.BivariateDependencies.SequenceEqual(list.ListBivariateDependencies));
                encodedItems[i] = EncodeDsiComplex(sameBiv ? item.WithoutBivariateUncertainty() : item);
            }

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(11)
            {
                new(CBORValue.FromText("dsi"),   CBORValue.FromText("complexList")),
                new(CBORValue.FromText("items"), CBORValue.FromArray(encodedItems))
            };

            if (!String.IsNullOrWhiteSpace(list.Label))
                AddText(entries, "label", list.Label);
            if (list.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(list.DateTime.Value));
            if (list.ListQuantityKind.HasValue)
                entries.Add(new(CBORValue.FromText("listQuantityKind"), EncodeDsiQuantityKindPid(list.ListQuantityKind.Value)));
            if (list.ListUnit is not null)
                AddText(entries, "listUnit", list.ListUnit.Text);
            if (list.ListUnitPhase is not null)
                AddText(entries, "listUnitPhase", list.ListUnitPhase.Text);
            if (list.ListUnitPid.HasValue)
                entries.Add(new(CBORValue.FromText("listUnitPid"), EncodeDsiUnitPid(list.ListUnitPid.Value)));
            if (list.ListUnitPhasePid.HasValue)
                entries.Add(new(CBORValue.FromText("listUnitPhasePid"), EncodeDsiUnitPid(list.ListUnitPhasePid.Value)));

            if (list.EmptyListBivariateUnc)
                entries.Add(new(CBORValue.FromText("emptyListBivariateUnc"), CBORValue.FromBoolean(true)));
            else if (list.ListBivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("listBivariateUncertainty"), EncodeDsiRegionMU(list.ListBivariateUncertainty)));
            else if (list.ListBivariateDependencies is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("listBivariateUncertainty"), EncodeDsiMultiDependenciesMU(list.ListBivariateDependencies)));

            if (list.MultivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("multivariateUncertainty"), EncodeDsiRegionMU(list.MultivariateUncertainty)));

            return CBORValue.FromMap(entries);
        }

        private static DSIComplexList DecodeDsiComplexList(Dictionary<String, CBORValue> map, String fieldName)
        {
            var label      = OptionalText(map, "label");
            var dt         = OptionalDateTimeOffset(map, "dateTime", fieldName);
            var listQk     = map.TryGetValue("listQuantityKind", out var qkVal)  ? DecodeDsiQuantityKindPid(qkVal, $"{fieldName}.listQuantityKind") : (DSIQuantityKindPid?) null;
            var listUnit   = OptionalText(map, "listUnit")      is { } uText     ? new DSIUnit(uText)  : null;
            var listUPhase = OptionalText(map, "listUnitPhase") is { } uphText   ? new DSIUnit(uphText): null;
            var listUpid   = map.TryGetValue("listUnitPid",      out var upVal)  ? DecodeDsiUnitPid(upVal,  $"{fieldName}.listUnitPid")      : (DSIUnitPid?) null;
            var listUphPid = map.TryGetValue("listUnitPhasePid", out var uphVal) ? DecodeDsiUnitPid(uphVal, $"{fieldName}.listUnitPhasePid") : (DSIUnitPid?) null;

            DSIRegionMU?                      listBiv     = null;
            IReadOnlyList<DSIDependenciesMU>? listBivDeps = null;
            var empty = map.ContainsKey("emptyListBivariateUnc");
            if (empty && (map.ContainsKey("listBivariateUncertainty") || !RequireBool(map, "emptyListBivariateUnc", fieldName)))
                throw new FormatException("Invalid empty listBivariateUnc marker.");

            if (map.TryGetValue("listBivariateUncertainty", out var lbVal))
                (listBiv, listBivDeps) = DecodeDsiMultiUnc(lbVal, $"{fieldName}.listBivariateUncertainty");

            DSIRegionMU? multiUnc = null;
            if (map.TryGetValue("multivariateUncertainty", out var muVal))
            {
                var (reg, _) = DecodeDsiMultiUnc(muVal, $"{fieldName}.multivariateUncertainty");
                multiUnc = reg ?? throw new FormatException($"Expected regionMU at '{fieldName}.multivariateUncertainty'.");
            }

            var itemsVal = RequireField(map, "items", fieldName);
            var items    = DecodeArray(itemsVal, $"{fieldName}.items", (v, p) =>
            {
                var m = IndexMap(v, p);
                var c = DecodeDsiComplex(m, p);
                if (c.BivariateUncertainty is null && c.BivariateDependencies is null && (listBiv is not null || listBivDeps is not null))
                {
                    c = c.Form == DSIComplexForm.Cartesian
                            ? DSIComplex.FromCartesian(c.FirstComponent, c.SecondComponent, c.Unit, c.Label, c.ComponentUniqueIds, c.QuantityKind, c.UnitPid, c.DateTime, listBiv) with { BivariateDependencies = listBivDeps }
                            : DSIComplex.FromPolar(c.FirstComponent, c.SecondComponent, c.Unit, c.UnitPhase!, c.Label, c.ComponentUniqueIds, c.QuantityKind, c.UnitPid, c.UnitPhasePid, c.DateTime, listBiv) with { BivariateDependencies = listBivDeps };
                }
                return c;
            });

            return new DSIComplexList(items, label, dt, listQk, listUnit, listUPhase, listUpid, listUphPid, listBiv, multiUnc)
                   { ListBivariateDependencies = listBivDeps, EmptyListBivariateUnc = empty };
        }

        private static CBORValue EncodeDsiComplexListXmlList(DSIComplexListXmlList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(13)
            {
                new(CBORValue.FromText("dsi"),              CBORValue.FromText("complexListXMLList")),
                new(CBORValue.FromText("form"),             CBORValue.FromText(list.Form == DSIComplexForm.Cartesian ? "cartesian" : "polar")),
                new(CBORValue.FromText("firstComponents"),  CBORValue.FromArray(list.FirstComponents.Select(EncodeDsiDecimal))),
                new(CBORValue.FromText("secondComponents"), CBORValue.FromArray(list.SecondComponents.Select(EncodeDsiDecimal))),
                new(CBORValue.FromText("units"),            CBORValue.FromArray(list.Units.Select(u => CBORValue.FromText(u.Text))))
            };

            if (list.Form == DSIComplexForm.Polar && list.PhaseUnits is { Count: > 0 })
                AddTextArray(entries, "phaseUnits", list.PhaseUnits.Select(u => u.Text));
            if (list.Labels is { Count: > 0 })
                AddTextArray(entries, "labels", list.Labels);
            if (list.QuantityKinds is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("quantityKinds"), CBORValue.FromArray(list.QuantityKinds.Select(EncodeDsiQuantityKindPid))));
            if (list.UnitPids is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("unitPids"), CBORValue.FromArray(list.UnitPids.Select(EncodeDsiUnitPid))));
            if (list.PhaseUnitPids is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("phaseUnitPids"), CBORValue.FromArray(list.PhaseUnitPids.Select(EncodeDsiUnitPid))));
            if (list.DateTimes is { Count: > 0 })
                AddTextArray(entries, "dateTimes", list.DateTimes.Select(DSIXmlFormatting.FormatDateTime));

            if (list.BivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("bivariateUncertainty"), EncodeDsiRegionMU(list.BivariateUncertainty)));
            else if (list.BivariateDependencies is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("bivariateUncertainty"), EncodeDsiMultiDependenciesMU(list.BivariateDependencies)));

            if (list.MultivariateUncertainty is not null)
                entries.Add(new(CBORValue.FromText("multivariateUncertainty"), EncodeDsiRegionMU(list.MultivariateUncertainty)));
            else if (list.MultivariateDependencies is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("multivariateUncertainty"), EncodeDsiMultiDependenciesMU(list.MultivariateDependencies)));

            return CBORValue.FromMap(entries);
        }

        private static DSIComplexListXmlList DecodeDsiComplexListXmlList(Dictionary<String, CBORValue> map, String fieldName)
        {
            var form   = RequireText(map, "form", fieldName);
            var first  = DecodeDecimalArray(RequireField(map, "firstComponents",  fieldName), $"{fieldName}.firstComponents");
            var second = DecodeDecimalArray(RequireField(map, "secondComponents", fieldName), $"{fieldName}.secondComponents");
            var units  = RequireTextArray(map, "units", fieldName).Select(u => new DSIUnit(u)).ToArray();
            var labels = OptionalTextArray(map, "labels");
            var qks    = map.TryGetValue("quantityKinds", out var qkVal) ? DecodeArray(qkVal, $"{fieldName}.quantityKinds", (v, p) => DecodeDsiQuantityKindPid(v, p)) : null;
            var upids  = map.TryGetValue("unitPids",      out var upVal) ? DecodeArray(upVal, $"{fieldName}.unitPids",      (v, p) => DecodeDsiUnitPid(v, p))         : null;
            var dts    = OptionalDateTimeArray(map, "dateTimes", fieldName);

            DSIRegionMU?                      bivReg    = null;
            IReadOnlyList<DSIDependenciesMU>? bivDeps   = null;
            DSIRegionMU?                      multiReg  = null;
            IReadOnlyList<DSIDependenciesMU>? multiDeps = null;

            if (map.TryGetValue("bivariateUncertainty", out var bVal))
                (bivReg, bivDeps) = DecodeDsiMultiUnc(bVal, $"{fieldName}.bivariateUncertainty");
            if (map.TryGetValue("multivariateUncertainty", out var mVal))
                (multiReg, multiDeps) = DecodeDsiMultiUnc(mVal, $"{fieldName}.multivariateUncertainty");

            if (form == "cartesian")
            {
                return DSIComplexListXmlList.FromCartesian(first, second, units, labels, qks, upids, dts, bivReg, multiReg)
                       with { BivariateDependencies = bivDeps, MultivariateDependencies = multiDeps };
            }

            if (form == "polar")
            {
                var phaseUnits = RequireTextArray(map, "phaseUnits", fieldName).Select(u => new DSIUnit(u)).ToArray();
                var phasePids  = map.TryGetValue("phaseUnitPids", out var ppVal) ? DecodeArray(ppVal, $"{fieldName}.phaseUnitPids", (v, p) => DecodeDsiUnitPid(v, p)) : null;
                return DSIComplexListXmlList.FromPolar(first, second, units, phaseUnits, labels, qks, upids, phasePids, dts, bivReg, multiReg)
                       with { BivariateDependencies = bivDeps, MultivariateDependencies = multiDeps };
            }

            throw new FormatException($"Invalid DSIComplexListXmlList form '{form}' at '{fieldName}'.");
        }

        private static CBORValue EncodeDsiList(DSIList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(4)
            {
                new(CBORValue.FromText("dsi"),      CBORValue.FromText("list")),
                new(CBORValue.FromText("children"), CBORValue.FromArray(list.Children.Select(EncodeDsiQuantity)))
            };

            if (!String.IsNullOrWhiteSpace(list.Label))
                AddText(entries, "label", list.Label);
            if (list.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(list.DateTime.Value));

            return CBORValue.FromMap(entries);
        }

        private static DSIList DecodeDsiList(Dictionary<String, CBORValue> map, String fieldName)
        {
            var childrenVal = RequireField(map, "children", fieldName);
            var children    = DecodeArray(childrenVal, $"{fieldName}.children", (v, p) =>
            {
                var qty = DecodeDsiQuantity(v, p);
                return qty is IDSIListMember member
                           ? member
                           : throw new FormatException($"Quantity '{qty.ElementName}' is not a valid <si:list> child at '{p}'.");
            });

            return new DSIList(children, OptionalText(map, "label"), OptionalDateTimeOffset(map, "dateTime", fieldName));
        }

        private static CBORValue EncodeDsiCorrelations(DSICorrelations corr)
            => CBORValue.FromMap(
            [
                new(CBORValue.FromText("values"),                CBORValue.FromArray(
                    corr.ExactValues is null
                        ? corr.Values.Select(EncodeDsiDouble)
                        : corr.ExactValues.Select(value => value.HasValue ? EncodeDsiDecimal(value.Value) : CBORValue.FromHalf(Half.NaN)))),
                new(CBORValue.FromText("correlatedQuantityIds"), CBORValue.FromArray(corr.CorrelatedQuantityIds.Select(CBORValue.FromText)))
            ]);

        private static DSICorrelations DecodeDsiCorrelations(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            static Decimal? Coefficient(CBORValue value, String path)
            {
                if (value.Kind is CBORValueKind.HalfFloat or CBORValueKind.SingleFloat or CBORValueKind.DoubleFloat &&
                    Double.IsNaN(value.AsDouble()))
                    return null;

                var coefficient = DecodeDsiDecimal(value, path);
                return coefficient is >= -1m and <= 1m
                           ? coefficient
                           : throw new FormatException($"Correlation outside [-1, 1] at '{path}'.");
            }

            var vals = DecodeArray(RequireField(map, "values", fieldName), $"{fieldName}.values", Coefficient);
            var ids  = RequireTextArray(map, "correlatedQuantityIds", fieldName);
            return DSICorrelations.FromDecimals(vals, ids);
        }

        private static CBORValue EncodeDsiUnivariateUncertainty(DSIUnivariateUncertainty unc)
        {
            switch (unc)
            {
                case DSIStandardMU std:
                {
                    var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
                    {
                        new(CBORValue.FromText("kind"),            CBORValue.FromText("standardMU")),
                        new(CBORValue.FromText("valueStandardMU"), EncodeDsiDecimal(std.ValueStandardMU))
                    };
                    AppendCommonUncertaintyFields(entries, std.Distribution, std.DistributionParameter1, std.DistributionParameter2, std.DegreesOfFreedom, std.Correlations);
                    return CBORValue.FromMap(entries);
                }

                case DSIExpandedMU exp:
                {
                    var entries = new List<KeyValuePair<CBORValue, CBORValue>>(9)
                    {
                        new(CBORValue.FromText("kind"),            CBORValue.FromText(exp.IsLegacy ? "expandedUnc" : "expandedMU")),
                        new(CBORValue.FromText("valueExpandedMU"), EncodeDsiDecimal(exp.ValueExpandedMU)),
                        new(CBORValue.FromText("coverageFactor"),  EncodeDsiDecimal(exp.CoverageFactor))
                    };
                    if (exp.CoverageProbability.HasValue && !Double.IsNaN(exp.CoverageProbability.Value))
                        entries.Add(new(CBORValue.FromText("coverageProbability"), EncodeDsiDouble(exp.CoverageProbability.Value)));
                    AppendCommonUncertaintyFields(entries, exp.Distribution, exp.DistributionParameter1, exp.DistributionParameter2, exp.DegreesOfFreedom, exp.Correlations);
                    return CBORValue.FromMap(entries);
                }

                case DSICoverageIntervalMU ci:
                {
                    var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
                    {
                        new(CBORValue.FromText("kind"),            CBORValue.FromText(ci.IsLegacy ? "coverageInterval" : "coverageIntervalMU")),
                        new(CBORValue.FromText("valueStandardMU"), EncodeDsiDecimal(ci.ValueStandardMU)),
                        new(CBORValue.FromText("intervalMin"),     EncodeDsiDecimal(ci.IntervalMin)),
                        new(CBORValue.FromText("intervalMax"),     EncodeDsiDecimal(ci.IntervalMax))
                    };
                    if (ci.CoverageProbability.HasValue && !Double.IsNaN(ci.CoverageProbability.Value))
                        entries.Add(new(CBORValue.FromText("coverageProbability"), EncodeDsiDouble(ci.CoverageProbability.Value)));
                    AppendCommonUncertaintyFields(entries, ci.Distribution, ci.DistributionParameter1, ci.DistributionParameter2, ci.DegreesOfFreedom, ci.Correlations);
                    return CBORValue.FromMap(entries);
                }

                case DSIDependenciesMU dep:
                    return EncodeDsiDependenciesMU(dep);

                default:
                    throw new NotSupportedException($"Unsupported univariate uncertainty '{unc.GetType().Name}'.");
            }
        }

        private static CBORValue EncodeDsiDependenciesMU(DSIDependenciesMU dep)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("kind"),                 CBORValue.FromText("dependenciesMU")),
                new(CBORValue.FromText("inputQuantityIds"),     CBORValue.FromArray(dep.InputQuantityIds.Select(CBORValue.FromText))),
                new(CBORValue.FromText("valueContributionsMU"), CBORValue.FromArray(dep.ValueContributionsMU.Select(EncodeDsiDecimal)))
            };

            if (dep.ValueStandardMU.HasValue)
                entries.Add(new(CBORValue.FromText("valueStandardMU"), EncodeDsiDecimal(dep.ValueStandardMU.Value)));
            if (dep.Labels is { Count: > 0 })
                AddTextArray(entries, "labels", dep.Labels);
            if (dep.EffectiveDegreesOfFreedom.HasValue)
                entries.Add(new(CBORValue.FromText("effectiveDegreesOfFreedom"), EncodeDsiDouble(dep.EffectiveDegreesOfFreedom.Value)));

            return CBORValue.FromMap(entries);
        }

        private static void AppendCommonUncertaintyFields(List<KeyValuePair<CBORValue, CBORValue>> entries,
                                                          String?                                  distribution,
                                                          Decimal?                                 p1,
                                                          Decimal?                                 p2,
                                                          Double?                                  dof,
                                                          DSICorrelations?                         correlations)
        {
            if (!String.IsNullOrWhiteSpace(distribution))
                AddText(entries, "distribution", distribution);
            if (p1.HasValue)
                entries.Add(new(CBORValue.FromText("distributionParameter1"), EncodeDsiDecimal(p1.Value)));
            if (p2.HasValue)
                entries.Add(new(CBORValue.FromText("distributionParameter2"), EncodeDsiDecimal(p2.Value)));
            if (dof.HasValue)
                entries.Add(new(CBORValue.FromText("degreesOfFreedom"), EncodeDsiDouble(dof.Value)));
            if (correlations is not null)
                entries.Add(new(CBORValue.FromText("correlations"), EncodeDsiCorrelations(correlations)));
        }

        private static DSIUnivariateUncertainty DecodeDsiUnivariateUncertainty(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var kind = RequireText(map, "kind", fieldName);

            if (kind is "expandedUnc" or "coverageInterval" &&
                (map.ContainsKey("distributionParameter1") || map.ContainsKey("distributionParameter2") ||
                 map.ContainsKey("degreesOfFreedom") || map.ContainsKey("correlations")))
                throw new FormatException($"Unsupported fields in deprecated D-SI uncertainty at '{fieldName}'.");

            switch (kind)
            {
                case "standardMU":
                    return new DSIStandardMU(
                        ValueStandardMU:        DecodeDsiDecimal(RequireField(map, "valueStandardMU", fieldName), $"{fieldName}.valueStandardMU"),
                        Distribution:           OptionalText(map, "distribution"),
                        DistributionParameter1: map.TryGetValue("distributionParameter1", out var s1) ? DecodeDsiDecimal(s1, $"{fieldName}.distributionParameter1") : null,
                        DistributionParameter2: map.TryGetValue("distributionParameter2", out var s2) ? DecodeDsiDecimal(s2, $"{fieldName}.distributionParameter2") : null,
                        DegreesOfFreedom:       map.TryGetValue("degreesOfFreedom",       out var sd) ? DecodeDsiDouble(sd,  $"{fieldName}.degreesOfFreedom")       : null,
                        Correlations:           map.TryGetValue("correlations",           out var sc) ? DecodeDsiCorrelations(sc, $"{fieldName}.correlations")      : null);

                case "expandedUnc":
                case "expandedMU":
                {
                    Double? prob = null;
                    if (map.TryGetValue("coverageProbability", out var cpVal))
                    {
                        var d = DecodeDsiDouble(cpVal, $"{fieldName}.coverageProbability");
                        prob = Double.IsNaN(d) ? null : d;
                    }
                    return new DSIExpandedMU(
                        ValueExpandedMU:        DecodeDsiDecimal(RequireField(map, "valueExpandedMU", fieldName), $"{fieldName}.valueExpandedMU"),
                        CoverageFactor:         DecodeDsiDecimal(RequireField(map, "coverageFactor",  fieldName), $"{fieldName}.coverageFactor"),
                        CoverageProbability:    prob,
                        Distribution:           OptionalText(map, "distribution"),
                        DistributionParameter1: map.TryGetValue("distributionParameter1", out var e1) ? DecodeDsiDecimal(e1, $"{fieldName}.distributionParameter1") : null,
                        DistributionParameter2: map.TryGetValue("distributionParameter2", out var e2) ? DecodeDsiDecimal(e2, $"{fieldName}.distributionParameter2") : null,
                        DegreesOfFreedom:       map.TryGetValue("degreesOfFreedom",       out var ed) ? DecodeDsiDouble(ed,  $"{fieldName}.degreesOfFreedom")       : null,
                        Correlations:           map.TryGetValue("correlations",           out var ec) ? DecodeDsiCorrelations(ec, $"{fieldName}.correlations")      : null) { IsLegacy = kind == "expandedUnc" };
                }

                case "coverageInterval":
                case "coverageIntervalMU":
                {
                    Double? prob = null;
                    if (map.TryGetValue("coverageProbability", out var cpVal))
                    {
                        var d = DecodeDsiDouble(cpVal, $"{fieldName}.coverageProbability");
                        prob = Double.IsNaN(d) ? null : d;
                    }
                    return new DSICoverageIntervalMU(
                        ValueStandardMU:        DecodeDsiDecimal(RequireField(map, "valueStandardMU", fieldName), $"{fieldName}.valueStandardMU"),
                        IntervalMin:            DecodeDsiDecimal(RequireField(map, "intervalMin",     fieldName), $"{fieldName}.intervalMin"),
                        IntervalMax:            DecodeDsiDecimal(RequireField(map, "intervalMax",     fieldName), $"{fieldName}.intervalMax"),
                        CoverageProbability:    prob,
                        Distribution:           OptionalText(map, "distribution"),
                        DistributionParameter1: map.TryGetValue("distributionParameter1", out var c1) ? DecodeDsiDecimal(c1, $"{fieldName}.distributionParameter1") : null,
                        DistributionParameter2: map.TryGetValue("distributionParameter2", out var c2) ? DecodeDsiDecimal(c2, $"{fieldName}.distributionParameter2") : null,
                        DegreesOfFreedom:       map.TryGetValue("degreesOfFreedom",       out var cd) ? DecodeDsiDouble(cd,  $"{fieldName}.degreesOfFreedom")       : null,
                        Correlations:           map.TryGetValue("correlations",           out var cc) ? DecodeDsiCorrelations(cc, $"{fieldName}.correlations")      : null) { IsLegacy = kind == "coverageInterval" };
                }

                case "dependenciesMU":
                    return DecodeDsiDependenciesMU(map, fieldName);

                default:
                    throw new FormatException($"Unsupported DsiUnivariateUnc kind '{kind}' at '{fieldName}'.");
            }
        }

        private static DSIDependenciesMU DecodeDsiDependenciesMU(Dictionary<String, CBORValue> map, String fieldName)
            => new(
                inputQuantityIds:          RequireTextArray(map, "inputQuantityIds", fieldName),
                valueContributionsMU:      DecodeDecimalArray(RequireField(map, "valueContributionsMU", fieldName), $"{fieldName}.valueContributionsMU"),
                valueStandardMU:           map.TryGetValue("valueStandardMU", out var uVal) ? DecodeDsiDecimal(uVal, $"{fieldName}.valueStandardMU") : null,
                labels:                    OptionalTextArray(map, "labels"),
                effectiveDegreesOfFreedom: map.TryGetValue("effectiveDegreesOfFreedom", out var dVal) ? DecodeDsiDouble(dVal, $"{fieldName}.effectiveDegreesOfFreedom") : null);

        private static CBORValue EncodeDsiRegionMU(DSIRegionMU region)
        {
            var matrixCols = region.CovarianceMatrix.Columns.Select(col =>
                CBORValue.FromArray(col.Select(comp =>
                    CBORValue.FromMap(
                    [
                        new(CBORValue.FromText("value"), EncodeDsiDecimal(comp.Value)),
                        new(CBORValue.FromText("unit"),  CBORValue.FromText(comp.Unit.Text))
                    ]))));

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("kind"),             CBORValue.FromText(region.IsLegacy ? "legacyRegion" : "regionMU")),
                new(CBORValue.FromText("regionKind"),       CBORValue.FromText(region.Kind == DSIRegionKind.Ellipsoidal ? "ellipsoidal" : "rectangular")),
                new(CBORValue.FromText("covarianceMatrix"), CBORValue.FromArray(matrixCols)),
                new(CBORValue.FromText("coverageFactor"),   EncodeDsiDecimal(region.CoverageFactor))
            };

            if (region.CoverageProbability.HasValue && !Double.IsNaN(region.CoverageProbability.Value))
                entries.Add(new(CBORValue.FromText("coverageProbability"), EncodeDsiDouble(region.CoverageProbability.Value)));
            if (!String.IsNullOrWhiteSpace(region.Distribution))
                AddText(entries, "distribution", region.Distribution);
            if (region.DegreesOfFreedom.HasValue)
                entries.Add(new(CBORValue.FromText("degreesOfFreedom"), EncodeDsiDouble(region.DegreesOfFreedom.Value)));

            return CBORValue.FromMap(entries);
        }

        private static CBORValue EncodeDsiMultiDependenciesMU(IReadOnlyList<DSIDependenciesMU> deps)
            => CBORValue.FromMap(
            [
                new(CBORValue.FromText("kind"),         CBORValue.FromText("multiDependenciesMU")),
                new(CBORValue.FromText("dependencies"), CBORValue.FromArray(deps.Select(EncodeDsiDependenciesMU)))
            ]);

        private static (DSIRegionMU? Region, IReadOnlyList<DSIDependenciesMU>? Dependencies) DecodeDsiMultiUnc(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var kind = RequireText(map, "kind", fieldName);

            if (kind is "regionMU" or "legacyRegion")
            {
                var rKindText = RequireText(map, "regionKind", fieldName);
                var rKind     = rKindText switch
                {
                    "ellipsoidal" => DSIRegionKind.Ellipsoidal,
                    "rectangular" => DSIRegionKind.Rectangular,
                    _             => throw new FormatException($"Invalid regionKind '{rKindText}' at '{fieldName}'.")
                };

                var covVal = RequireField(map, "covarianceMatrix", fieldName);
                if (covVal.Kind == CBORValueKind.Array)
                {
                    DCCSimulationLimits.Dimension(covVal.Count);
                    foreach (var column in covVal.AsArray())
                        if (column.Kind == CBORValueKind.Array) DCCSimulationLimits.Dimension(column.Count);
                }
                var cols   = DecodeArray(covVal, $"{fieldName}.covarianceMatrix", (colVal, colPath) =>
                    (IEnumerable<DSICovarianceComponent>) DecodeArray(colVal, colPath, (compVal, compPath) =>
                    {
                        var compMap = IndexMap(compVal, compPath);
                        return new DSICovarianceComponent(
                            DecodeDsiDecimal(RequireField(compMap, "value", compPath), $"{compPath}.value"),
                            new DSIUnit(RequireText(compMap, "unit", compPath)));
                    }));

                Double? prob = null;
                if (map.TryGetValue("coverageProbability", out var cpVal))
                {
                    var d = DecodeDsiDouble(cpVal, $"{fieldName}.coverageProbability");
                    prob = Double.IsNaN(d) ? null : d;
                }

                if (kind == "legacyRegion" && map.ContainsKey("degreesOfFreedom"))
                    throw new FormatException("Legacy regions cannot carry degreesOfFreedom.");

                var region = new DSIRegionMU(
                    Kind:                rKind,
                    CovarianceMatrix:    new DSICovarianceMatrix(cols),
                    CoverageFactor:      DecodeDsiDecimal(RequireField(map, "coverageFactor", fieldName), $"{fieldName}.coverageFactor"),
                    CoverageProbability: prob,
                    Distribution:        OptionalText(map, "distribution"),
                    DegreesOfFreedom:    map.TryGetValue("degreesOfFreedom", out var dofVal) ? DecodeDsiDouble(dofVal, $"{fieldName}.degreesOfFreedom") : null) { IsLegacy = kind == "legacyRegion" };

                return (region, null);
            }

            if (kind == "multiDependenciesMU")
            {
                var depsVal = RequireField(map, "dependencies", fieldName);
                var deps    = DecodeArray(depsVal, $"{fieldName}.dependencies", (v, p) => DecodeDsiDependenciesMU(IndexMap(v, p), p));
                return (null, deps);
            }

            throw new FormatException($"Unsupported DsiMultiUnc kind '{kind}' at '{fieldName}'.");
        }

        #endregion

        #region 3. DCC v3.4.0 / v4 Domain Maps (§4)

        private static CBORValue EncodeRootMap(DigitalCalibrationCertificate cert, Boolean includeXmlSignatures)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("format"),        CBORValue.FromText(FormatIdentifier)),
                new(CBORValue.FromText("formatVersion"), CBORValue.FromInt64(FormatVersion)),
                new(CBORValue.FromText("schemaVersion"), CBORValue.FromText(cert.SchemaVersion))
            };

            if (!String.IsNullOrEmpty(cert.SchemaLocation))
                AddText(entries, "schemaLocation", cert.SchemaLocation);

            if (cert.ReportTitle is not null)
                entries.Add(new(CBORValue.FromText("reportTitle"), EncodeDccText(cert.ReportTitle)));

            entries.Add(new(CBORValue.FromText("administrativeData"), EncodeAdministrativeData(cert.AdministrativeData)));
            entries.Add(new(CBORValue.FromText("measurementResults"), EncodeMeasurementResultList(cert.MeasurementResults)));

            if (cert.Comment is not null)
                entries.Add(new(CBORValue.FromText("comment"), CBORValue.FromArray(cert.Comment.Elements.Select(EncodeXmlAstNode))));

            if (cert.Document is not null)
                entries.Add(new(CBORValue.FromText("document"), EncodeByteData(cert.Document)));

            if (includeXmlSignatures)
            {
                var rawSigs = cert.GetRawXmlSignatures();
                DCCResourceLimits.Default.Signatures(rawSigs.Count);
                if (rawSigs.Count > 0)
                    AddTextArray(entries, "xmlSignatures", rawSigs);
            }

            return CBORValue.FromMap(entries);
        }

        private static DigitalCalibrationCertificate DecodeRootMap(CBORValue rootVal, DCCResourceLimits limits)
        {
            var map    = IndexMap(rootVal, "DccRootMap");
            var format = RequireText(map, "format", "DccRootMap");
            if (format != FormatIdentifier)
                throw new FormatException($"Expected mCBOR-DCC format '{FormatIdentifier}', found '{format}'.");

            var formatVerVal = RequireField(map, "formatVersion", "DccRootMap");
            if (formatVerVal.Kind != CBORValueKind.UnsignedInteger || formatVerVal.AsUInt64() != FormatVersion)
                throw new FormatException($"Unsupported mCBOR-DCC formatVersion (expected {FormatVersion}).");

            var schemaVersion  = RequireText(map, "schemaVersion", "DccRootMap");
            var schemaLocation = OptionalText(map, "schemaLocation");
            var reportTitle    = map.TryGetValue("reportTitle", out var rtVal) ? DecodeDccText(rtVal, "reportTitle") : null;
            var admin          = DecodeAdministrativeData(RequireField(map, "administrativeData", "DccRootMap"));
            var results        = DecodeMeasurementResultList(RequireField(map, "measurementResults", "DccRootMap"));

            DCCComment? comment = null;
            if (map.TryGetValue("comment", out var commentVal))
            {
                var els = DecodeArray(commentVal, "comment", (v, _) => DecodeXmlAstNode(v));
                comment = new DCCComment(els);
            }

            var doc = map.TryGetValue("document", out var docVal) ? DecodeByteData(docVal, "document") : null;

            limits.Signatures(map.TryGetValue("xmlSignatures", out var embedded) && embedded.Kind == CBORValueKind.Array
                                  ? embedded.Count : 0);
            String[]?   rawXmlSigs = OptionalTextArray(map, "xmlSignatures");
            XElement[]? parsedSigs = null;
            if (rawXmlSigs is { Length: > 0 })
            {
                parsedSigs = new XElement[rawXmlSigs.Length];
                for (var i = 0; i < rawXmlSigs.Length; i++)
                    parsedSigs[i] = limits.ReadSignature(rawXmlSigs[i]);
            }

            var cert = new DigitalCalibrationCertificate(
                administrativeData: admin,
                measurementResults: results,
                reportTitle:        reportTitle,
                comment:            comment,
                document:           doc,
                schemaVersion:      schemaVersion,
                signatures:         parsedSigs,
                schemaLocation:     schemaLocation);

            if (rawXmlSigs is { Length: > 0 })
                cert.SetParsedXmlSignatures(rawXmlSigs, nonCanonical: false);

            return cert;
        }

        private static CBORValue EncodeLocalizedString(DCCLocalizedString str)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(5)
            {
                new(CBORValue.FromText("value"), CBORValue.FromText(str.Text ?? String.Empty))
            };
            if (str.Language.HasValue)
                AddText(entries, "lang", str.Language.Value.Value);
            AddReferences(entries, str.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCLocalizedString DecodeLocalizedString(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var text = RequireText(map, "value", fieldName);
            var lang = OptionalText(map, "lang") is { } l ? new ISO639LanguageCode(l) : (ISO639LanguageCode?) null;
            return new DCCLocalizedString(text, lang, ReadReferences(map));
        }

        private static CBORValue EncodeDccText(DCCText text)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(3)
            {
                new(CBORValue.FromText("contents"), CBORValue.FromArray(text.Contents.Select(EncodeLocalizedString)))
            };
            if (!String.IsNullOrWhiteSpace(text.Id))
                AddText(entries, "id", text.Id);
            if (text.RefIds.Count > 0)
                AddTextArray(entries, "refId", text.RefIds);
            return CBORValue.FromMap(entries);
        }

        private static DCCText DecodeDccText(CBORValue val, String fieldName)
        {
            var map      = IndexMap(val, fieldName);
            var contents = DecodeArray(RequireField(map, "contents", fieldName), $"{fieldName}.contents", DecodeLocalizedString);
            var id       = OptionalText(map, "id");
            var refIds   = OptionalTextArray(map, "refId");
            return new DCCText(contents, id, refIds);
        }

        private static CBORValue EncodeByteData(DCCByteData bd)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(8)
            {
                new(CBORValue.FromText("fileName"), CBORValue.FromText(bd.FileName)),
                new(CBORValue.FromText("mimeType"), CBORValue.FromText(bd.MimeType)),
                new(CBORValue.FromText("data"),     CBORValue.FromBytes(bd.Data))
            };
            if (bd.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(bd.Name)));
            if (bd.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(bd.Description)));
            AddReferences(entries, bd.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCByteData DecodeByteData(CBORValue val, String fieldName)
        {
            var map      = IndexMap(val, fieldName);
            var fileName = RequireText(map, "fileName", fieldName);
            var mimeType = RequireText(map, "mimeType", fieldName);
            var dataVal  = RequireField(map, "data", fieldName);
            if (dataVal.Kind != CBORValueKind.ByteString)
                throw new FormatException($"Expected byte string at '{fieldName}.data'.");

            var name = map.TryGetValue("name",        out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")            : null;
            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;
            return new DCCByteData(fileName, mimeType, dataVal.AsBytes(), name, desc, ReadReferences(map));
        }

        private static CBORValue EncodeCustomXml(DCCCustomXml xml)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(4);
            if (xml.Content is not null)
                entries.Add(new(CBORValue.FromText("element"), EncodeXmlAstNode(xml.Content)));
            AddReferences(entries, xml.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCCustomXml DecodeCustomXml(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            var el  = map.TryGetValue("element", out var elVal) ? DecodeXmlAstNode(elVal) : null;
            return new DCCCustomXml(el, ReadReferences(map));
        }

        private static CBORValue EncodeRichContent(DCCRichContent rc)
        {
            var encodedParts = rc.Parts.Select(part =>
            {
                if (part.Text is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("content")), new(CBORValue.FromText("content"), EncodeLocalizedString(part.Text))]);
                if (part.File is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("file")), new(CBORValue.FromText("file"), EncodeByteData(part.File))]);
                return CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("formula")), new(CBORValue.FromText("formula"), EncodeFormula(part.Formula!))]);
            });

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(5)
            {
                new(CBORValue.FromText("items"), CBORValue.FromArray(encodedParts))
            };
            if (rc.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(rc.Name)));
            AddReferences(entries, rc.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCRichContent DecodeRichContent(CBORValue val, String fieldName)
        {
            var map   = IndexMap(val, fieldName);
            var parts = DecodeArray(RequireField(map, "items", fieldName), $"{fieldName}.items", (itemVal, itemPath) =>
            {
                var pMap = IndexMap(itemVal, itemPath);
                var kind = RequireText(pMap, "kind", itemPath);
                return kind switch
                {
                    "content" => DCCRichContentPart.FromText(DecodeLocalizedString(RequireField(pMap, "content", itemPath), $"{itemPath}.content")),
                    "file"    => DCCRichContentPart.FromFile(DecodeByteData(RequireField(pMap, "file", itemPath), $"{itemPath}.file")),
                    "formula" => DCCRichContentPart.FromFormula(DecodeFormula(RequireField(pMap, "formula", itemPath), $"{itemPath}.formula")),
                    _         => throw new FormatException($"Unsupported DccRichContentItem kind '{kind}' at '{itemPath}'.")
                };
            });

            var name = map.TryGetValue("name", out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name") : null;
            return new DCCRichContent(parts, name, ReadReferences(map));
        }

        private static CBORValue EncodeLocation(DCCLocation loc)
        {
            var fields = loc.Fields.Select(f => f.Kind switch
            {
                DCCLocationFieldKind.City                => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("city")),                new(CBORValue.FromText("value"), CBORValue.FromText(f.TextValue!))]),
                DCCLocationFieldKind.CountryCode         => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("countryCode")),         new(CBORValue.FromText("value"), CBORValue.FromText(f.CountryCode!.Value.Value))]),
                DCCLocationFieldKind.PostCode            => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("postCode")),            new(CBORValue.FromText("value"), CBORValue.FromText(f.TextValue!))]),
                DCCLocationFieldKind.PostOfficeBox       => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("postOfficeBox")),       new(CBORValue.FromText("value"), CBORValue.FromText(f.TextValue!))]),
                DCCLocationFieldKind.State               => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("state")),               new(CBORValue.FromText("value"), CBORValue.FromText(f.TextValue!))]),
                DCCLocationFieldKind.Street              => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("street")),              new(CBORValue.FromText("value"), CBORValue.FromText(f.TextValue!))]),
                DCCLocationFieldKind.StreetNo            => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("streetNo")),            new(CBORValue.FromText("value"), CBORValue.FromText(f.TextValue!))]),
                DCCLocationFieldKind.Further             => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("further")),             new(CBORValue.FromText("further"), EncodeRichContent(f.Further!))]),
                DCCLocationFieldKind.PositionCoordinates => CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("positionCoordinates")), new(CBORValue.FromText("positionCoordinates"), EncodePositionCoordinates(f.PositionCoordinates!))]),
                _ => throw new NotSupportedException($"Unsupported location field kind '{f.Kind}'.")
            });

            return CBORValue.FromMap([new(CBORValue.FromText("fields"), CBORValue.FromArray(fields))]);
        }

        private static DCCLocation DecodeLocation(CBORValue val, String fieldName)
        {
            var map    = IndexMap(val, fieldName);
            var fields = DecodeArray(RequireField(map, "fields", fieldName), $"{fieldName}.fields", (fVal, fPath) =>
            {
                var fMap = IndexMap(fVal, fPath);
                var kind = RequireText(fMap, "kind", fPath);
                return kind switch
                {
                    "city"                => DCCLocationField.FromCity(RequireText(fMap, "value", fPath)),
                    "countryCode"         => DCCLocationField.FromCountryCode(new ISO3166CountryCode(RequireText(fMap, "value", fPath))),
                    "postCode"            => DCCLocationField.FromPostCode(RequireText(fMap, "value", fPath)),
                    "postOfficeBox"       => DCCLocationField.FromPostOfficeBox(RequireText(fMap, "value", fPath)),
                    "state"               => DCCLocationField.FromState(RequireText(fMap, "value", fPath)),
                    "street"              => DCCLocationField.FromStreet(RequireText(fMap, "value", fPath)),
                    "streetNo"            => DCCLocationField.FromStreetNo(RequireText(fMap, "value", fPath)),
                    "further"             => DCCLocationField.FromFurther(DecodeRichContent(RequireField(fMap, "further", fPath), $"{fPath}.further")),
                    "positionCoordinates" => DCCLocationField.FromPositionCoordinates(DecodePositionCoordinates(RequireField(fMap, "positionCoordinates", fPath), $"{fPath}.positionCoordinates")),
                    _                     => throw new FormatException($"Unsupported DccLocationField kind '{kind}' at '{fPath}'.")
                };
            });

            return new DCCLocation(fields);
        }

        private static CBORValue EncodePositionCoordinates(DCCPositionCoordinates coords)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("positionCoordinateSystem"), CBORValue.FromText(coords.CoordinateSystem)),
                new(CBORValue.FromText("positionCoordinate1"),      EncodeDsiReal(coords.Coordinate1)),
                new(CBORValue.FromText("positionCoordinate2"),      EncodeDsiReal(coords.Coordinate2))
            };
            if (coords.Coordinate3 is not null)
                entries.Add(new(CBORValue.FromText("positionCoordinate3"), EncodeDsiReal(coords.Coordinate3)));
            if (!String.IsNullOrWhiteSpace(coords.Reference))
                AddText(entries, "reference", coords.Reference);
            if (coords.Declaration is not null)
                entries.Add(new(CBORValue.FromText("declaration"), EncodeRichContent(coords.Declaration)));
            if (coords.Link is not null)
                AddText(entries, "link", coords.Link.OriginalString);
            AddReferences(entries, coords.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCPositionCoordinates DecodePositionCoordinates(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var sys  = RequireText(map, "positionCoordinateSystem", fieldName);
            var c1   = DecodeDsiRealOrTag44252(RequireField(map, "positionCoordinate1", fieldName), $"{fieldName}.positionCoordinate1");
            var c2   = DecodeDsiRealOrTag44252(RequireField(map, "positionCoordinate2", fieldName), $"{fieldName}.positionCoordinate2");
            var c3   = map.TryGetValue("positionCoordinate3", out var c3Val) ? DecodeDsiRealOrTag44252(c3Val, $"{fieldName}.positionCoordinate3") : null;
            var decl = map.TryGetValue("declaration", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.declaration") : null;
            var link = OptionalUri(map, "link", fieldName);
            return new DCCPositionCoordinates(sys, c1, c2, c3, OptionalText(map, "reference"), decl, link, ReadReferences(map));
        }

        private static CBORValue EncodeContact(DCCContact c)
            => EncodeContactCore(c.Name, c.Location, c.EMail, c.Phone, c.Fax, c.Link, c.DescriptionData, c.References);

        private static CBORValue EncodeContactNotStrict(DCCContactNotStrict c)
            => EncodeContactCore(c.Name, c.Location, c.EMail, c.Phone, c.Fax, c.Link, c.DescriptionData, c.References);

        private static CBORValue EncodeContactCore(DCCText                 name,
                                                   DCCLocation?            location,
                                                   String?                 email,
                                                   String?                 phone,
                                                   String?                 fax,
                                                   Uri?                    link,
                                                   DCCByteData?            descriptionData,
                                                   DCCReferenceAttributes? refs)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("name"), EncodeDccText(name))
            };
            if (!String.IsNullOrWhiteSpace(email))
                AddText(entries, "eMail", email);
            if (!String.IsNullOrWhiteSpace(phone))
                AddText(entries, "phone", phone);
            if (!String.IsNullOrWhiteSpace(fax))
                AddText(entries, "fax", fax);
            if (link is not null)
                AddText(entries, "link", link.OriginalString);
            if (location is not null)
                entries.Add(new(CBORValue.FromText("location"), EncodeLocation(location)));
            if (descriptionData is not null)
                entries.Add(new(CBORValue.FromText("descriptionData"), EncodeByteData(descriptionData)));
            AddReferences(entries, refs);
            return CBORValue.FromMap(entries);
        }

        private static DCCContact DecodeContact(CBORValue val, String fieldName)
        {
            var map      = IndexMap(val, fieldName);
            var name     = DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name");
            var location = DecodeLocation(RequireField(map, "location", fieldName), $"{fieldName}.location");
            var descData = map.TryGetValue("descriptionData", out var dVal) ? DecodeByteData(dVal, $"{fieldName}.descriptionData") : null;
            return new DCCContact(name, location, OptionalText(map, "eMail"), OptionalText(map, "phone"), OptionalText(map, "fax"), OptionalUri(map, "link", fieldName), descData, ReadReferences(map));
        }

        private static DCCContactNotStrict DecodeContactNotStrict(CBORValue val, String fieldName)
        {
            var map      = IndexMap(val, fieldName);
            var name     = DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name");
            var location = map.TryGetValue("location",        out var lVal) ? DecodeLocation(lVal, $"{fieldName}.location")        : null;
            var descData = map.TryGetValue("descriptionData", out var dVal) ? DecodeByteData(dVal, $"{fieldName}.descriptionData") : null;
            return new DCCContactNotStrict(name, location, OptionalText(map, "eMail"), OptionalText(map, "phone"), OptionalText(map, "fax"), OptionalUri(map, "link", fieldName), descData, ReadReferences(map));
        }

        private static CBORValue EncodeSoftware(DCCSoftware sw)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("name"),    EncodeDccText(sw.Name)),
                new(CBORValue.FromText("release"), CBORValue.FromText(sw.Release))
            };
            if (sw.Kind.HasValue)
                AddText(entries, "type", DCCEnumFormatting.ToXml(sw.Kind.Value));
            if (sw.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(sw.Description)));
            AddReferences(entries, sw.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCSoftware DecodeSoftware(CBORValue val, String fieldName)
        {
            var map     = IndexMap(val, fieldName);
            var name    = DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name");
            var release = RequireText(map, "release", fieldName);

            DCCSoftwareKind? kind = null;
            if (OptionalText(map, "type") is { } typeStr)
            {
                if (!DCCEnumFormatting.TryParseSoftwareKind(typeStr, out var parsedKind))
                    throw new FormatException($"Invalid software type '{typeStr}' at '{fieldName}'.");
                kind = parsedKind;
            }

            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;
            return new DCCSoftware(name, release, kind, desc, ReadReferences(map));
        }

        private static CBORValue EncodeIdentification(DCCIdentification id)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("issuer"), CBORValue.FromText(DCCEnumFormatting.ToXml(id.Issuer))),
                new(CBORValue.FromText("value"),  CBORValue.FromText(id.Value))
            };
            if (id.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(id.Name)));
            AddReferences(entries, id.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCIdentification DecodeIdentification(CBORValue val, String fieldName)
        {
            var map       = IndexMap(val, fieldName);
            var issuerTxt = RequireText(map, "issuer", fieldName);
            if (!DCCEnumFormatting.TryParseIssuer(issuerTxt, out var issuer))
                throw new FormatException($"Invalid identification issuer '{issuerTxt}' at '{fieldName}'.");

            var value = RequireText(map, "value", fieldName);
            var name  = map.TryGetValue("name", out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name") : null;
            return new DCCIdentification(issuer, value, name, ReadReferences(map));
        }

        private static CBORValue EncodeEquipmentClass(DCCEquipmentClass ec)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("reference"), CBORValue.FromText(ec.Reference)),
                new(CBORValue.FromText("classID"),   CBORValue.FromText(ec.ClassId))
            };
            if (ec.Link is not null)
                AddText(entries, "link", ec.Link.OriginalString);
            AddReferences(entries, ec.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCEquipmentClass DecodeEquipmentClass(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCEquipmentClass(
                RequireText(map, "reference", fieldName),
                RequireText(map, "classID",   fieldName),
                OptionalUri(map, "link", fieldName),
                ReadReferences(map));
        }

        private static CBORValue EncodeHash(DCCHash h)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(11)
            {
                new(CBORValue.FromText("referral"),   EncodeDccText(h.Referral)),
                new(CBORValue.FromText("referralID"), CBORValue.FromText(h.ReferralId)),
                new(CBORValue.FromText("procedure"),  CBORValue.FromText(h.Procedure)),
                new(CBORValue.FromText("value"),      CBORValue.FromText(h.Value))
            };
            if (h.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(h.Description)));
            if (h.InValidityRange.HasValue)
                entries.Add(new(CBORValue.FromText("inValidityRange"), CBORValue.FromBoolean(h.InValidityRange.Value)));
            if (h.Traceable.HasValue)
                entries.Add(new(CBORValue.FromText("traceable"), CBORValue.FromBoolean(h.Traceable.Value)));
            if (h.LinkedReport is not null)
                entries.Add(new(CBORValue.FromText("linkedReport"), EncodeHash(h.LinkedReport)));
            AddReferences(entries, h.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCHash DecodeHash(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCHash(
                Referral:        DecodeDccText(RequireField(map, "referral", fieldName), $"{fieldName}.referral"),
                ReferralId:      RequireText(map, "referralID", fieldName),
                Procedure:       RequireText(map, "procedure",  fieldName),
                Value:           RequireText(map, "value",      fieldName),
                Description:     map.TryGetValue("description",  out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description") : null,
                InValidityRange: OptionalBool(map, "inValidityRange", fieldName),
                Traceable:       OptionalBool(map, "traceable",       fieldName),
                LinkedReport:    map.TryGetValue("linkedReport", out var lrVal) ? DecodeHash(lrVal, $"{fieldName}.linkedReport")      : null,
                References:      ReadReferences(map));
        }

        private static CBORValue EncodeRefList(DCCRefList rl)
        {
            var refsArray = rl.TargetRefIds.Select(r => String.IsNullOrWhiteSpace(r) ? CBORValue.Null : CBORValue.FromText(r.Trim()));
            var entries   = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("refs"), CBORValue.FromArray(refsArray))
            };
            if (rl.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(rl.Name)));
            if (rl.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(rl.Description)));
            if (!String.IsNullOrWhiteSpace(rl.Id))
                AddText(entries, "id", rl.Id);
            if (rl.RefTypes.Count > 0)
                AddTextArray(entries, "refType", rl.RefTypes);
            if (rl.Index.HasValue)
                entries.Add(new(CBORValue.FromText("index"), CBORValue.FromInt64(rl.Index.Value)));
            return CBORValue.FromMap(entries);
        }

        private static DCCRefList DecodeRefList(CBORValue val, String fieldName)
        {
            var map     = IndexMap(val, fieldName);
            var refsVal = RequireField(map, "refs", fieldName);
            if (refsVal.Kind != CBORValueKind.Array || refsVal.Count == 0)
                throw new FormatException($"Expected non-empty refs array at '{fieldName}'.");

            var arr  = refsVal.AsArray();
            var refs = new String?[arr.Count];
            for (var i = 0; i < arr.Count; i++)
                refs[i] = arr[i].Kind == CBORValueKind.Null ? null : arr[i].AsText();

            var name = map.TryGetValue("name",        out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")            : null;
            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;
            return new DCCRefList(refs, name, desc, OptionalText(map, "id"), OptionalTextArray(map, "refType"), OptionalNonNegativeInt32(map, "index", fieldName));
        }

        private static CBORValue EncodeQuantityValue(DCCQuantityValue qv)
        {
            if (qv.NoQuantity is not null)
                return CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("noQuantity")), new(CBORValue.FromText("content"), EncodeRichContent(qv.NoQuantity))]);

            if (qv.CharsXmlList is not null)
                return CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("charsXMLList")), new(CBORValue.FromText("values"), CBORValue.FromArray(qv.CharsXmlList.Select(CBORValue.FromText)))]);

            return EncodeDsiQuantity(qv.DSIQuantityValue!);
        }

        private static DCCQuantityValue DecodeQuantityValue(CBORValue val, String fieldName)
        {
            if (val.HasTag(CBORTag.MetrologicalValue))
                return DCCQuantityValue.FromDSI(DecodeDsiQuantity(val, fieldName));

            var map = IndexMap(val, fieldName);
            if (map.TryGetValue("kind", out var kindVal))
            {
                var kind = kindVal.AsText();
                return kind switch
                {
                    "noQuantity"   => DCCQuantityValue.FromNoQuantity(DecodeRichContent(RequireField(map, "content", fieldName), $"{fieldName}.content")),
                    "charsXMLList" => DCCQuantityValue.FromCharsXmlList(RequireTextArrayAllowEmpty(map, "values", fieldName)),
                    _              => throw new FormatException($"Unsupported DccQuantityValue kind '{kind}' at '{fieldName}'.")
                };
            }

            return DCCQuantityValue.FromDSI(DecodeDsiQuantity(val, fieldName));
        }

        private static CBORValue EncodePrimitiveQuantity(DCCPrimitiveQuantity pq)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("value"), EncodeQuantityValue(pq.Value))
            };
            if (pq.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(pq.Name)));
            if (pq.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(pq.Description)));
            if (pq.Index.HasValue)
                entries.Add(new(CBORValue.FromText("index"), CBORValue.FromInt64(pq.Index.Value)));
            AddReferences(entries, pq.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCPrimitiveQuantity DecodePrimitiveQuantity(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var qVal = DecodeQuantityValue(RequireField(map, "value", fieldName), $"{fieldName}.value");
            var name = map.TryGetValue("name",        out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")            : null;
            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;
            return new DCCPrimitiveQuantity(qVal, name, desc, ReadReferences(map), OptionalNonNegativeInt32(map, "index", fieldName));
        }

        private static CBORValue EncodeFormulaVariable(DCCFormulaVariable v)
        {
            CBORValue domainVal = v.Unit is not null
                ? CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("unit")), new(CBORValue.FromText("unit"), CBORValue.FromText(v.Unit.Text))])
                : CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("domain")), new(CBORValue.FromText("quantities"), EncodeAttributedList(v.Domain!, v.DomainReferences, EncodePrimitiveQuantity))]);

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("domain"), domainVal)
            };
            if (v.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(v.Name)));
            if (v.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(v.Description)));
            if (v.InputQuantityRefList is not null)
                entries.Add(new(CBORValue.FromText("inputQuantityRefList"), EncodeRefList(v.InputQuantityRefList)));
            AddReferences(entries, v.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCFormulaVariable DecodeFormulaVariable(CBORValue val, String fieldName)
        {
            var map       = IndexMap(val, fieldName);
            var name      = map.TryGetValue("name",        out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")            : null;
            var desc      = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;
            var inputRefs = map.TryGetValue("inputQuantityRefList", out var rVal) ? DecodeRefList(rVal, $"{fieldName}.inputQuantityRefList") : null;
            var refs      = ReadReferences(map);

            var domMap  = IndexMap(RequireField(map, "domain", fieldName), $"{fieldName}.domain");
            var domKind = RequireText(domMap, "kind", $"{fieldName}.domain");
            if (domKind == "unit")
                return DCCFormulaVariable.FromUnit(new DSIUnit(RequireText(domMap, "unit", $"{fieldName}.domain")), name, desc, inputRefs, refs);

            if (domKind == "domain")
            {
                var (quantities, domRefs) = DecodeAttributedList(RequireField(domMap, "quantities", $"{fieldName}.domain"), $"{fieldName}.domain.quantities", v => DecodePrimitiveQuantity(v, $"{fieldName}.domain.quantities"));
                return DCCFormulaVariable.FromDomain(quantities, name, desc, inputRefs, refs, domRefs);
            }

            throw new FormatException($"Invalid DccVariable domain kind '{domKind}' at '{fieldName}'.");
        }

        private static CBORValue EncodeFormula(DCCFormula fm)
        {
            CBORValue exprVal = fm.Latex is not null
                ? CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("latex")), new(CBORValue.FromText("latex"), CBORValue.FromText(fm.Latex))])
                : CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("mathml")), new(CBORValue.FromText("mathml"), EncodeCustomXml(fm.MathML!))]);

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("expression"), exprVal)
            };

            if (fm.Parameters is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("parameters"), EncodeAttributedList(fm.Parameters, fm.ParametersReferences, EncodePrimitiveQuantity)));
            if (fm.Variables is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("variables"), CBORValue.FromArray(fm.Variables.Select(EncodeFormulaVariable))));

            if (fm.CodomainUnit is not null)
                entries.Add(new(CBORValue.FromText("codomain"), CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("unit")), new(CBORValue.FromText("unit"), CBORValue.FromText(fm.CodomainUnit.Text))])));
            else if (fm.Codomain is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("codomain"), CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("codomain")), new(CBORValue.FromText("quantities"), EncodeAttributedList(fm.Codomain, fm.CodomainReferences, EncodePrimitiveQuantity))])));

            AddReferences(entries, fm.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCFormula DecodeFormula(CBORValue val, String fieldName)
        {
            var map      = IndexMap(val, fieldName);
            var exprMap  = IndexMap(RequireField(map, "expression", fieldName), $"{fieldName}.expression");
            var exprKind = RequireText(exprMap, "kind", $"{fieldName}.expression");

            List<DCCPrimitiveQuantity>? parameters = null;
            DCCReferenceAttributes?     paramsRefs = null;
            if (map.TryGetValue("parameters", out var pVal))
                (parameters, paramsRefs) = DecodeAttributedList(pVal, $"{fieldName}.parameters", v => DecodePrimitiveQuantity(v, $"{fieldName}.parameters"));

            var variables = map.TryGetValue("variables", out var vVal)
                                ? DecodeArray(vVal, $"{fieldName}.variables", DecodeFormulaVariable)
                                : null;

            DSIUnit?                    codomainUnit = null;
            List<DCCPrimitiveQuantity>? codomain     = null;
            DCCReferenceAttributes?     codomainRefs = null;
            if (map.TryGetValue("codomain", out var cVal))
            {
                var cMap  = IndexMap(cVal, $"{fieldName}.codomain");
                var cKind = RequireText(cMap, "kind", $"{fieldName}.codomain");
                if (cKind == "unit")
                    codomainUnit = new DSIUnit(RequireText(cMap, "unit", $"{fieldName}.codomain"));
                else if (cKind == "codomain")
                    (codomain, codomainRefs) = DecodeAttributedList(RequireField(cMap, "quantities", $"{fieldName}.codomain"), $"{fieldName}.codomain.quantities", v => DecodePrimitiveQuantity(v, $"{fieldName}.codomain.quantities"));
                else
                    throw new FormatException($"Invalid formula codomain kind '{cKind}' at '{fieldName}'.");
            }

            var refs = ReadReferences(map);
            return exprKind switch
            {
                "latex"  => DCCFormula.FromLatex(RequireText(exprMap, "latex", $"{fieldName}.expression"), parameters, variables, codomainUnit, codomain, refs, paramsRefs, codomainRefs),
                "mathml" => DCCFormula.FromMathML(DecodeCustomXml(RequireField(exprMap, "mathml", $"{fieldName}.expression"), $"{fieldName}.expression.mathml"), parameters, variables, codomainUnit, codomain, refs, paramsRefs, codomainRefs),
                _        => throw new FormatException($"Invalid formula expression kind '{exprKind}' at '{fieldName}'.")
            };
        }

        private static CBORValue EncodeAdministrativeData(DCCAdministrativeData admin)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(8)
            {
                new(CBORValue.FromText("dccSoftware"),           CBORValue.FromArray(admin.DccSoftware.Select(EncodeSoftware))),
                new(CBORValue.FromText("coreData"),              EncodeCoreData(admin.CoreData)),
                new(CBORValue.FromText("items"),                 EncodeItemList(admin.Items)),
                new(CBORValue.FromText("calibrationLaboratory"), EncodeCalibrationLaboratory(admin.CalibrationLaboratory)),
                new(CBORValue.FromText("respPersons"),           CBORValue.FromArray(admin.ResponsiblePersons.Select(EncodeResponsiblePerson))),
                new(CBORValue.FromText("customer"),              EncodeContact(admin.Customer))
            };

            if (admin.RefTypeDefinitions is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("refTypeDefinitions"), CBORValue.FromArray(admin.RefTypeDefinitions.Select(EncodeRefTypeDefinition))));
            if (admin.Statements is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("statements"), CBORValue.FromArray(admin.Statements.Select(EncodeStatementMetaData))));

            return CBORValue.FromMap(entries);
        }

        private static DCCAdministrativeData DecodeAdministrativeData(CBORValue val)
        {
            var map     = IndexMap(val, "administrativeData");
            var sw      = DecodeArray(RequireField(map, "dccSoftware", "administrativeData"), "administrativeData.dccSoftware", DecodeSoftware);
            var refDefs = map.TryGetValue("refTypeDefinitions", out var rdVal) ? DecodeArray(rdVal, "administrativeData.refTypeDefinitions", DecodeRefTypeDefinition) : null;
            var core    = DecodeCoreData(RequireField(map, "coreData", "administrativeData"));
            var items   = DecodeItemList(RequireField(map, "items", "administrativeData"), "administrativeData.items");
            var lab     = DecodeCalibrationLaboratory(RequireField(map, "calibrationLaboratory", "administrativeData"));
            var resps   = DecodeArray(RequireField(map, "respPersons", "administrativeData"), "administrativeData.respPersons", DecodeResponsiblePerson);
            var cust    = DecodeContact(RequireField(map, "customer", "administrativeData"), "administrativeData.customer");
            var stmts   = map.TryGetValue("statements", out var stVal) ? DecodeArray(stVal, "administrativeData.statements", DecodeStatementMetaData) : null;

            return new DCCAdministrativeData(sw, core, items, lab, resps, cust, refDefs, stmts);
        }

        private static CBORValue EncodeRefTypeDefinition(DCCRefTypeDefinition rd)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(8)
            {
                new(CBORValue.FromText("name"),      EncodeDccText(rd.Name)),
                new(CBORValue.FromText("namespace"), CBORValue.FromText(rd.Namespace)),
                new(CBORValue.FromText("link"),      CBORValue.FromText(rd.Link.OriginalString))
            };
            if (rd.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(rd.Description)));
            if (!String.IsNullOrWhiteSpace(rd.Release))
                AddText(entries, "release", rd.Release);
            if (!String.IsNullOrWhiteSpace(rd.HashValue))
                AddText(entries, "value", rd.HashValue);
            if (!String.IsNullOrWhiteSpace(rd.Procedure))
                AddText(entries, "procedure", rd.Procedure);
            if (rd.RefTypes is { Count: > 0 })
                AddTextArray(entries, "refType", rd.RefTypes);
            return CBORValue.FromMap(entries);
        }

        private static DCCRefTypeDefinition DecodeRefTypeDefinition(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCRefTypeDefinition(
                Name:        DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                Namespace:   RequireText(map, "namespace", fieldName),
                Link:        RequireUri(map, "link", fieldName),
                Description: map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null,
                Release:     OptionalText(map, "release"),
                HashValue:   OptionalText(map, "value"),
                Procedure:   OptionalText(map, "procedure"),
                RefTypes:    OptionalTextArray(map, "refType"));
        }

        private static CBORValue EncodeCoreData(DCCCoreData core)
        {
            var perfLocEntries = new List<KeyValuePair<CBORValue, CBORValue>>(4)
            {
                new(CBORValue.FromText("value"), CBORValue.FromText(DCCEnumFormatting.ToXml(core.PerformanceLocation.Kind)))
            };
            AddReferences(perfLocEntries, core.PerformanceLocation.References);

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(12)
            {
                new(CBORValue.FromText("countryCodeISO3166_1"),      CBORValue.FromText(core.CountryCode.Value)),
                new(CBORValue.FromText("usedLangCodeISO639_1"),      CBORValue.FromArray(core.UsedLanguages.Select(l => CBORValue.FromText(l.Value)))),
                new(CBORValue.FromText("mandatoryLangCodeISO639_1"), CBORValue.FromArray(core.MandatoryLanguages.Select(l => CBORValue.FromText(l.Value)))),
                new(CBORValue.FromText("uniqueIdentifier"),          CBORValue.FromText(core.UniqueIdentifier)),
                new(CBORValue.FromText("beginPerformanceDate"),      CBORValue.FromText(DCCCoreData.FormatDate(core.BeginPerformanceDate))),
                new(CBORValue.FromText("endPerformanceDate"),        CBORValue.FromText(DCCCoreData.FormatDate(core.EndPerformanceDate))),
                new(CBORValue.FromText("performanceLocation"),       CBORValue.FromMap(perfLocEntries))
            };

            if (core.Identifications is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("identifications"), CBORValue.FromArray(core.Identifications.Select(EncodeIdentification))));
            if (core.ReceiptDate.HasValue)
                AddText(entries, "receiptDate", DCCCoreData.FormatDate(core.ReceiptDate.Value));
            if (core.IssueDate.HasValue)
                AddText(entries, "issueDate", DCCCoreData.FormatDate(core.IssueDate.Value));
            if (core.ReportAmendedSubstituted is { } ras)
            {
                var rasEntries = new List<KeyValuePair<CBORValue, CBORValue>>(5)
                {
                    new(CBORValue.FromText("typeOfChange"),             CBORValue.FromText(DCCEnumFormatting.ToXml(ras.TypeOfChange))),
                    new(CBORValue.FromText("replacedUniqueIdentifier"), CBORValue.FromText(ras.ReplacedUniqueIdentifier))
                };
                AddReferences(rasEntries, ras.References);
                entries.Add(new(CBORValue.FromText("reportAmendedSubstituted"), CBORValue.FromMap(rasEntries)));
            }
            if (core.PreviousReport is not null)
                entries.Add(new(CBORValue.FromText("previousReport"), EncodeHash(core.PreviousReport)));

            return CBORValue.FromMap(entries);
        }

        private static DCCCoreData DecodeCoreData(CBORValue val)
        {
            const String path = "coreData";
            var map           = IndexMap(val, path);
            var cc            = new ISO3166CountryCode(RequireText(map, "countryCodeISO3166_1", path));
            var usedLangs     = RequireTextArray(map, "usedLangCodeISO639_1",      path).Select(l => new ISO639LanguageCode(l));
            var mandLangs     = RequireTextArray(map, "mandatoryLangCodeISO639_1", path).Select(l => new ISO639LanguageCode(l));
            var uid           = RequireText(map, "uniqueIdentifier", path);
            var beginDate     = RequireDateOnly(map, "beginPerformanceDate", path);
            var endDate       = RequireDateOnly(map, "endPerformanceDate",   path);

            var perfLocMap = IndexMap(RequireField(map, "performanceLocation", path), "coreData.performanceLocation");
            var perfLocTxt = RequireText(perfLocMap, "value", "coreData.performanceLocation");
            if (!DCCEnumFormatting.TryParsePerformanceLocation(perfLocTxt, out var perfKind))
                throw new FormatException($"Invalid performanceLocation '{perfLocTxt}'.");
            var perfLoc = new DCCPerformanceLocation(perfKind, ReadReferences(perfLocMap));

            var ids     = map.TryGetValue("identifications", out var idVal) ? DecodeArray(idVal, "coreData.identifications", DecodeIdentification) : null;
            var receipt = OptionalDateOnly(map, "receiptDate", path);
            var issue   = OptionalDateOnly(map, "issueDate",   path);

            DCCReportAmendedSubstituted? amended = null;
            if (map.TryGetValue("reportAmendedSubstituted", out var rasVal))
            {
                var rasMap = IndexMap(rasVal, "coreData.reportAmendedSubstituted");
                var tocTxt = RequireText(rasMap, "typeOfChange", "coreData.reportAmendedSubstituted");
                if (!DCCEnumFormatting.TryParseAmendmentKind(tocTxt, out var tocKind))
                    throw new FormatException($"Invalid typeOfChange '{tocTxt}'.");
                amended = new DCCReportAmendedSubstituted(tocKind, RequireText(rasMap, "replacedUniqueIdentifier", "coreData.reportAmendedSubstituted"), ReadReferences(rasMap));
            }

            var prev = map.TryGetValue("previousReport", out var prVal) ? DecodeHash(prVal, "coreData.previousReport") : null;
            return new DCCCoreData(cc, usedLangs, mandLangs, uid, beginDate, endDate, perfLoc, ids, receipt, issue, amended, prev);
        }

        private static CBORValue EncodeInstrumentQuantity(DCCInstrumentQuantity iq)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(8)
            {
                new(CBORValue.FromText("value"), EncodeQuantityValue(iq.Value))
            };
            if (iq.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(iq.Name)));
            if (iq.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(iq.Description)));
            if (iq.MetaDataList is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("metaDataList"), CBORValue.FromArray(iq.MetaDataList.Select(EncodeStatementMetaData))));
            if (iq.Index.HasValue)
                entries.Add(new(CBORValue.FromText("index"), CBORValue.FromInt64(iq.Index.Value)));
            AddReferences(entries, iq.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCInstrumentQuantity DecodeInstrumentQuantity(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var qVal = DecodeQuantityValue(RequireField(map, "value", fieldName), $"{fieldName}.value");
            var name = map.TryGetValue("name",         out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")                                  : null;
            var desc = map.TryGetValue("description",  out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description")                       : null;
            var meta = map.TryGetValue("metaDataList", out var mVal) ? DecodeArray(mVal, $"{fieldName}.metaDataList", DecodeStatementMetaData)   : null;
            return new DCCInstrumentQuantity(qVal, name, desc, meta, ReadReferences(map), OptionalNonNegativeInt32(map, "index", fieldName));
        }

        private static CBORValue EncodeItemList(DCCItemList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(9)
            {
                new(CBORValue.FromText("items"), CBORValue.FromArray(list.Items.Select(EncodeItem)))
            };
            if (list.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(list.Name)));
            if (list.EquipmentClasses is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("equipmentClasses"), CBORValue.FromArray(list.EquipmentClasses.Select(EncodeEquipmentClass))));
            if (list.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(list.Description)));
            if (list.Owner is not null)
                entries.Add(new(CBORValue.FromText("owner"), EncodeContact(list.Owner)));
            if (list.Manufacturer is not null)
                entries.Add(new(CBORValue.FromText("manufacturer"), EncodeContactNotStrict(list.Manufacturer)));
            if (list.Identifications is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("identifications"), CBORValue.FromArray(list.Identifications.Select(EncodeIdentification))));
            if (!String.IsNullOrWhiteSpace(list.Id))
                AddText(entries, "id", list.Id);
            if (list.RefIds.Count > 0)
                AddTextArray(entries, "refId", list.RefIds);
            return CBORValue.FromMap(entries);
        }

        private static DCCItemList DecodeItemList(CBORValue val, String fieldName)
        {
            var map   = IndexMap(val, fieldName);
            var items = DecodeArray(RequireField(map, "items", fieldName), $"{fieldName}.items", DecodeItem);
            return new DCCItemList(
                items:            items,
                name:             map.TryGetValue("name",             out var nVal)  ? DecodeDccText(nVal, $"{fieldName}.name")                                : null,
                equipmentClasses: map.TryGetValue("equipmentClasses", out var ecVal) ? DecodeArray(ecVal, $"{fieldName}.equipmentClasses", DecodeEquipmentClass): null,
                description:      map.TryGetValue("description",      out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description")                      : null,
                owner:            map.TryGetValue("owner",            out var oVal)  ? DecodeContact(oVal, $"{fieldName}.owner")                                : null,
                manufacturer:     map.TryGetValue("manufacturer",     out var mVal)  ? DecodeContactNotStrict(mVal, $"{fieldName}.manufacturer")                : null,
                identifications:  map.TryGetValue("identifications",  out var idVal) ? DecodeArray(idVal, $"{fieldName}.identifications", DecodeIdentification) : null,
                id:               OptionalText(map, "id"),
                refIds:           OptionalTextArray(map, "refId"));
        }

        private static CBORValue EncodeItem(DCCItem item)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(13)
            {
                new(CBORValue.FromText("name"),            EncodeDccText(item.Name)),
                new(CBORValue.FromText("identifications"), CBORValue.FromArray(item.Identifications.Select(EncodeIdentification)))
            };
            if (item.EquipmentClasses is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("equipmentClasses"), CBORValue.FromArray(item.EquipmentClasses.Select(EncodeEquipmentClass))));
            if (item.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(item.Description)));
            if (item.Owner is not null)
                entries.Add(new(CBORValue.FromText("owner"), EncodeContact(item.Owner)));
            if (item.InstalledSoftwares is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("installedSoftwares"), CBORValue.FromArray(item.InstalledSoftwares.Select(EncodeSoftware))));
            if (item.Manufacturer is not null)
                entries.Add(new(CBORValue.FromText("manufacturer"), EncodeContactNotStrict(item.Manufacturer)));
            if (!String.IsNullOrWhiteSpace(item.Model))
                AddText(entries, "model", item.Model);
            if (item.ItemQuantities is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("itemQuantities"), CBORValue.FromArray(item.ItemQuantities.Select(EncodeInstrumentQuantity))));
            if (item.SubItems is not null)
                entries.Add(new(CBORValue.FromText("subItems"), EncodeItemList(item.SubItems)));
            AddReferences(entries, item.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCItem DecodeItem(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCItem(
                name:               DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                identifications:    DecodeArray(RequireField(map, "identifications", fieldName), $"{fieldName}.identifications", DecodeIdentification),
                equipmentClasses:   map.TryGetValue("equipmentClasses",   out var ecVal) ? DecodeArray(ecVal, $"{fieldName}.equipmentClasses", DecodeEquipmentClass)     : null,
                description:        map.TryGetValue("description",        out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description")                           : null,
                owner:              map.TryGetValue("owner",              out var oVal)  ? DecodeContact(oVal, $"{fieldName}.owner")                                     : null,
                installedSoftwares: map.TryGetValue("installedSoftwares", out var swVal) ? DecodeArray(swVal, $"{fieldName}.installedSoftwares", DecodeSoftware)         : null,
                manufacturer:       map.TryGetValue("manufacturer",       out var mVal)  ? DecodeContactNotStrict(mVal, $"{fieldName}.manufacturer")                     : null,
                model:              OptionalText(map, "model"),
                itemQuantities:     map.TryGetValue("itemQuantities",     out var iqVal) ? DecodeArray(iqVal, $"{fieldName}.itemQuantities", DecodeInstrumentQuantity)   : null,
                subItems:           map.TryGetValue("subItems",           out var subVal)? DecodeItemList(subVal, $"{fieldName}.subItems")                               : null,
                references:         ReadReferences(map));
        }

        private static CBORValue EncodeCalibrationLaboratory(DCCCalibrationLaboratory lab)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(5)
            {
                new(CBORValue.FromText("contact"), EncodeContact(lab.Contact))
            };
            if (!String.IsNullOrWhiteSpace(lab.CalibrationLaboratoryCode))
                AddText(entries, "calibrationLaboratoryCode", lab.CalibrationLaboratoryCode);
            if (lab.CryptElectronicSeal.HasValue)
                entries.Add(new(CBORValue.FromText("cryptElectronicSeal"), CBORValue.FromBoolean(lab.CryptElectronicSeal.Value)));
            if (lab.CryptElectronicSignature.HasValue)
                entries.Add(new(CBORValue.FromText("cryptElectronicSignature"), CBORValue.FromBoolean(lab.CryptElectronicSignature.Value)));
            if (lab.CryptElectronicTimeStamp.HasValue)
                entries.Add(new(CBORValue.FromText("cryptElectronicTimeStamp"), CBORValue.FromBoolean(lab.CryptElectronicTimeStamp.Value)));
            return CBORValue.FromMap(entries);
        }

        private static DCCCalibrationLaboratory DecodeCalibrationLaboratory(CBORValue val)
        {
            const String path = "calibrationLaboratory";
            var map           = IndexMap(val, path);
            return new DCCCalibrationLaboratory(
                Contact:                   DecodeContact(RequireField(map, "contact", path), "calibrationLaboratory.contact"),
                CalibrationLaboratoryCode: OptionalText(map, "calibrationLaboratoryCode"),
                CryptElectronicSeal:       OptionalBool(map, "cryptElectronicSeal",      path),
                CryptElectronicSignature:  OptionalBool(map, "cryptElectronicSignature", path),
                CryptElectronicTimeStamp:  OptionalBool(map, "cryptElectronicTimeStamp", path));
        }

        private static CBORValue EncodeResponsiblePerson(DCCResponsiblePerson rp)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(10)
            {
                new(CBORValue.FromText("person"), EncodeContactNotStrict(rp.Person))
            };
            if (rp.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(rp.Description)));
            if (!String.IsNullOrWhiteSpace(rp.Role))
                AddText(entries, "role", rp.Role);
            if (rp.MainSigner.HasValue)
                entries.Add(new(CBORValue.FromText("mainSigner"), CBORValue.FromBoolean(rp.MainSigner.Value)));
            if (rp.CryptElectronicSeal.HasValue)
                entries.Add(new(CBORValue.FromText("cryptElectronicSeal"), CBORValue.FromBoolean(rp.CryptElectronicSeal.Value)));
            if (rp.CryptElectronicSignature.HasValue)
                entries.Add(new(CBORValue.FromText("cryptElectronicSignature"), CBORValue.FromBoolean(rp.CryptElectronicSignature.Value)));
            if (rp.CryptElectronicTimeStamp.HasValue)
                entries.Add(new(CBORValue.FromText("cryptElectronicTimeStamp"), CBORValue.FromBoolean(rp.CryptElectronicTimeStamp.Value)));
            AddReferences(entries, rp.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCResponsiblePerson DecodeResponsiblePerson(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCResponsiblePerson(
                Person:                   DecodeContactNotStrict(RequireField(map, "person", fieldName), $"{fieldName}.person"),
                Description:              map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null,
                Role:                     OptionalText(map, "role"),
                MainSigner:               OptionalBool(map, "mainSigner",               fieldName),
                CryptElectronicSeal:      OptionalBool(map, "cryptElectronicSeal",      fieldName),
                CryptElectronicSignature: OptionalBool(map, "cryptElectronicSignature", fieldName),
                CryptElectronicTimeStamp: OptionalBool(map, "cryptElectronicTimeStamp", fieldName),
                References:               ReadReferences(map));
        }

        private static CBORValue EncodeStatementMetaData(DCCStatementMetaData st)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(23);
            if (st.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(st.Name)));
            if (st.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(st.Description)));
            if (st.CountryCodes is { Count: > 0 })
                AddTextArray(entries, "countryCodesISO3166", st.CountryCodes.Select(c => c.Value));
            if (!String.IsNullOrWhiteSpace(st.Convention))
                AddText(entries, "convention", st.Convention);
            if (st.Traceable.HasValue)
                entries.Add(new(CBORValue.FromText("traceable"), CBORValue.FromBoolean(st.Traceable.Value)));
            if (st.Norms is { Count: > 0 })
                AddTextArray(entries, "norms", st.Norms);
            if (st.ReferenceTexts is { Count: > 0 })
                AddTextArray(entries, "references", st.ReferenceTexts);
            if (st.Links is { Count: > 0 })
                AddTextArray(entries, "links", st.Links.Select(l => l.OriginalString));
            if (st.Declaration is not null)
                entries.Add(new(CBORValue.FromText("declaration"), EncodeRichContent(st.Declaration)));
            if (st.Valid.HasValue)
                entries.Add(new(CBORValue.FromText("valid"), CBORValue.FromBoolean(st.Valid.Value)));
            else if (st.ValidXmlList is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("validXMLList"), CBORValue.FromArray(st.ValidXmlList.Select(CBORValue.FromBoolean))));
            if (st.Date.HasValue)
                AddText(entries, "date", DCCCoreData.FormatDate(st.Date.Value));
            if (!String.IsNullOrWhiteSpace(st.Period))
                AddText(entries, "period", st.Period);
            if (st.RespAuthority is not null)
                entries.Add(new(CBORValue.FromText("respAuthority"), EncodeContact(st.RespAuthority)));
            if (st.Conformity.HasValue)
                AddText(entries, "conformity", DCCEnumFormatting.ToXml(st.Conformity.Value));
            else if (st.ConformityXmlList is { Count: > 0 })
                AddTextArray(entries, "conformityXMLList", st.ConformityXmlList.Select(DCCEnumFormatting.ToXml));
            if (st.Data is not null)
                entries.Add(new(CBORValue.FromText("data"), EncodeDataBlock(st.Data)));
            if (!String.IsNullOrWhiteSpace(st.NonSIDefinition))
                AddText(entries, "nonSIDefinition", st.NonSIDefinition);
            if (!String.IsNullOrWhiteSpace(st.NonSIUnit))
                AddText(entries, "nonSIUnit", st.NonSIUnit);
            if (st.Location is not null)
                entries.Add(new(CBORValue.FromText("location"), EncodeLocation(st.Location)));
            AddReferences(entries, st.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCStatementMetaData DecodeStatementMetaData(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);

            DCCConformityStatus? conf = null;
            if (OptionalText(map, "conformity") is { } confTxt)
            {
                if (!DCCEnumFormatting.TryParseConformityStatus(confTxt, out var parsedConf))
                    throw new FormatException($"Invalid conformity status '{confTxt}' at '{fieldName}'.");
                conf = parsedConf;
            }

            DCCConformityStatus[]? confList = null;
            if (OptionalTextArray(map, "conformityXMLList") is { } confTokens)
            {
                confList = new DCCConformityStatus[confTokens.Length];
                for (var i = 0; i < confTokens.Length; i++)
                {
                    if (!DCCEnumFormatting.TryParseConformityStatus(confTokens[i], out confList[i]))
                        throw new FormatException($"Invalid conformity status '{confTokens[i]}' at '{fieldName}.conformityXMLList'.");
                }
            }

            return new DCCStatementMetaData(
                Name:              map.TryGetValue("name",          out var nVal)   ? DecodeDccText(nVal, $"{fieldName}.name")             : null,
                Description:       map.TryGetValue("description",   out var dVal)   ? DecodeRichContent(dVal, $"{fieldName}.description")  : null,
                CountryCodes:      OptionalTextArray(map, "countryCodesISO3166")?.Select(c => new ISO3166CountryCode(c)).ToArray(),
                Convention:        OptionalText(map, "convention"),
                Traceable:         OptionalBool(map, "traceable", fieldName),
                Norms:             OptionalTextArray(map, "norms"),
                ReferenceTexts:    OptionalTextArray(map, "references"),
                Links:             OptionalUriArray(map, "links", fieldName),
                Declaration:       map.TryGetValue("declaration",   out var decVal) ? DecodeRichContent(decVal, $"{fieldName}.declaration"): null,
                Valid:             OptionalBool(map, "valid", fieldName),
                ValidXmlList:      map.TryGetValue("validXMLList",  out var vlVal)  ? DecodeArray(vlVal, $"{fieldName}.validXMLList", (v, _) => v.AsBoolean()) : null,
                Date:              OptionalDateOnly(map, "date", fieldName),
                Period:            OptionalText(map, "period"),
                RespAuthority:     map.TryGetValue("respAuthority", out var raVal)  ? DecodeContact(raVal, $"{fieldName}.respAuthority")   : null,
                Conformity:        conf,
                ConformityXmlList: confList,
                Data:              map.TryGetValue("data",          out var dtVal)  ? DecodeDataBlock(dtVal, $"{fieldName}.data")          : null,
                NonSIDefinition:   OptionalText(map, "nonSIDefinition"),
                NonSIUnit:         OptionalText(map, "nonSIUnit"),
                Location:          map.TryGetValue("location",      out var locVal) ? DecodeLocation(locVal, $"{fieldName}.location")      : null,
                References:        ReadReferences(map));
        }

        private static CBORValue EncodeInformationSource(DCCInformationSource src)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("reference"), CBORValue.FromText(src.Reference))
            };
            if (!String.IsNullOrWhiteSpace(src.ReferenceId))
                AddText(entries, "referenceID", src.ReferenceId);
            if (src.Link is not null)
                AddText(entries, "link", src.Link.OriginalString);
            AddReferences(entries, src.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCInformationSource DecodeInformationSource(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCInformationSource(
                RequireText(map, "reference", fieldName),
                OptionalText(map, "referenceID"),
                OptionalUri(map, "link", fieldName),
                ReadReferences(map));
        }

        private static CBORValue EncodeMeasurandSpecification(DCCMeasurandSpecification ms)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("name"), EncodeDccText(ms.Name))
            };
            if (ms.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(ms.Description)));
            if (ms.InformationSources is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("informationSources"), EncodeAttributedList(ms.InformationSources, ms.InformationSourcesReferences, EncodeInformationSource)));
            AddReferences(entries, ms.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCMeasurandSpecification DecodeMeasurandSpecification(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var name = DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name");
            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;

            List<DCCInformationSource>? srcs    = null;
            DCCReferenceAttributes?     srcRefs = null;
            if (map.TryGetValue("informationSources", out var sVal))
                (srcs, srcRefs) = DecodeAttributedList(sVal, $"{fieldName}.informationSources", v => DecodeInformationSource(v, $"{fieldName}.informationSources"));

            return new DCCMeasurandSpecification(name, desc, srcs, ReadReferences(map), srcRefs);
        }

        private static CBORValue EncodeMeasurand(DCCMeasurand m)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("name"), EncodeDccText(m.Name))
            };
            if (m.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(m.Description)));
            if (m.InformationSources is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("informationSources"), EncodeAttributedList(m.InformationSources, m.InformationSourcesReferences, EncodeInformationSource)));
            if (m.MeasurandSpecifications is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("measurandSpecifications"), EncodeAttributedList(m.MeasurandSpecifications, m.MeasurandSpecificationsReferences, EncodeMeasurandSpecification)));
            AddReferences(entries, m.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCMeasurand DecodeMeasurand(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var name = DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name");
            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;

            List<DCCInformationSource>? srcs    = null;
            DCCReferenceAttributes?     srcRefs = null;
            if (map.TryGetValue("informationSources", out var sVal))
                (srcs, srcRefs) = DecodeAttributedList(sVal, $"{fieldName}.informationSources", v => DecodeInformationSource(v, $"{fieldName}.informationSources"));

            List<DCCMeasurandSpecification>? specs    = null;
            DCCReferenceAttributes?          specRefs = null;
            if (map.TryGetValue("measurandSpecifications", out var msVal))
                (specs, specRefs) = DecodeAttributedList(msVal, $"{fieldName}.measurandSpecifications", v => DecodeMeasurandSpecification(v, $"{fieldName}.measurandSpecifications"));

            return new DCCMeasurand(name, desc, srcs, specs, ReadReferences(map), srcRefs, specRefs);
        }

        private static CBORValue EncodeUsedMethod(DCCUsedMethod um)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(9)
            {
                new(CBORValue.FromText("name"), EncodeDccText(um.Name))
            };
            if (um.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(um.Description)));
            if (um.Norms is { Count: > 0 })
                AddTextArray(entries, "norms", um.Norms);
            if (um.ReferenceTexts is { Count: > 0 })
                AddTextArray(entries, "references", um.ReferenceTexts);
            if (um.Links is { Count: > 0 })
                AddTextArray(entries, "links", um.Links.Select(l => l.OriginalString));
            if (um.UsedMethodQuantities is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("usedMethodQuantities"), CBORValue.FromArray(um.UsedMethodQuantities.Select(EncodePrimitiveQuantity))));
            AddReferences(entries, um.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCUsedMethod DecodeUsedMethod(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCUsedMethod(
                Name:                 DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                Description:          map.TryGetValue("description",          out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description")                            : null,
                Norms:                OptionalTextArray(map, "norms"),
                ReferenceTexts:       OptionalTextArray(map, "references"),
                Links:                OptionalUriArray(map, "links", fieldName),
                UsedMethodQuantities: map.TryGetValue("usedMethodQuantities", out var qVal) ? DecodeArray(qVal, $"{fieldName}.usedMethodQuantities", DecodePrimitiveQuantity) : null,
                References:           ReadReferences(map));
        }

        private static CBORValue EncodeMeasuringEquipment(DCCMeasuringEquipment eq)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(12)
            {
                new(CBORValue.FromText("name"), EncodeDccText(eq.Name))
            };
            if (eq.EquipmentClasses is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("equipmentClasses"), CBORValue.FromArray(eq.EquipmentClasses.Select(EncodeEquipmentClass))));
            if (eq.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(eq.Description)));
            if (eq.Certificate is not null)
                entries.Add(new(CBORValue.FromText("certificate"), EncodeHash(eq.Certificate)));
            if (eq.Manufacturer is not null)
                entries.Add(new(CBORValue.FromText("manufacturer"), EncodeContactNotStrict(eq.Manufacturer)));
            if (!String.IsNullOrWhiteSpace(eq.Model))
                AddText(entries, "model", eq.Model);
            if (eq.Identifications is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("identifications"), CBORValue.FromArray(eq.Identifications.Select(EncodeIdentification))));
            if (eq.MeasuringEquipmentQuantities is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("measuringEquipmentQuantities"), CBORValue.FromArray(eq.MeasuringEquipmentQuantities.Select(EncodeInstrumentQuantity))));
            if (eq.InstalledSoftware is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("installedSoftware"), CBORValue.FromArray(eq.InstalledSoftware.Select(EncodeSoftware))));
            AddReferences(entries, eq.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCMeasuringEquipment DecodeMeasuringEquipment(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCMeasuringEquipment(
                Name:                         DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                EquipmentClasses:             map.TryGetValue("equipmentClasses",             out var ecVal) ? DecodeArray(ecVal, $"{fieldName}.equipmentClasses", DecodeEquipmentClass)               : null,
                Description:                  map.TryGetValue("description",                  out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description")                                     : null,
                Certificate:                  map.TryGetValue("certificate",                  out var cVal)  ? DecodeHash(cVal, $"{fieldName}.certificate")                                            : null,
                Manufacturer:                 map.TryGetValue("manufacturer",                 out var mVal)  ? DecodeContactNotStrict(mVal, $"{fieldName}.manufacturer")                               : null,
                Model:                        OptionalText(map, "model"),
                Identifications:              map.TryGetValue("identifications",              out var idVal) ? DecodeArray(idVal, $"{fieldName}.identifications", DecodeIdentification)                : null,
                MeasuringEquipmentQuantities: map.TryGetValue("measuringEquipmentQuantities", out var qVal)  ? DecodeArray(qVal, $"{fieldName}.measuringEquipmentQuantities", DecodeInstrumentQuantity): null,
                InstalledSoftware:            map.TryGetValue("installedSoftware",            out var swVal) ? DecodeArray(swVal, $"{fieldName}.installedSoftware", DecodeSoftware)                    : null,
                References:                   ReadReferences(map));
        }

        private static CBORValue EncodeMeasuringEquipmentList(DCCMeasuringEquipmentList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("items"), CBORValue.FromArray(list.Equipments.Select(EncodeMeasuringEquipment)))
            };
            if (list.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(list.Name)));
            if (list.EquipmentClasses is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("equipmentClasses"), CBORValue.FromArray(list.EquipmentClasses.Select(EncodeEquipmentClass))));
            if (list.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(list.Description)));
            if (list.Owner is not null)
                entries.Add(new(CBORValue.FromText("owner"), EncodeContact(list.Owner)));
            if (list.Identifications is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("identifications"), CBORValue.FromArray(list.Identifications.Select(EncodeIdentification))));
            return CBORValue.FromMap(entries);
        }

        private static DCCMeasuringEquipmentList DecodeMeasuringEquipmentList(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCMeasuringEquipmentList(
                equipments:       DecodeArray(RequireField(map, "items", fieldName), $"{fieldName}.items", DecodeMeasuringEquipment),
                name:             map.TryGetValue("name",             out var nVal)  ? DecodeDccText(nVal, $"{fieldName}.name")                                 : null,
                equipmentClasses: map.TryGetValue("equipmentClasses", out var ecVal) ? DecodeArray(ecVal, $"{fieldName}.equipmentClasses", DecodeEquipmentClass): null,
                description:      map.TryGetValue("description",      out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description")                      : null,
                owner:            map.TryGetValue("owner",            out var oVal)  ? DecodeContact(oVal, $"{fieldName}.owner")                                : null,
                identifications:  map.TryGetValue("identifications",  out var idVal) ? DecodeArray(idVal, $"{fieldName}.identifications", DecodeIdentification) : null);
        }

        private static CBORValue EncodeInfluenceCondition(DCCInfluenceCondition ic)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(8)
            {
                new(CBORValue.FromText("name"), EncodeDccText(ic.Name))
            };
            if (ic.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(ic.Description)));
            if (ic.Status.HasValue)
                AddText(entries, "status", DCCEnumFormatting.ToXml(ic.Status.Value));
            if (ic.Certificate is not null)
                entries.Add(new(CBORValue.FromText("certificate"), EncodeHash(ic.Certificate)));
            if (ic.Data is not null)
                entries.Add(new(CBORValue.FromText("data"), EncodeDataBlock(ic.Data)));
            AddReferences(entries, ic.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCInfluenceCondition DecodeInfluenceCondition(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);

            DCCItemStatus? status = null;
            if (OptionalText(map, "status") is { } stTxt)
            {
                if (!DCCEnumFormatting.TryParseItemStatus(stTxt, out var parsedSt))
                    throw new FormatException($"Invalid influenceCondition status '{stTxt}' at '{fieldName}'.");
                status = parsedSt;
            }

            return new DCCInfluenceCondition(
                Name:        DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                Data:        map.TryGetValue("data",        out var dtVal) ? DecodeDataBlock(dtVal, $"{fieldName}.data")          : null,
                Description: map.TryGetValue("description", out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description")  : null,
                Status:      status,
                Certificate: map.TryGetValue("certificate", out var cVal)  ? DecodeHash(cVal, $"{fieldName}.certificate")         : null,
                References:  ReadReferences(map));
        }

        private static CBORValue EncodeRelativeUncertainty(DCCRelativeUncertainty rel)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(9)
            {
                new(CBORValue.FromText("mode"),   CBORValue.FromText(rel.IsXmlList ? "xmlList" : "single")),
                new(CBORValue.FromText("values"), CBORValue.FromArray(rel.Values.Select(EncodeDsiDecimal))),
                new(CBORValue.FromText("units"),  CBORValue.FromArray(rel.Units.Select(u => CBORValue.FromText(FormatRelUnit(u)))))
            };
            if (rel.CoverageFactors is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("coverageFactors"), CBORValue.FromArray(rel.CoverageFactors.Select(EncodeDsiDecimal))));
            if (rel.CoverageProbabilities is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("coverageProbabilities"), CBORValue.FromArray(rel.CoverageProbabilities.Select(p => EncodeDsiDouble(p ?? Double.NaN)))));
            if (rel.Distributions is { Count: > 0 })
                AddTextArray(entries, "distributions", rel.Distributions);
            AddReferences(entries, rel.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCRelativeUncertainty DecodeRelativeUncertainty(CBORValue val, String fieldName)
        {
            var map   = IndexMap(val, fieldName);
            var mode  = RequireText(map, "mode", fieldName);
            var vals  = DecodeDecimalArray(RequireField(map, "values", fieldName), $"{fieldName}.values");
            var units = RequireTextArray(map, "units", fieldName).Select(u => ParseRelUnit(u, fieldName)).ToArray();
            var ks    = map.TryGetValue("coverageFactors", out var kVal) ? DecodeDecimalArray(kVal, $"{fieldName}.coverageFactors") : null;

            Double?[]? ps = null;
            if (map.TryGetValue("coverageProbabilities", out var pVal))
            {
                ps = DecodeArray(pVal, $"{fieldName}.coverageProbabilities", (v, p) =>
                {
                    var d = DecodeDsiDouble(v, p);
                    return Double.IsNaN(d) ? (Double?) null : d;
                });
            }

            var dists = OptionalTextArray(map, "distributions");
            var refs  = ReadReferences(map);

            if (mode == "xmlList")
                return DCCRelativeUncertainty.FromXmlList(vals, units, ks, ps, dists, refs);

            if (mode == "single")
            {
                if (vals.Length != 1 || units.Length != 1)
                    throw new FormatException($"Single-mode relativeUncertainty at '{fieldName}' must have 1 value and 1 unit.");

                if (ps is { Length: > 0 } && ps[0] is null)
                {
                    // Preserve explicit single-mode <si:coverageProbability>NaN</si:coverageProbability> via XML roundtrip helper
                    var xmlEl = new XElement(
                        DCCSchema.Namespace + "relativeUncertainty",
                        new XElement(DCCSchema.Namespace + "relativeUncertaintyValue", DSIXmlFormatting.FormatDecimal(vals[0])),
                        new XElement(DCCSchema.SINamespace + "unitRelativeUncertainty", FormatRelUnit(units[0])));
                    if (ks is { Length: > 0 })
                        xmlEl.Add(new XElement(DCCSchema.SINamespace + "coverageFactor", DSIXmlFormatting.FormatDecimal(ks[0])));
                    xmlEl.Add(new XElement(DCCSchema.SINamespace + "coverageProbability", "NaN"));
                    if (dists is { Length: > 0 })
                        xmlEl.Add(new XElement(DCCSchema.SINamespace + "distribution", dists[0]));
                    refs?.WriteTo(xmlEl);
                    if (DCCRelativeUncertainty.TryParse(xmlEl, out var parsedSingle))
                        return parsedSingle;
                }

                return DCCRelativeUncertainty.FromScalar(
                    vals[0],
                    units[0],
                    ks is { Length: > 0 } ? ks[0] : null,
                    ps is { Length: > 0 } ? ps[0] : null,
                    dists is { Length: > 0 } ? dists[0] : null,
                    refs);
            }

            throw new FormatException($"Invalid DccRelativeUncertainty mode '{mode}' at '{fieldName}'.");
        }

        private static String FormatRelUnit(DCCRelativeUncertaintyUnit u) => u switch
        {
            DCCRelativeUncertaintyUnit.Percent => @"\percent",
            DCCRelativeUncertaintyUnit.Ppm     => @"\ppm",
            _                                  => @"\one"
        };

        private static DCCRelativeUncertaintyUnit ParseRelUnit(String text, String fieldName) => text switch
        {
            @"\one"     => DCCRelativeUncertaintyUnit.One,
            @"\percent" => DCCRelativeUncertaintyUnit.Percent,
            @"\ppm"     => DCCRelativeUncertaintyUnit.Ppm,
            _           => throw new FormatException($"Invalid relative uncertainty unit '{text}' at '{fieldName}'.")
        };

        private static CBORValue EncodeFormulaUncertainty(DCCFormulaUncertainty fu)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("formula"), EncodeFormula(fu.Formula))
            };
            if (fu.CoverageFactor.HasValue)
                entries.Add(new(CBORValue.FromText("coverageFactor"), EncodeDsiDecimal(fu.CoverageFactor.Value)));
            if (fu.CoverageProbability.HasValue)
                entries.Add(new(CBORValue.FromText("coverageProbability"), EncodeDsiDouble(fu.CoverageProbability.Value)));
            AddReferences(entries, fu.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCFormulaUncertainty DecodeFormulaUncertainty(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCFormulaUncertainty(
                Formula:             DecodeFormula(RequireField(map, "formula", fieldName), $"{fieldName}.formula"),
                CoverageFactor:      map.TryGetValue("coverageFactor",      out var kVal) ? DecodeDsiDecimal(kVal, $"{fieldName}.coverageFactor")      : null,
                CoverageProbability: map.TryGetValue("coverageProbability", out var pVal) ? DecodeDsiDouble(pVal,  $"{fieldName}.coverageProbability") : null,
                References:          ReadReferences(map));
        }

        private static CBORValue EncodeUncertaintyEntry(DCCUncertaintyEntry entry)
        {
            var contentVal = entry.RelativeUncertainty is not null
                ? CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("relativeUncertainty")), new(CBORValue.FromText("relativeUncertainty"), EncodeRelativeUncertainty(entry.RelativeUncertainty))])
                : CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("formulaUncertainty")),  new(CBORValue.FromText("formulaUncertainty"),  EncodeFormulaUncertainty(entry.FormulaUncertainty!))]);

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("content"), contentVal)
            };
            if (entry.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(entry.Name)));
            if (entry.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(entry.Description)));
            AddReferences(entries, entry.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCUncertaintyEntry DecodeUncertaintyEntry(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var name = map.TryGetValue("name",        out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")            : null;
            var desc = map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null;
            var refs = ReadReferences(map);

            var cMap  = IndexMap(RequireField(map, "content", fieldName), $"{fieldName}.content");
            var cKind = RequireText(cMap, "kind", $"{fieldName}.content");
            return cKind switch
            {
                "relativeUncertainty" => DCCUncertaintyEntry.FromRelative(DecodeRelativeUncertainty(RequireField(cMap, "relativeUncertainty", $"{fieldName}.content"), $"{fieldName}.content.relativeUncertainty"), name, desc, refs),
                "formulaUncertainty"  => DCCUncertaintyEntry.FromFormula(DecodeFormulaUncertainty(RequireField(cMap, "formulaUncertainty",    $"{fieldName}.content"), $"{fieldName}.content.formulaUncertainty"),  name, desc, refs),
                _                     => throw new FormatException($"Invalid DccUncertainty content kind '{cKind}' at '{fieldName}'.")
            };
        }

        private static CBORValue EncodeUncertaintyList(DCCUncertaintyList list)
            => EncodeAttributedList(list.Entries, list.References, EncodeUncertaintyEntry);

        private static DCCUncertaintyList DecodeUncertaintyList(CBORValue val, String fieldName)
        {
            var (entries, refs) = DecodeAttributedList(val, fieldName, v => DecodeUncertaintyEntry(v, fieldName));
            return new DCCUncertaintyList(entries, refs);
        }

        private static CBORValue EncodeRelativeUncertaintyDeprecated(DCCRelativeUncertaintyDeprecated rel)
            => rel.Single is not null
                   ? CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("single")),  new(CBORValue.FromText("real"), EncodeDsiReal(rel.Single))])
                   : CBORValue.FromMap([new(CBORValue.FromText("kind"), CBORValue.FromText("xmlList")), new(CBORValue.FromText("list"), EncodeDsiRealListXmlList(rel.XmlList!))]);

        private static DCCRelativeUncertaintyDeprecated DecodeRelativeUncertaintyDeprecated(CBORValue val, String fieldName)
        {
            var map  = IndexMap(val, fieldName);
            var kind = RequireText(map, "kind", fieldName);
            return kind switch
            {
                "single"  => DCCRelativeUncertaintyDeprecated.FromSingle(DecodeDsiRealOrTag44252(RequireField(map, "real", fieldName), $"{fieldName}.real")),
                "xmlList" => DCCRelativeUncertaintyDeprecated.FromXmlList(DecodeDsiRealListXmlList(IndexMap(RequireField(map, "list", fieldName), $"{fieldName}.list"), $"{fieldName}.list")),
                _         => throw new FormatException($"Invalid DccRelativeUncertaintyDeprecated kind '{kind}' at '{fieldName}'.")
            };
        }

        private static void AddContextSections(List<KeyValuePair<CBORValue, CBORValue>> entries,
                                               IReadOnlyList<DCCMeasurand>?             measurands,
                                               DCCReferenceAttributes?                  measurandsRefs,
                                               IReadOnlyList<DCCUsedMethod>?            usedMethods,
                                               IReadOnlyList<DCCSoftware>?              usedSoftware,
                                               DCCMeasuringEquipmentList?               measuringEquipments,
                                               IReadOnlyList<DCCInfluenceCondition>?    influenceConditions,
                                               IReadOnlyList<DCCStatementMetaData>?     measurementMetaData)
        {
            if (measurands is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("measurands"), EncodeAttributedList(measurands, measurandsRefs, EncodeMeasurand)));
            if (usedMethods is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("usedMethods"), CBORValue.FromArray(usedMethods.Select(EncodeUsedMethod))));
            if (usedSoftware is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("usedSoftware"), CBORValue.FromArray(usedSoftware.Select(EncodeSoftware))));
            if (measuringEquipments is not null)
                entries.Add(new(CBORValue.FromText("measuringEquipments"), EncodeMeasuringEquipmentList(measuringEquipments)));
            if (influenceConditions is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("influenceConditions"), CBORValue.FromArray(influenceConditions.Select(EncodeInfluenceCondition))));
            if (measurementMetaData is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("measurementMetaData"), CBORValue.FromArray(measurementMetaData.Select(EncodeStatementMetaData))));
        }

        private static void ReadContextSections(Dictionary<String, CBORValue>     map,
                                                String                            fieldName,
                                                out List<DCCMeasurand>?           measurands,
                                                out DCCReferenceAttributes?       measurandsRefs,
                                                out DCCUsedMethod[]?              usedMethods,
                                                out DCCSoftware[]?                usedSoftware,
                                                out DCCMeasuringEquipmentList?    measuringEquipments,
                                                out DCCInfluenceCondition[]?      influenceConditions,
                                                out DCCStatementMetaData[]?       measurementMetaData)
        {
            measurands     = null;
            measurandsRefs = null;
            if (map.TryGetValue("measurands", out var mVal))
                (measurands, measurandsRefs) = DecodeAttributedList(mVal, $"{fieldName}.measurands", v => DecodeMeasurand(v, $"{fieldName}.measurands"));

            usedMethods         = map.TryGetValue("usedMethods",         out var umVal) ? DecodeArray(umVal, $"{fieldName}.usedMethods",         DecodeUsedMethod)         : null;
            usedSoftware        = map.TryGetValue("usedSoftware",        out var swVal) ? DecodeArray(swVal, $"{fieldName}.usedSoftware",        DecodeSoftware)           : null;
            measuringEquipments = map.TryGetValue("measuringEquipments", out var eqVal) ? DecodeMeasuringEquipmentList(eqVal, $"{fieldName}.measuringEquipments")          : null;
            influenceConditions = map.TryGetValue("influenceConditions", out var icVal) ? DecodeArray(icVal, $"{fieldName}.influenceConditions", DecodeInfluenceCondition) : null;
            measurementMetaData = map.TryGetValue("measurementMetaData", out var mmVal) ? DecodeArray(mmVal, $"{fieldName}.measurementMetaData", DecodeStatementMetaData)  : null;
        }

        private static CBORValue EncodeQuantity(DCCQuantity q)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(15)
            {
                new(CBORValue.FromText("value"), EncodeQuantityValue(q.Value))
            };
            if (q.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(q.Name)));
            if (q.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(q.Description)));
            if (q.Uncertainties is not null)
                entries.Add(new(CBORValue.FromText("uncertainties"), EncodeUncertaintyList(q.Uncertainties)));
            else if (q.RelativeUncertaintyDeprecated is not null)
                entries.Add(new(CBORValue.FromText("relativeUncertainty"), EncodeRelativeUncertaintyDeprecated(q.RelativeUncertaintyDeprecated)));

            AddContextSections(entries, q.Measurands, q.MeasurandsReferences, q.UsedMethods, q.UsedSoftware, q.MeasuringEquipments, q.InfluenceConditions, q.MeasurementMetaData);

            if (q.Index.HasValue)
                entries.Add(new(CBORValue.FromText("index"), CBORValue.FromInt64(q.Index.Value)));
            AddReferences(entries, q.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCQuantity DecodeQuantity(CBORValue val, String fieldName)
        {
            var map     = IndexMap(val, fieldName);
            var qVal    = DecodeQuantityValue(RequireField(map, "value", fieldName), $"{fieldName}.value");
            var name    = map.TryGetValue("name",                out var nVal)  ? DecodeDccText(nVal, $"{fieldName}.name")                                     : null;
            var desc    = map.TryGetValue("description",         out var dVal)  ? DecodeRichContent(dVal, $"{fieldName}.description")                          : null;
            var uncs    = map.TryGetValue("uncertainties",       out var uVal)  ? DecodeUncertaintyList(uVal, $"{fieldName}.uncertainties")                    : null;
            var relDepr = map.TryGetValue("relativeUncertainty", out var ruVal) ? DecodeRelativeUncertaintyDeprecated(ruVal, $"{fieldName}.relativeUncertainty"): null;

            ReadContextSections(map, fieldName, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta);

            return new DCCQuantity(
                Value:                         qVal,
                Name:                          name,
                Description:                   desc,
                Uncertainties:                 uncs,
                Measurands:                    measurands,
                UsedMethods:                   methods,
                UsedSoftware:                  sw,
                MeasuringEquipments:           equip,
                InfluenceConditions:           conds,
                MeasurementMetaData:           meta,
                References:                    ReadReferences(map),
                Index:                         OptionalNonNegativeInt32(map, "index", fieldName),
                RelativeUncertaintyDeprecated: relDepr,
                MeasurandsReferences:          measurandsRefs);
        }

        private static CBORValue EncodeResultDataList(DCCResultDataList list)
        {
            var encodedItems = list.Entries.Select(e =>
            {
                if (e.Quantity is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("quantity")), new(CBORValue.FromText("quantity"), EncodeQuantity(e.Quantity))]);
                if (e.List is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("list")),     new(CBORValue.FromText("list"),     EncodeResultDataList(e.List))]);
                return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("refList")),      new(CBORValue.FromText("refList"),  EncodeRefList(e.RefList!))]);
            });

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(16)
            {
                new(CBORValue.FromText("items"), CBORValue.FromArray(encodedItems))
            };

            if (list.Name is not null)
                entries.Add(new(CBORValue.FromText("name"), EncodeDccText(list.Name)));
            if (list.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(list.Description)));
            if (list.DateTime.HasValue)
                AddText(entries, "dateTime", DSIXmlFormatting.FormatDateTime(list.DateTime.Value));
            else if (list.DateTimeXmlList is { Count: > 0 })
                AddTextArray(entries, "dateTimeXMLList", list.DateTimeXmlList.Select(DSIXmlFormatting.FormatDateTime));

            AddContextSections(entries, list.Measurands, list.MeasurandsReferences, list.UsedMethods, list.UsedSoftware, list.MeasuringEquipments, list.InfluenceConditions, list.MeasurementMetaData);

            if (list.Uncertainties is not null)
                entries.Add(new(CBORValue.FromText("uncertainties"), EncodeUncertaintyList(list.Uncertainties)));
            if (list.ListDimension.HasValue)
                entries.Add(new(CBORValue.FromText("listDimension"), CBORValue.FromInt64(list.ListDimension.Value)));
            AddReferences(entries, list.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCResultDataList DecodeResultDataList(CBORValue val, String fieldName)
        {
            var map   = IndexMap(val, fieldName);
            var items = DecodeArray(RequireField(map, "items", fieldName), $"{fieldName}.items", (iVal, iPath) =>
            {
                var iMap  = IndexMap(iVal, iPath);
                var iKind = RequireText(iMap, "itemKind", iPath);
                return iKind switch
                {
                    "quantity" => DCCListEntry.FromQuantity(DecodeQuantity(RequireField(iMap, "quantity", iPath), $"{iPath}.quantity")),
                    "list"     => DCCListEntry.FromList(DecodeResultDataList(RequireField(iMap, "list", iPath), $"{iPath}.list")),
                    "refList"  => DCCListEntry.FromRefList(DecodeRefList(RequireField(iMap, "refList", iPath), $"{iPath}.refList")),
                    _          => throw new FormatException($"Unsupported DccList itemKind '{iKind}' at '{iPath}'.")
                };
            });

            ReadContextSections(map, fieldName, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta);

            return new DCCResultDataList(
                entries:              items,
                name:                 map.TryGetValue("name",          out var nVal) ? DecodeDccText(nVal, $"{fieldName}.name")                    : null,
                description:          map.TryGetValue("description",   out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description")         : null,
                dateTime:             OptionalDateTimeOffset(map, "dateTime", fieldName),
                dateTimeXmlList:      OptionalDateTimeArray(map, "dateTimeXMLList", fieldName),
                measurands:           measurands,
                usedMethods:          methods,
                usedSoftware:         sw,
                measuringEquipments:  equip,
                influenceConditions:  conds,
                measurementMetaData:  meta,
                uncertainties:        map.TryGetValue("uncertainties", out var uVal) ? DecodeUncertaintyList(uVal, $"{fieldName}.uncertainties")   : null,
                references:           ReadReferences(map),
                listDimension:        OptionalPositiveInt32(map, "listDimension", fieldName),
                measurandsReferences: measurandsRefs);
        }

        private static CBORValue EncodeDataBlock(DCCDataBlock db)
        {
            var encodedItems = db.Items.Select(i =>
            {
                if (i.Text is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("text")),     new(CBORValue.FromText("text"),     EncodeRichContent(i.Text))]);
                if (i.Formula is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("formula")),  new(CBORValue.FromText("formula"),  EncodeFormula(i.Formula))]);
                if (i.ByteData is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("byteData")), new(CBORValue.FromText("byteData"), EncodeByteData(i.ByteData))]);
                if (i.CustomXml is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("xml")),      new(CBORValue.FromText("xml"),      EncodeCustomXml(i.CustomXml))]);
                if (i.Quantity is not null)
                    return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("quantity")), new(CBORValue.FromText("quantity"), EncodeQuantity(i.Quantity))]);
                return CBORValue.FromMap([new(CBORValue.FromText("itemKind"), CBORValue.FromText("list")),         new(CBORValue.FromText("list"),     EncodeResultDataList(i.List!))]);
            });

            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(5)
            {
                new(CBORValue.FromText("items"), CBORValue.FromArray(encodedItems))
            };
            if (db.Uncertainties is not null)
                entries.Add(new(CBORValue.FromText("uncertainties"), EncodeUncertaintyList(db.Uncertainties)));
            AddReferences(entries, db.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCDataBlock DecodeDataBlock(CBORValue val, String fieldName)
        {
            var map   = IndexMap(val, fieldName);
            var items = DecodeArray(RequireField(map, "items", fieldName), $"{fieldName}.items", (iVal, iPath) =>
            {
                var iMap  = IndexMap(iVal, iPath);
                var iKind = RequireText(iMap, "itemKind", iPath);
                return iKind switch
                {
                    "text"     => DCCDataItem.FromText(DecodeRichContent(RequireField(iMap, "text", iPath), $"{iPath}.text")),
                    "formula"  => DCCDataItem.FromFormula(DecodeFormula(RequireField(iMap, "formula", iPath), $"{iPath}.formula")),
                    "byteData" => DCCDataItem.FromByteData(DecodeByteData(RequireField(iMap, "byteData", iPath), $"{iPath}.byteData")),
                    "xml"      => DCCDataItem.FromCustomXml(DecodeCustomXml(RequireField(iMap, "xml", iPath), $"{iPath}.xml")),
                    "quantity" => DCCDataItem.FromQuantity(DecodeQuantity(RequireField(iMap, "quantity", iPath), $"{iPath}.quantity")),
                    "list"     => DCCDataItem.FromList(DecodeResultDataList(RequireField(iMap, "list", iPath), $"{iPath}.list")),
                    _          => throw new FormatException($"Unsupported DccData itemKind '{iKind}' at '{iPath}'.")
                };
            });

            var uncs = map.TryGetValue("uncertainties", out var uVal) ? DecodeUncertaintyList(uVal, $"{fieldName}.uncertainties") : null;
            return new DCCDataBlock(items, uncs, ReadReferences(map));
        }

        private static CBORValue EncodeResult(DCCResult r)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6)
            {
                new(CBORValue.FromText("name"), EncodeDccText(r.Name)),
                new(CBORValue.FromText("data"), EncodeDataBlock(r.Data))
            };
            if (r.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(r.Description)));
            AddReferences(entries, r.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCResult DecodeResult(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            return new DCCResult(
                Name:        DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                Data:        DecodeDataBlock(RequireField(map, "data", fieldName), $"{fieldName}.data"),
                Description: map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null,
                References:  ReadReferences(map));
        }

        private static CBORValue EncodeMeasurementResult(DCCMeasurementResult mr)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(12)
            {
                new(CBORValue.FromText("name"),    EncodeDccText(mr.Name)),
                new(CBORValue.FromText("results"), CBORValue.FromArray(mr.Results.Select(EncodeResult)))
            };
            if (mr.Description is not null)
                entries.Add(new(CBORValue.FromText("description"), EncodeRichContent(mr.Description)));

            AddContextSections(entries, mr.Measurands, mr.MeasurandsReferences, mr.UsedMethods, mr.UsedSoftware, mr.MeasuringEquipments, mr.InfluenceConditions, mr.MeasurementMetaData);
            AddReferences(entries, mr.References);
            return CBORValue.FromMap(entries);
        }

        private static DCCMeasurementResult DecodeMeasurementResult(CBORValue val, String fieldName)
        {
            var map = IndexMap(val, fieldName);
            ReadContextSections(map, fieldName, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta);

            return new DCCMeasurementResult(
                name:                 DecodeDccText(RequireField(map, "name", fieldName), $"{fieldName}.name"),
                results:              DecodeArray(RequireField(map, "results", fieldName), $"{fieldName}.results", DecodeResult),
                description:          map.TryGetValue("description", out var dVal) ? DecodeRichContent(dVal, $"{fieldName}.description") : null,
                measurands:           measurands,
                usedMethods:          methods,
                usedSoftware:         sw,
                measuringEquipments:  equip,
                influenceConditions:  conds,
                measurementMetaData:  meta,
                references:           ReadReferences(map),
                measurandsReferences: measurandsRefs);
        }

        private static CBORValue EncodeMeasurementResultList(DCCMeasurementResultList list)
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(7)
            {
                new(CBORValue.FromText("measurementResults"), CBORValue.FromArray(list.MeasurementResults.Select(EncodeMeasurementResult)))
            };
            AddContextSections(entries, list.Measurands, list.MeasurandsReferences, list.UsedMethods, list.UsedSoftware, list.MeasuringEquipments, list.InfluenceConditions, list.MeasurementMetaData);
            return CBORValue.FromMap(entries);
        }

        private static DCCMeasurementResultList DecodeMeasurementResultList(CBORValue val)
        {
            const String path = "measurementResults";
            var map           = IndexMap(val, path);
            var results       = DecodeArray(RequireField(map, "measurementResults", path), "measurementResults.measurementResults", DecodeMeasurementResult);
            ReadContextSections(map, path, out var measurands, out var measurandsRefs, out var methods, out var sw, out var equip, out var conds, out var meta);
            return new DCCMeasurementResultList(results, measurands, methods, sw, equip, conds, meta, measurandsRefs);
        }

        #endregion

        #region Map & Array Helpers

        private static void AddText(List<KeyValuePair<CBORValue, CBORValue>> entries, String key, String value)
            => entries.Add(new(CBORValue.FromText(key), CBORValue.FromText(value)));

        private static void AddTextArray(List<KeyValuePair<CBORValue, CBORValue>> entries, String key, IEnumerable<String> values)
            => entries.Add(new(CBORValue.FromText(key), CBORValue.FromArray(values.Select(CBORValue.FromText))));

        internal static Dictionary<String, CBORValue> IndexMap(CBORValue mapValue, String fieldName)
        {
            if (mapValue.Kind != CBORValueKind.Map)
                throw new FormatException($"Expected CBOR map at '{fieldName}', found '{mapValue.Kind}'.");

            var entries = mapValue.AsMap();
            var dict    = new Dictionary<String, CBORValue>(entries.Count, StringComparer.Ordinal);
            foreach (var (k, v) in entries)
            {
                if (k.Kind != CBORValueKind.TextString)
                    throw new FormatException($"Expected text map key at '{fieldName}', found '{k.Kind}'.");

                var keyStr = k.AsText();
                if (!dict.TryAdd(keyStr, v))
                    throw new FormatException($"Duplicate CBOR map key '{keyStr}' at '{fieldName}'.");
            }

            return dict;
        }

        private static CBORValue RequireField(Dictionary<String, CBORValue> map, String key, String fieldName)
            => map.TryGetValue(key, out var val)
                   ? val
                   : throw new FormatException($"Required field '{key}' is missing at '{fieldName}'.");

        private static String RequireText(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var val = RequireField(map, key, fieldName);
            if (val.Kind != CBORValueKind.TextString)
                throw new FormatException($"Expected text string for '{key}' at '{fieldName}', found '{val.Kind}'.");
            return val.AsText();
        }

        private static String? OptionalText(Dictionary<String, CBORValue> map, String key)
        {
            if (!map.TryGetValue(key, out var val))
                return null;
            if (val.Kind != CBORValueKind.TextString)
                throw new FormatException($"Expected text string for optional field '{key}', found '{val.Kind}'.");
            return val.AsText();
        }

        private static Boolean RequireBool(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var val = RequireField(map, key, fieldName);
            if (val.Kind != CBORValueKind.Boolean)
                throw new FormatException($"Expected boolean for '{key}' at '{fieldName}', found '{val.Kind}'.");
            return val.AsBoolean();
        }

        private static Boolean? OptionalBool(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            if (!map.TryGetValue(key, out var val))
                return null;
            if (val.Kind != CBORValueKind.Boolean)
                throw new FormatException($"Expected boolean for '{key}' at '{fieldName}', found '{val.Kind}'.");
            return val.AsBoolean();
        }

        private static Int32? OptionalInt32(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            if (!map.TryGetValue(key, out var val))
                return null;
            if (val.Kind is not (CBORValueKind.UnsignedInteger or CBORValueKind.NegativeInteger))
                throw new FormatException($"Expected integer for '{key}' at '{fieldName}', found '{val.Kind}'.");
            return checked((Int32) val.AsInt64());
        }

        private static Int32? OptionalNonNegativeInt32(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var v = OptionalInt32(map, key, fieldName);
            if (v is < 0)
                throw new FormatException($"Expected non-negative integer for '{key}' at '{fieldName}'.");
            return v;
        }

        private static Int32? OptionalPositiveInt32(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var v = OptionalInt32(map, key, fieldName);
            if (v is <= 0)
                throw new FormatException($"Expected positive integer for '{key}' at '{fieldName}'.");
            return v;
        }

        private static String[] RequireTextArray(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var arr = RequireTextArrayAllowEmpty(map, key, fieldName);
            if (arr.Length == 0)
                throw new FormatException($"Expected non-empty text array for '{key}' at '{fieldName}'.");
            return arr;
        }

        private static String[] RequireTextArrayAllowEmpty(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var val = RequireField(map, key, fieldName);
            if (val.Kind != CBORValueKind.Array)
                throw new FormatException($"Expected array for '{key}' at '{fieldName}', found '{val.Kind}'.");

            var cborArr = val.AsArray();
            var res     = new String[cborArr.Count];
            for (var i = 0; i < cborArr.Count; i++)
            {
                if (cborArr[i].Kind != CBORValueKind.TextString)
                    throw new FormatException($"Expected text string at '{fieldName}.{key}[{i}]'.");
                res[i] = cborArr[i].AsText();
            }
            return res;
        }

        private static String[]? OptionalTextArray(Dictionary<String, CBORValue> map, String key)
        {
            if (!map.TryGetValue(key, out var val))
                return null;
            if (val.Kind != CBORValueKind.Array)
                throw new FormatException($"Expected array for optional field '{key}', found '{val.Kind}'.");

            var cborArr = val.AsArray();
            var res     = new String[cborArr.Count];
            for (var i = 0; i < cborArr.Count; i++)
                res[i] = cborArr[i].AsText();
            return res;
        }

        private static Decimal[] DecodeDecimalArray(CBORValue val, String fieldName)
        {
            var arr = DecodeArray(val, fieldName, DecodeDsiDecimal);
            if (arr.Length == 0)
                throw new FormatException($"Expected non-empty decimal array at '{fieldName}'.");
            return arr;
        }

        private static T[] DecodeArray<T>(CBORValue val, String fieldName, Func<CBORValue, String, T> itemDecoder)
        {
            if (val.Kind != CBORValueKind.Array)
                throw new FormatException($"Expected CBOR array at '{fieldName}', found '{val.Kind}'.");

            var cborArr = val.AsArray();
            var res     = new T[cborArr.Count];
            for (var i = 0; i < cborArr.Count; i++)
                res[i] = itemDecoder(cborArr[i], $"{fieldName}[{i}]");
            return res;
        }

        private static Uri RequireUri(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var txt = RequireText(map, key, fieldName);
            if (!Uri.TryCreate(txt, UriKind.RelativeOrAbsolute, out var uri))
                throw new FormatException($"Invalid URI '{txt}' for '{key}' at '{fieldName}'.");
            return uri;
        }

        private static Uri? OptionalUri(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var txt = OptionalText(map, key);
            if (txt is null)
                return null;
            if (!Uri.TryCreate(txt, UriKind.RelativeOrAbsolute, out var uri))
                throw new FormatException($"Invalid URI '{txt}' for '{key}' at '{fieldName}'.");
            return uri;
        }

        private static Uri[]? OptionalUriArray(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var texts = OptionalTextArray(map, key);
            if (texts is null)
                return null;

            var uris = new Uri[texts.Length];
            for (var i = 0; i < texts.Length; i++)
            {
                if (!Uri.TryCreate(texts[i], UriKind.RelativeOrAbsolute, out var u))
                    throw new FormatException($"Invalid URI '{texts[i]}' at '{fieldName}.{key}[{i}]'.");
                uris[i] = u;
            }
            return uris;
        }

        private static DateOnly RequireDateOnly(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var txt = RequireText(map, key, fieldName);
            if (!DCCCoreData.TryParseDate(txt, out var d))
                throw new FormatException($"Invalid ISO-8601 date '{txt}' for '{key}' at '{fieldName}'.");
            return d;
        }

        private static DateOnly? OptionalDateOnly(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var txt = OptionalText(map, key);
            if (txt is null)
                return null;
            if (!DCCCoreData.TryParseDate(txt, out var d))
                throw new FormatException($"Invalid ISO-8601 date '{txt}' for '{key}' at '{fieldName}'.");
            return d;
        }

        private static DateTimeOffset? OptionalDateTimeOffset(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var txt = OptionalText(map, key);
            if (txt is null)
                return null;
            if (!DSIXmlFormatting.TryParseDateTime(txt, out var dt))
                throw new FormatException($"Invalid ISO-8601 dateTime '{txt}' for '{key}' at '{fieldName}'.");
            return dt;
        }

        private static DateTimeOffset[]? OptionalDateTimeArray(Dictionary<String, CBORValue> map, String key, String fieldName)
        {
            var texts = OptionalTextArray(map, key);
            if (texts is null)
                return null;

            var dts = new DateTimeOffset[texts.Length];
            for (var i = 0; i < texts.Length; i++)
            {
                if (!DSIXmlFormatting.TryParseDateTime(texts[i], out dts[i]))
                    throw new FormatException($"Invalid ISO-8601 dateTime '{texts[i]}' at '{fieldName}.{key}[{i}]'.");
            }
            return dts;
        }

        #endregion
    }

    public sealed partial record DigitalCalibrationCertificate
    {
        /// <summary>
        /// Converts this certificate into a lossless <c>mCBOR-DCC (v1)</c> <see cref="CBORValue"/> (<c>#6.55799(DccRootMap)</c>).
        /// </summary>
        /// <param name="stripNonCanonicalXmlSignatures">
        /// Whether to strip XMLDSig signatures that were originally computed over non-canonical XML formatting instead of throwing <see cref="InvalidOperationException"/>.
        /// </param>
        public CBORValue ToMcborValue(Boolean stripNonCanonicalXmlSignatures = false)
            => DCCMcborCodec.EncodeToValue(this, stripNonCanonicalXmlSignatures);

        /// <summary>
        /// Encodes this certificate into deterministic RFC 8949 binary <c>mCBOR-DCC (v1)</c> bytes
        /// (<see cref="CBORWriterOptions.Canonical"/>, outer IANA Self-Described CBOR Tag <c>55799</c>).
        /// </summary>
        /// <param name="stripNonCanonicalXmlSignatures">
        /// Whether to strip XMLDSig signatures that were originally computed over non-canonical XML formatting instead of throwing <see cref="InvalidOperationException"/>.
        /// </param>
        public Byte[] ToMcborBytes(Boolean stripNonCanonicalXmlSignatures = false)
            => DCCMcborCodec.EncodeToBytes(this, stripNonCanonicalXmlSignatures);

        /// <summary>
        /// Serializes this certificate's lossless <c>mCBOR-DCC</c> model into human-readable <c>mJSON-DCC</c> text via <see cref="CBORJSON.ToJSONText(CBORValue, CBORJSONOptions?)"/>,
        /// rendering all CBOR Tag <c>44252</c> readings as canonical metrological strings.
        /// </summary>
        public String ToMcborJsonString(Boolean indented = false)
            => DCCMcborCodec.EncodeToJsonString(this, indented);

        /// <summary>
        /// Decodes a <see cref="DigitalCalibrationCertificate"/> from a <c>mCBOR-DCC</c> <see cref="CBORValue"/>.
        /// </summary>
        public static DigitalCalibrationCertificate FromMcborValue(CBORValue value, DCCResourceLimits? limits = null)
            => DCCMcborCodec.DecodeFromValue(value, limits);

        /// <summary>
        /// Decodes a <see cref="DigitalCalibrationCertificate"/> from deterministic binary <c>mCBOR-DCC</c> bytes
        /// (<see cref="CBORReaderOptions.Canonical"/>).
        /// </summary>
        public static DigitalCalibrationCertificate FromMcborBytes(ReadOnlySpan<Byte> mcborBytes, DCCResourceLimits? limits = null)
            => DCCMcborCodec.DecodeFromBytes(mcborBytes, limits);

        /// <summary>
        /// Asynchronously writes this certificate's deterministic RFC 8949 binary <c>mCBOR-DCC (v1)</c> bytes
        /// (outer IANA Self-Described CBOR Tag <c>55799</c>) to <paramref name="destination"/>.
        /// </summary>
        /// <param name="destination">Writable destination stream.</param>
        /// <param name="stripNonCanonicalXmlSignatures">
        /// Whether to strip XMLDSig signatures that were originally computed over non-canonical XML formatting instead of throwing <see cref="InvalidOperationException"/>.
        /// </param>
        /// <param name="cancellationToken">Optional cancellation token.</param>
        public async Task SaveMcborAsync(Stream            destination,
                                         Boolean           stripNonCanonicalXmlSignatures = false,
                                         CancellationToken cancellationToken              = default)
        {
            ArgumentNullException.ThrowIfNull(destination);
            var bytes = ToMcborBytes(stripNonCanonicalXmlSignatures);
            await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Asynchronously reads and decodes a <see cref="DigitalCalibrationCertificate"/> from deterministic binary <c>mCBOR-DCC</c> bytes
        /// (<see cref="CBORReaderOptions.Canonical"/>, outer CBOR Tag <c>55799</c>).
        /// </summary>
        /// <param name="source">Readable source stream.</param>
        /// <param name="cancellationToken">Optional cancellation token.</param>
        public static Task<DigitalCalibrationCertificate> LoadMcborAsync(Stream            source,
                                                                         CancellationToken cancellationToken = default)
            => LoadMcborAsync(source, DCCResourceLimits.Default, cancellationToken);

        /// <summary>Read a bounded input stream with explicit document limits.</summary>
        public static async Task<DigitalCalibrationCertificate> LoadMcborAsync(Stream            source,
                                                                               DCCResourceLimits limits,
                                                                               CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(limits);
            var bytes = await limits.ReadAsync(source, cancellationToken).ConfigureAwait(false);
            return FromMcborBytes(bytes, limits);
        }

        /// <summary>
        /// Asynchronously reads <paramref name="source"/> and automatically detects and parses an unsigned <c>mCBOR-DCC</c> payload (Tag <c>55799</c>),
        /// a signed <c>mCBOR-DCC</c> <c>COSE_Sign</c> envelope (Tag <c>98</c>, unwrapping its inner payload),
        /// or a UTF-8 <c>DCC-XML</c> document.
        /// </summary>
        /// <param name="source">Readable source stream.</param>
        /// <param name="validateXmlSchema">Whether to enforce offline XSD validation when the input is UTF-8 <c>DCC-XML</c>.</param>
        /// <param name="cancellationToken">Optional cancellation token.</param>
        public static Task<DigitalCalibrationCertificate> ParseAutoAsync(Stream            source,
                                                                         Boolean           validateXmlSchema = false,
                                                                         CancellationToken cancellationToken = default)
            => ParseAutoAsync(source, DCCResourceLimits.Default, validateXmlSchema, cancellationToken);

        /// <summary>Read a bounded input stream with explicit document limits.</summary>
        public static async Task<DigitalCalibrationCertificate> ParseAutoAsync(Stream            source,
                                                                               DCCResourceLimits limits,
                                                                               Boolean           validateXmlSchema = false,
                                                                               CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(limits);
            var bytes = await limits.ReadAsync(source, cancellationToken).ConfigureAwait(false);
            return ParseAuto(bytes, validateXmlSchema, limits);
        }

        /// <summary>
        /// Automatically detects and parses an unsigned <c>mCBOR-DCC</c> payload (Tag <c>55799</c>),
        /// a signed <c>mCBOR-DCC</c> <c>COSE_Sign</c> envelope (Tag <c>98</c>, unwrapping its inner payload),
        /// or a UTF-8 <c>DCC-XML</c> document.
        /// </summary>
        public static DigitalCalibrationCertificate ParseAuto(ReadOnlySpan<Byte> data, Boolean validateXmlSchema = false, DCCResourceLimits? limits = null)
            => DCCMcborCodec.ParseAuto(data, validateXmlSchema, limits);

        /// <summary>
        /// Encodes and signs this certificate into a deterministic RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) <c>mCBOR-DCC</c> envelope.
        /// </summary>
        public Byte[] SignToMcborBytes(DCCSigningCredential credential, ReadOnlySpan<Byte> externalAad = default)
            => DCCMcborSignature.Sign(this, credential, externalAad);

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using an <see cref="ECDsa"/> private key.</summary>
        public Byte[] SignToMcborBytes(ECDsa signingKey, X509Certificate2? certificate = null, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromECDsa(signingKey, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using an <see cref="RSA"/> private key.</summary>
        public Byte[] SignToMcborBytes(RSA signingKey, X509Certificate2? certificate = null, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromRSA(signingKey, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using an <see cref="RSA"/> private key with explicit hash and padding.</summary>
        public Byte[] SignToMcborBytes(RSA                 signingKey,
                                       HashAlgorithmName   hashAlgorithm,
                                       RSASignaturePadding padding,
                                       X509Certificate2?   certificate = null,
                                       String?             signatureId = null)
        {
            using var cred = DCCSigningCredential.FromRSA(signingKey, hashAlgorithm, padding, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using an <see cref="DCCEdDsaKey"/> (<c>Ed25519</c> / <c>Ed448</c>).</summary>
        public Byte[] SignToMcborBytes(DCCEdDsaKey signingKey, X509Certificate2? certificate = null, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromEdDsa(signingKey, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using a Post-Quantum <see cref="MLDsa"/> private key.</summary>
        public Byte[] SignToMcborBytes(MLDsa signingKey, X509Certificate2? certificate = null, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromMLDsa(signingKey, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using a Post-Quantum <see cref="DCCHashMLDsaKey"/> private key.</summary>
        public Byte[] SignToMcborBytes(DCCHashMLDsaKey signingKey, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromHashMLDsa(signingKey, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using a Post-Quantum <see cref="SlhDsa"/> private key.</summary>
        public Byte[] SignToMcborBytes(SlhDsa signingKey, X509Certificate2? certificate = null, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromSlhDsa(signingKey, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using a Post-Quantum <see cref="DCCHashSlhDsaKey"/> private key.</summary>
        public Byte[] SignToMcborBytes(DCCHashSlhDsaKey signingKey, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromHashSlhDsa(signingKey, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using an Atomic Hybrid <see cref="CompositeMLDsa"/> private key.</summary>
        public Byte[] SignToMcborBytes(CompositeMLDsa signingKey, X509Certificate2? certificate = null, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromCompositeMLDsa(signingKey, certificate, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>Signs this certificate into a <c>COSE_Sign</c> <c>mCBOR-DCC</c> envelope using an <see cref="X509Certificate2"/> carrying a private key.</summary>
        public Byte[] SignToMcborBytes(X509Certificate2 certificateWithPrivateKey, String? signatureId = null)
        {
            using var cred = DCCSigningCredential.FromCertificate(certificateWithPrivateKey, signatureId);
            return DCCMcborSignature.Sign(this, cred);
        }

        /// <summary>
        /// Dual-Hybrid mCBOR signing: attaches two parallel <c>COSE_Signature</c> entries (e.g. Classical + Post-Quantum)
        /// inside a single RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) envelope over this certificate's deterministic <c>mCBOR-DCC</c> payload.
        /// </summary>
        public Byte[] SignHybridDualToMcborBytes(DCCSigningCredential first, DCCSigningCredential second)
            => DCCMcborSignature.SignHybridDual(this, first, second);
    }

}
