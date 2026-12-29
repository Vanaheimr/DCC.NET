#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Root domain model of a PTB Digital Calibration Certificate (<c>dcc:digitalCalibrationCertificate</c>, v3.4.0 + D-SI v2.3.0),
    /// uniting the optional ISO/IEC 17025 <see cref="ReportTitle"/>, the four DCC rings
    /// (<see cref="AdministrativeData"/>, <see cref="MeasurementResults"/>, <see cref="Comment"/>, <see cref="Document"/>),
    /// and optional W3C XML Digital Signatures (<c>&lt;ds:Signature&gt;</c>).
    /// </summary>
    public sealed partial record DigitalCalibrationCertificate
    {
        private static readonly XNamespace XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";

        private readonly IReadOnlyList<XElement> signatures = [];
        private IReadOnlyList<String>? rawXmlSignatures;
        private Boolean hasNonCanonicalXmlSignatures;

        /// <summary>Gets the DCC schema version attribute (<c>3.4.0-rc.4</c> by default).</summary>
        public String SchemaVersion { get; init; }

        /// <summary>Gets the optional <c>xsi:schemaLocation</c> attribute preserved from <c>&lt;dcc:digitalCalibrationCertificate&gt;</c> when present.</summary>
        public String? SchemaLocation { get; init; }

        /// <summary>Gets the optional report title according to ISO/IEC 17025:2017, 7.8.2.1 a) (added in DCC v3.4.0).</summary>
        public DCCText? ReportTitle { get; init; }

        /// <summary>Gets Ring 1: essential administrative data (<c>&lt;dcc:administrativeData&gt;</c>).</summary>
        public DCCAdministrativeData AdministrativeData { get; init; }

        /// <summary>Gets Ring 2: measurement results and D-SI quantities (<c>&lt;dcc:measurementResults&gt;</c>).</summary>
        public DCCMeasurementResultList MeasurementResults { get; init; }

        /// <summary>Gets optional Ring 3: unregulated/bilateral custom XML comments (<c>&lt;dcc:comment&gt;</c>).</summary>
        public DCCComment? Comment { get; init; }

        /// <summary>Gets optional Ring 4: human-readable binary attachment (<c>&lt;dcc:document&gt;</c>, e.g. PDF/HTML).</summary>
        public DCCByteData? Document { get; init; }

        /// <summary>Gets any raw <c>&lt;ds:Signature&gt;</c> XML elements attached to this certificate.</summary>
        public IReadOnlyList<XElement> Signatures
        {
            get => signatures;
            init
            {
                signatures                   = value is not null ? [.. value.Select(s => new XElement(s))] : [];
                rawXmlSignatures             = null;
                hasNonCanonicalXmlSignatures = false;
            }
        }

        internal Boolean HasNonCanonicalXmlSignatures
            => hasNonCanonicalXmlSignatures;

        internal IReadOnlyList<String> GetRawXmlSignatures()
            => rawXmlSignatures ?? (signatures.Count == 0
                                        ? []
                                        : [.. signatures.Select(s => s.ToString(SaveOptions.DisableFormatting))]);

        /// <summary>Creates a validated <see cref="DigitalCalibrationCertificate"/>.</summary>
        public DigitalCalibrationCertificate(DCCAdministrativeData     administrativeData,
                                             DCCMeasurementResultList  measurementResults,
                                             DCCText?                  reportTitle    = null,
                                             DCCComment?               comment        = null,
                                             DCCByteData?              document       = null,
                                             String                    schemaVersion  = DCCSchema.SchemaVersion,
                                             IEnumerable<XElement>?    signatures     = null,
                                             String?                   schemaLocation = null)
        {
            ArgumentNullException.ThrowIfNull(administrativeData);
            ArgumentNullException.ThrowIfNull(measurementResults);

            AdministrativeData = administrativeData;
            MeasurementResults = measurementResults;
            ReportTitle        = reportTitle;
            Comment            = comment;
            Document           = document;
            SchemaVersion      = DCCEnumFormatting.RequireNotEmpty(schemaVersion, nameof(schemaVersion));
            SchemaLocation     = String.IsNullOrWhiteSpace(schemaLocation) ? null : schemaLocation.Trim();
            Signatures         = signatures is not null ? [.. signatures.Select(s => new XElement(s))] : [];
        }

        internal void SetParsedXmlSignatures(IReadOnlyList<String> rawSignatures, Boolean nonCanonical)
        {
            rawXmlSignatures             = rawSignatures;
            hasNonCanonicalXmlSignatures = nonCanonical;
        }

        /// <summary>
        /// Serializes this certificate into a schema-valid <see cref="XDocument"/>.
        /// </summary>
        /// <param name="includeSchemaLocation">Whether to emit the official PTB <c>xsi:schemaLocation</c> attribute.</param>
        public XDocument ToXDocument(Boolean includeSchemaLocation = true)
        {
            var dcc  = DCCSchema.Namespace;
            var root = new XElement(
                DCCSchema.RootElementName,
                new XAttribute(XNamespace.Xmlns + "dcc", DCCSchema.NamespaceUri),
                new XAttribute(XNamespace.Xmlns + "si",  DCCSchema.SINamespaceUri));

            if (includeSchemaLocation)
            {
                var effectiveSchemaLoc = !String.IsNullOrEmpty(SchemaLocation)
                                             ? SchemaLocation
                                             : $"{DCCSchema.NamespaceUri} https://ptb.de/dcc/v{SchemaVersion}/dcc.xsd";
                root.Add(
                    new XAttribute(XNamespace.Xmlns + "xsi", XsiNamespace.NamespaceName),
                    new XAttribute(XsiNamespace + "schemaLocation", effectiveSchemaLoc));
            }

            root.Add(new XAttribute("schemaVersion", SchemaVersion));

            if (ReportTitle is not null)
                root.Add(ReportTitle.ToXml(dcc + "reportTitle"));

            root.Add(AdministrativeData.ToXml(dcc + "administrativeData"));
            root.Add(MeasurementResults.ToXml(dcc + "measurementResults"));

            if (Comment is not null)
                root.Add(Comment.ToXml(dcc + "comment"));

            if (Document is not null)
                root.Add(Document.ToXml(dcc + "document"));

            foreach (var sig in Signatures)
                root.Add(new XElement(sig));

            return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        }

        /// <summary>
        /// Serializes this certificate according to the normative <b>Canonical DCC-XML Profile</b> (<c>MCBOR-DCC.md §5.1</c>):
        /// UTF-8 without BOM, <c>&lt;?xml version="1.0" encoding="UTF-8"?&gt;</c> immediately followed by compact unformatted
        /// <c>&lt;dcc:digitalCalibrationCertificate&gt;</c> (emitting <c>xsi:schemaLocation</c> only when <see cref="SchemaLocation"/> is set),
        /// canonical PTB <c>administrativeData</c> child ordering, and verbatim <c>&lt;Signature&gt;</c> blocks spliced immediately before the closing root tag.
        /// </summary>
        public String ToCanonicalXmlString()
            => ToCanonicalXmlString(includeSignatures: true);

        internal String ToCanonicalXmlString(Boolean includeSignatures)
        {
            var dcc  = DCCSchema.Namespace;
            var root = new XElement(
                DCCSchema.RootElementName,
                new XAttribute(XNamespace.Xmlns + "dcc", DCCSchema.NamespaceUri),
                new XAttribute(XNamespace.Xmlns + "si",  DCCSchema.SINamespaceUri));

            if (!String.IsNullOrEmpty(SchemaLocation))
            {
                root.Add(
                    new XAttribute(XNamespace.Xmlns + "xsi", XsiNamespace.NamespaceName),
                    new XAttribute(XsiNamespace + "schemaLocation", SchemaLocation));
            }

            root.Add(new XAttribute("schemaVersion", SchemaVersion));

            if (ReportTitle is not null)
                root.Add(ReportTitle.ToXml(dcc + "reportTitle"));

            root.Add(AdministrativeData.ToXml(dcc + "administrativeData"));
            root.Add(MeasurementResults.ToXml(dcc + "measurementResults"));

            if (Comment is not null)
                root.Add(Comment.ToXml(dcc + "comment"));

            if (Document is not null)
                root.Add(Document.ToXml(dcc + "document"));

            var bodyXml = CanonicalBody(root);
            var rawSigs = includeSignatures ? GetRawXmlSignatures() : [];
            if (rawSigs.Count == 0)
                return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + bodyXml;

            const String closingTag = "</dcc:digitalCalibrationCertificate>";
            var prefixLen = bodyXml.Length - closingTag.Length;
            var sb        = new StringBuilder(38 + bodyXml.Length + rawSigs.Sum(s => s.Length));
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.Append(bodyXml, 0, prefixLen);
            foreach (var rawSig in rawSigs)
                sb.Append(rawSig);
            sb.Append(closingTag);
            return sb.ToString();
        }

        private static String CanonicalBody(XElement root)
        {
            // Hoisted foreign prefixes can follow ordinary attributes in the XML model,
            // whereas the mCBOR model keeps namespace declarations in a separate list.
            foreach (var element in root.Descendants())
            {
                if (element.HasAttributes && element.Attributes().Any(a => a.IsNamespaceDeclaration))
                    element.ReplaceAttributes(element.Attributes().OrderByDescending(a => a.IsNamespaceDeclaration).ToArray());
            }

            var buffer = new StringBuilder();
            using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings {
                OmitXmlDeclaration = true,
                NewLineHandling    = NewLineHandling.Entitize,
                NamespaceHandling  = NamespaceHandling.OmitDuplicates
            }))
                root.WriteTo(writer);

            // XmlWriter escapes '>' in text and attributes. Preserve literal markup in
            // comments, CDATA and processing instructions. Raw signatures are spliced later.
            var xml = buffer.ToString();
            if (!xml.Contains(" />", StringComparison.Ordinal))
                return xml;
            return CompactEmptyElements().Replace(xml, m => m.Value == " />" ? "/>" : m.Value);
        }

        [System.Text.RegularExpressions.GeneratedRegex(@"<!--.*?-->|<!\[CDATA\[.*?\]\]>|<\?.*?\?>| />",
            System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.NonBacktracking)]
        private static partial System.Text.RegularExpressions.Regex CompactEmptyElements();

        /// <summary>
        /// Serializes this certificate into a UTF-8 XML string.
        /// </summary>
        public String ToXmlString(SaveOptions saveOptions = SaveOptions.None, Boolean includeSchemaLocation = true)
        {
            var doc = ToXDocument(includeSchemaLocation);
            using var sw = new Utf8StringWriter();
            doc.Save(sw, saveOptions);
            return sw.ToString();
        }

        /// <summary>
        /// Asynchronously writes this certificate as UTF-8 XML to <paramref name="destination"/>.
        /// </summary>
        public async Task SaveAsync(Stream            destination,
                                    Boolean           formatted             = true,
                                    Boolean           includeSchemaLocation = true,
                                    CancellationToken cancellationToken     = default)
        {
            ArgumentNullException.ThrowIfNull(destination);

            var doc = ToXDocument(includeSchemaLocation);
            var settings = new XmlWriterSettings
            {
                Async              = true,
                Encoding           = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                Indent             = formatted,
                OmitXmlDeclaration = false
            };

            await using var writer = XmlWriter.Create(destination, settings);
            await doc.SaveAsync(writer, cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Validates this certificate's XML representation offline against the bundled PTB DCC v3.4.0 + D-SI v2.3.0 XSD schemas.
        /// </summary>
        public DCCValidationResult Validate()
            => DCCSchema.Validate(ToXDocument());

        /// <summary>Evaluates the Vanaheimr Schematron profile on this certificate's XML representation.</summary>
        public DCCSchematronResult ValidateSchematron()
            => DCCSchematron.Validate(ToXDocument());

        /// <summary>
        /// Projects all measurement quantities of this certificate into a <see cref="DCCMetrologyProjection"/>
        /// (wire-compatible with <c>projectCertificateToJson</c> in <c>DCC.TS</c>).
        /// </summary>
        public DCCMetrologyProjection ProjectToMetrology(ISO639LanguageCode? language                         = null,
                                                         Boolean             allowStandardUncertaintyFallback = true)
            => DCCMetrologyProjection.FromCertificate(this, language, allowStandardUncertaintyFallback);

        /// <summary>
        /// Projects this certificate into JSON text whose recognized SI readings use canonical <c>MetrologicalCBOR</c> strings.
        /// </summary>
        public String ProjectToJsonString(ISO639LanguageCode? language                         = null,
                                          Boolean             indented                         = false,
                                          Boolean             allowStandardUncertaintyFallback = true)
            => ProjectToMetrology(language, allowStandardUncertaintyFallback).ToJsonString(indented);

        /// <summary>
        /// Encodes this certificate's metrological projection into deterministic RFC 8949 binary mCBOR bytes
        /// where every recognized SI reading is encoded as IANA CBOR Tag <c>44252</c> (<c>0xACDC</c>)
        /// (wire-compatible with <c>encodeCertificateProjectionToMcbor</c> in <c>DCC.TS</c>).
        /// </summary>
        public Byte[] EncodeProjectionToMcbor(ISO639LanguageCode? language                         = null,
                                              Boolean             allowStandardUncertaintyFallback = true)
            => ProjectToMetrology(language, allowStandardUncertaintyFallback).ToMcborBytes();

        /// <summary>
        /// Computes a SHA-256 <see cref="DCCHash"/> reference pointing to this certificate
        /// (for use as <c>previousReport</c> or <c>measuringEquipment.certificate</c> in downstream DCCs).
        /// </summary>
        public DCCHash CreateSha256Reference(DCCText? referral        = null,
                                             Boolean? inValidityRange = null,
                                             Boolean? traceable       = null)
        {
            var xmlBytes      = Encoding.UTF8.GetBytes(ToXmlString(SaveOptions.DisableFormatting));
            var effectiveName = referral ?? ReportTitle ?? DCCText.From("Digital Calibration Certificate");
            return DCCHash.ComputeSha256(xmlBytes, effectiveName, AdministrativeData.CoreData.UniqueIdentifier, inValidityRange: inValidityRange, traceable: traceable);
        }

        /// <summary>
        /// Signs this certificate using W3C Enveloped XMLDSig (RSA-SHA256) and returns the signed UTF-8 XML string
        /// (preserving exact canonicalization whitespace).
        /// </summary>
        public String SignToXmlString(RSA               signingKey,
                                      X509Certificate2? certificate       = null,
                                      String?           signatureId       = null,
                                      Boolean           allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, certificate, signatureId, allowCoSignatures);

        /// <summary>Signs this DCC with RSA PKCS#1 v1.5 or fixed-parameter RSA-PSS and SHA-256, SHA-384 or SHA-512.</summary>
        public String SignToXmlString(RSA                 signingKey,
                                      HashAlgorithmName   hashAlgorithm,
                                      RSASignaturePadding padding,
                                      X509Certificate2?   certificate       = null,
                                      String?             signatureId       = null,
                                      Boolean             allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, hashAlgorithm, padding, certificate, signatureId, allowCoSignatures);

        /// <summary>Signs this DCC with pure Ed25519 or Ed448.</summary>
        public String SignToXmlString(DCCEdDsaKey       signingKey,
                                      X509Certificate2? certificate       = null,
                                      String?           signatureId       = null,
                                      Boolean           allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, certificate, signatureId, allowCoSignatures);

        /// <summary>
        /// Signs this certificate using W3C Enveloped XMLDSig (ECDSA-SHA256/384/512, IEEE P1363 format) and returns the signed UTF-8 XML string.
        /// </summary>
        public String SignToXmlString(ECDsa             signingKey,
                                      X509Certificate2? certificate       = null,
                                      String?           signatureId       = null,
                                      Boolean           allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, certificate, signatureId, allowCoSignatures);

        /// <summary>
        /// Signs this certificate using Post-Quantum NIST FIPS 204 <see cref="MLDsa"/> (<c>ML-DSA-44/65/87</c>) and returns the signed UTF-8 XML string.
        /// </summary>
        public String SignToXmlString(MLDsa             signingKey,
                                      X509Certificate2? certificate       = null,
                                      String?           signatureId       = null,
                                      Boolean           allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, certificate, signatureId, allowCoSignatures);

        /// <summary>
        /// Signs this certificate using Post-Quantum NIST FIPS 205 <see cref="SlhDsa"/> and returns the signed UTF-8 XML string.
        /// </summary>
        public String SignToXmlString(SlhDsa            signingKey,
                                      X509Certificate2? certificate       = null,
                                      String?           signatureId       = null,
                                      Boolean           allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, certificate, signatureId, allowCoSignatures);

        /// <summary>Signs this certificate using HashML-DSA.</summary>
        public String SignToXmlString(DCCHashMLDsaKey signingKey,
                                      String?          signatureId       = null,
                                      Boolean          allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, signatureId, allowCoSignatures);

        /// <summary>Signs this certificate using HashSLH-DSA.</summary>
        public String SignToXmlString(DCCHashSlhDsaKey signingKey,
                                      String?          signatureId       = null,
                                      Boolean          allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, signatureId, allowCoSignatures);

        /// <summary>
        /// Signs this certificate using an Atomic Hybrid IETF LAMPS <see cref="CompositeMLDsa"/> key (e.g. <c>MLDsa65WithECDsaP256</c>)
        /// and returns the signed UTF-8 XML string.
        /// </summary>
        public String SignToXmlString(CompositeMLDsa    signingKey,
                                      X509Certificate2? certificate       = null,
                                      String?           signatureId       = null,
                                      Boolean           allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), signingKey, certificate, signatureId, allowCoSignatures);

        /// <summary>
        /// Signs this certificate using an <see cref="X509Certificate2"/> carrying a private key
        /// (<see cref="RSA"/>, <see cref="ECDsa"/>, <see cref="MLDsa"/>, <see cref="SlhDsa"/>, or <see cref="CompositeMLDsa"/>)
        /// and returns the signed UTF-8 XML string.
        /// </summary>
        public String SignToXmlString(X509Certificate2 certificateWithPrivateKey,
                                      String?          signatureId       = null,
                                      Boolean          allowCoSignatures = false)
            => DCCXmlSignature.SignToXmlString(ToXDocument(), certificateWithPrivateKey, signatureId, allowCoSignatures);

        /// <summary>
        /// Dual-Hybrid signing: attaches both a Classical signature (e.g. ECDSA/RSA) and a Post-Quantum signature (e.g. ML-DSA)
        /// as parallel <c>&lt;ds:Signature&gt;</c> elements on this certificate using W3C XPath Filter 2.0.
        /// </summary>
        public String SignHybridDualToXmlString(DCCSigningCredential classicalCredential,
                                                DCCSigningCredential postQuantumCredential)
            => DCCXmlSignature.SignHybridDualToXmlString(ToXDocument(), classicalCredential, postQuantumCredential);

        /// <summary>
        /// Parses a <see cref="DigitalCalibrationCertificate"/> from an <see cref="XDocument"/>,
        /// optionally enforcing offline PTB DCC v3.4.0 + D-SI v2.3.0 XSD validation first.
        /// </summary>
        public static DigitalCalibrationCertificate Parse(XDocument document, Boolean validateSchema = true)
        {
            ArgumentNullException.ThrowIfNull(document);

            if (validateSchema)
            {
                var validation = DCCSchema.Validate(document);
                if (!validation.IsValid)
                {
                    throw new FormatException(
                        $"DCC v3.4.0 XSD validation failed:{Environment.NewLine}{String.Join(Environment.NewLine, validation.Errors)}");
                }
            }

            if (!TryParse(document, validateSchema: false, out var cert))
                throw new FormatException("The XML document could not be parsed into a DigitalCalibrationCertificate.");

            return cert;
        }

        /// <summary>
        /// Parses a <see cref="DigitalCalibrationCertificate"/> from a raw XML string.
        /// </summary>
        public static DigitalCalibrationCertificate Parse(String xml, Boolean validateSchema = true, DCCResourceLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(xml);

            (limits ?? DCCResourceLimits.Default).CheckXml(xml);
            using var sr = new StringReader(xml);
            using var xr = XmlReader.Create(sr, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver   = null
            });

            var doc = XDocument.Load(xr, LoadOptions.PreserveWhitespace);
            return Parse(doc, validateSchema);
        }

        /// <summary>
        /// Asynchronously loads and parses a <see cref="DigitalCalibrationCertificate"/> from a stream.
        /// </summary>
        public static Task<DigitalCalibrationCertificate> LoadAsync(Stream            source,
                                                                    Boolean           validateSchema    = true,
                                                                    CancellationToken cancellationToken = default)
            => LoadAsync(source, DCCResourceLimits.Default, validateSchema, cancellationToken);

        /// <summary>Read a bounded input stream with explicit document limits.</summary>
        public static async Task<DigitalCalibrationCertificate> LoadAsync(Stream            source,
                                                                          DCCResourceLimits limits,
                                                                          Boolean           validateSchema    = true,
                                                                          CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(limits);
            var bytes = await limits.ReadAsync(source, cancellationToken).ConfigureAwait(false);
            using var input = new MemoryStream(bytes);
            using (var probe = XmlReader.Create(input, limits.XmlSettings()))
                limits.CheckXml(probe);
            input.Position = 0;
            using var xr = XmlReader.Create(input, new XmlReaderSettings
            {
                Async         = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver   = null
            });

            var doc = await XDocument.LoadAsync(xr, LoadOptions.PreserveWhitespace, cancellationToken).ConfigureAwait(false);
            return Parse(doc, validateSchema);
        }

        /// <summary>
        /// Attempts to parse a <see cref="DigitalCalibrationCertificate"/> from an <see cref="XDocument"/>.
        /// </summary>
        public static Boolean TryParse(XDocument                                               document,
                                       Boolean                                                 validateSchema,
                                       [NotNullWhen(true)] out DigitalCalibrationCertificate?  certificate)
        {
            certificate = null;
            if (document?.Root is not { } root || root.Name != DCCSchema.RootElementName)
                return false;

            try { DCCResourceLimits.Default.CheckXml(document); }
            catch (DCCLimitException) { return false; }
            if (validateSchema && !DCCSchema.Validate(document).IsValid)
                return false;

            var dcc            = DCCSchema.Namespace;
            var ds             = DCCSchema.XmlDSigNamespace;
            var schemaVersion  = root.Attribute("schemaVersion")?.Value;
            var schemaLocation = root.Attribute(XsiNamespace + "schemaLocation")?.Value;
            if (String.IsNullOrWhiteSpace(schemaVersion))
                return false;

            DCCText? reportTitle = null;
            if (root.Element(dcc + "reportTitle") is { } rtEl && !DCCText.TryParse(rtEl, out reportTitle))
                return false;

            if (!DCCAdministrativeData.TryParse(root.Element(dcc + "administrativeData"), out var admin) ||
                !DCCMeasurementResultList.TryParse(root.Element(dcc + "measurementResults"), out var results))
            {
                return false;
            }

            DCCComment? comment = null;
            if (root.Element(dcc + "comment") is { } commentEl)
                comment = DCCComment.FromParentElement(commentEl);

            DCCByteData? docAttachment = null;
            if (root.Element(dcc + "document") is { } docEl && !DCCByteData.TryParse(docEl, out docAttachment))
                return false;

            var signatures = root.Elements(ds + "Signature").Select(DCCCustomXml.CloneAndHoistForeignNamespaces).ToArray();

            var parsedCert = new DigitalCalibrationCertificate(
                administrativeData: admin,
                measurementResults: results,
                reportTitle:        reportTitle,
                comment:            comment,
                document:           docAttachment,
                schemaVersion:      schemaVersion.Trim(),
                signatures:         signatures,
                schemaLocation:     schemaLocation);

            if (signatures.Length > 0)
            {
                var rawSigs          = signatures.Select(s => s.ToString(SaveOptions.DisableFormatting)).ToArray();
                var inputExcC14n     = DCCXmlSignature.ComputeUnsignedExclusiveC14NBytes(document);
                var canonicalExcC14n = DCCXmlSignature.ComputeUnsignedExclusiveC14NBytes(parsedCert.ToCanonicalXmlString(includeSignatures: false));
                var isNonCanonical   = !inputExcC14n.AsSpan().SequenceEqual(canonicalExcC14n);
                parsedCert.SetParsedXmlSignatures(rawSigs, isNonCanonical);
            }

            certificate = parsedCert;
            return true;
        }

        private sealed class Utf8StringWriter : StringWriter
        {
            public override Encoding Encoding => Encoding.UTF8;
        }
    }

}
