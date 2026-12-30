using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Provides XML namespaces, version metadata, embedded XSD access, and offline XSD validation
    /// for the PTB Digital Calibration Certificate (DCC v3.4.0 + D-SI v2.3.0).
    /// </summary>
    public static class DCCSchema
    {
        /// <summary>
        /// The official XML target namespace URI for PTB Digital Calibration Certificates.
        /// </summary>
        public const String NamespaceUri = "https://ptb.de/dcc";

        /// <summary>
        /// The official XML namespace URI for the Digital System of Units (D-SI).
        /// </summary>
        public const String SINamespaceUri = "https://ptb.de/si";

        /// <summary>
        /// The W3C XML Digital Signature namespace URI referenced by DCC documents.
        /// </summary>
        public const String XmlDSigNamespaceUri = "http://www.w3.org/2000/09/xmldsig#";

        /// <summary>
        /// The target PTB DCC minor schema line supported by this library.
        /// </summary>
        public const String SchemaFamilyVersion = "3.4.0";

        /// <summary>
        /// The exact <c>schemaVersion</c> string enforced by the bundled PTB DCC v3.4.0 XSD (<c>3.4.0-rc.4</c>).
        /// </summary>
        public const String SchemaVersion = "3.4.0-rc.4";

        /// <summary>
        /// The bundled Digital System of Units (D-SI) XML Schema version (<c>2.3.0</c>).
        /// </summary>
        public const String SISchemaVersion = "2.3.0";

        /// <summary>
        /// The manifest resource name of the embedded <c>dcc.xsd</c> schema file.
        /// </summary>
        public const String DCCEmbeddedResourceName = "org.GraphDefined.Vanaheimr.DCC.Schemas.v3.4.0.dcc.xsd";

        /// <summary>
        /// The manifest resource name of the embedded <c>SI_Format.xsd</c> (D-SI v2.3.0) schema file.
        /// </summary>
        public const String SIEmbeddedResourceName = "org.GraphDefined.Vanaheimr.DCC.Schemas.v3.4.0.SI_Format.xsd";

        /// <summary>
        /// The manifest resource name of the embedded <c>xmldsig-core-schema.xsd</c> schema file.
        /// </summary>
        public const String XmlDSigEmbeddedResourceName = "org.GraphDefined.Vanaheimr.DCC.Schemas.v3.4.0.xmldsig-core-schema.xsd";

        /// <summary>
        /// The <see cref="XNamespace"/> for PTB DCC elements (<c>https://ptb.de/dcc</c>).
        /// </summary>
        public static readonly XNamespace Namespace = NamespaceUri;

        /// <summary>
        /// The <see cref="XNamespace"/> for D-SI elements (<c>https://ptb.de/si</c>).
        /// </summary>
        public static readonly XNamespace SINamespace = SINamespaceUri;

        /// <summary>
        /// The <see cref="XNamespace"/> for XML Digital Signature elements (<c>http://www.w3.org/2000/09/xmldsig#</c>).
        /// </summary>
        public static readonly XNamespace XmlDSigNamespace = XmlDSigNamespaceUri;

        /// <summary>
        /// The root element name of a Digital Calibration Certificate (<c>dcc:digitalCalibrationCertificate</c>).
        /// </summary>
        public static readonly XName RootElementName = Namespace + "digitalCalibrationCertificate";

        private static readonly Lazy<XmlSchemaSet> CompiledSchemaSet = new(CompileSchemaSet, isThreadSafe: true);

        /// <summary>
        /// Opens a read-only stream to the embedded PTB DCC v3.4.0 XML Schema (<c>dcc.xsd</c>).
        /// </summary>
        public static Stream OpenSchemaStream()
            => OpenEmbeddedResource(DCCEmbeddedResourceName);

        /// <summary>
        /// Opens a read-only stream to the embedded PTB D-SI v2.3.0 XML Schema (<c>SI_Format.xsd</c>).
        /// </summary>
        public static Stream OpenSISchemaStream()
            => OpenEmbeddedResource(SIEmbeddedResourceName);

        /// <summary>
        /// Opens a read-only stream to the embedded DTD-free PTB XMLDSig XML Schema (<c>xmldsig-core-schema.xsd</c>).
        /// </summary>
        public static Stream OpenXmlDSigSchemaStream()
            => OpenEmbeddedResource(XmlDSigEmbeddedResourceName);

        /// <summary>
        /// Loads the embedded PTB DCC v3.4.0 XML Schema (<c>dcc.xsd</c>) safely as an <see cref="XDocument"/>
        /// with DTD processing and external XML resolution disabled.
        /// </summary>
        public static XDocument LoadSchemaDocument()
            => LoadEmbeddedDocument(DCCEmbeddedResourceName);

        /// <summary>
        /// Asynchronously loads the embedded PTB DCC v3.4.0 XML Schema (<c>dcc.xsd</c>) safely as an <see cref="XDocument"/>
        /// with DTD processing and external XML resolution disabled.
        /// </summary>
        /// <param name="cancellationToken">An optional cancellation token.</param>
        public static Task<XDocument> LoadSchemaDocumentAsync(CancellationToken cancellationToken = default)
            => LoadEmbeddedDocumentAsync(DCCEmbeddedResourceName, cancellationToken);

        /// <summary>
        /// Loads the embedded PTB D-SI v2.3.0 XML Schema (<c>SI_Format.xsd</c>) safely as an <see cref="XDocument"/>.
        /// </summary>
        public static XDocument LoadSISchemaDocument()
            => LoadEmbeddedDocument(SIEmbeddedResourceName);

        /// <summary>
        /// Returns a compiled, thread-safe, offline <see cref="XmlSchemaSet"/> containing <c>dcc.xsd</c> (v3.4.0),
        /// <c>SI_Format.xsd</c> (v2.3.0), and <c>xmldsig-core-schema.xsd</c>.
        /// </summary>
        public static XmlSchemaSet GetCompiledSchemaSet()
            => CompiledSchemaSet.Value;

        /// <summary>
        /// Validates an <see cref="XDocument"/> offline against the bundled PTB DCC v3.4.0 + D-SI v2.3.0 XSD schemas.
        /// </summary>
        /// <param name="document">The XML document to validate.</param>
        /// <returns>A <see cref="DCCValidationResult"/> containing any errors and warnings.</returns>
        public static DCCValidationResult Validate(XDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);

            var errors   = new List<String>();
            var warnings = new List<String>();

            try { DCCResourceLimits.Default.CheckXml(document); }
            catch (DCCLimitException ex) { return new DCCValidationResult([ex.Message], []); }

            if (document.Root is null)
            {
                errors.Add("The XML document does not contain a root element.");
                return new DCCValidationResult(errors, warnings);
            }

            if (document.Root.Name != RootElementName)
            {
                errors.Add($"Expected root element '{RootElementName}', but found '{document.Root.Name}'.");
            }

            document.Validate(
                GetCompiledSchemaSet(),
                (_, args) =>
                {
                    if (args.Severity == XmlSeverityType.Warning)
                        warnings.Add(FormatValidationEvent(args));
                    else
                        errors.Add(FormatValidationEvent(args));
                });

            return new DCCValidationResult(errors, warnings);
        }

        /// <summary>
        /// Validates a DCC XML stream offline against the bundled PTB DCC v3.4.0 + D-SI v2.3.0 XSD schemas
        /// with DTD processing and external network resolution prohibited.
        /// </summary>
        /// <param name="xmlStream">A readable stream containing the DCC XML document.</param>
        /// <returns>A <see cref="DCCValidationResult"/> containing any errors and warnings.</returns>
        public static DCCValidationResult Validate(Stream xmlStream)
        {
            ArgumentNullException.ThrowIfNull(xmlStream);

            var errors   = new List<String>();
            var warnings = new List<String>();
            var settings = CreateValidatingReaderSettings(errors, warnings);
            var limits = DCCResourceLimits.Default;
            settings.MaxCharactersInDocument = limits.MaxInputLength;
            Int32 elements = 0, signatures = 0;

            try
            {
                using var reader = XmlReader.Create(xmlStream, settings);
                var sawRoot      = false;

                while (reader.Read())
                {
                    limits.CheckNode(reader, ref elements, ref signatures);
                    if (!sawRoot && reader.NodeType == XmlNodeType.Element)
                    {
                        sawRoot = true;
                        if (reader.LocalName != "digitalCalibrationCertificate" || reader.NamespaceURI != NamespaceUri)
                        {
                            errors.Add($"Expected root element '{RootElementName}', but found '{{{reader.NamespaceURI}}}{reader.LocalName}'.");
                        }
                    }
                }

                if (!sawRoot)
                    errors.Add("The XML stream does not contain a root element.");
            }
            catch (DCCLimitException ex) { errors.Add(ex.Message); }
            catch (XmlException ex)
            {
                errors.Add($"XML syntax error at line {ex.LineNumber}, position {ex.LinePosition}: {ex.Message}");
            }

            return new DCCValidationResult(errors, warnings);
        }

        /// <summary>
        /// Asynchronously validates a DCC XML stream offline against the bundled PTB DCC v3.4.0 + D-SI v2.3.0 XSD schemas
        /// with DTD processing and external network resolution prohibited.
        /// </summary>
        /// <param name="xmlStream">A readable stream containing the DCC XML document.</param>
        /// <param name="cancellationToken">An optional cancellation token.</param>
        /// <returns>A <see cref="DCCValidationResult"/> containing any errors and warnings.</returns>
        public static async Task<DCCValidationResult> ValidateAsync(Stream            xmlStream,
                                                                    CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(xmlStream);

            var errors   = new List<String>();
            var warnings = new List<String>();
            var settings = CreateValidatingReaderSettings(errors, warnings);
            var limits = DCCResourceLimits.Default;
            settings.MaxCharactersInDocument = limits.MaxInputLength;
            Int32 elements = 0, signatures = 0;
            settings.Async = true;

            try
            {
                using var reader = XmlReader.Create(xmlStream, settings);
                var sawRoot      = false;

                while (await reader.ReadAsync().ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    limits.CheckNode(reader, ref elements, ref signatures);
                    if (!sawRoot && reader.NodeType == XmlNodeType.Element)
                    {
                        sawRoot = true;
                        if (reader.LocalName != "digitalCalibrationCertificate" || reader.NamespaceURI != NamespaceUri)
                        {
                            errors.Add($"Expected root element '{RootElementName}', but found '{{{reader.NamespaceURI}}}{reader.LocalName}'.");
                        }
                    }
                }

                if (!sawRoot)
                    errors.Add("The XML stream does not contain a root element.");
            }
            catch (DCCLimitException ex) { errors.Add(ex.Message); }
            catch (XmlException ex)
            {
                errors.Add($"XML syntax error at line {ex.LineNumber}, position {ex.LinePosition}: {ex.Message}");
            }

            return new DCCValidationResult(errors, warnings);
        }

        private static Stream OpenEmbeddedResource(String resourceName)
            => typeof(DCCSchema).Assembly.GetManifestResourceStream(resourceName)
               ?? throw new InvalidOperationException(
                   $"Embedded XSD resource '{resourceName}' was not found in assembly '{typeof(DCCSchema).Assembly.FullName}'.");

        private static XDocument LoadEmbeddedDocument(String resourceName)
        {
            using var stream = OpenEmbeddedResource(resourceName);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver   = null
            });

            return XDocument.Load(reader);
        }

        private static async Task<XDocument> LoadEmbeddedDocumentAsync(String            resourceName,
                                                                       CancellationToken cancellationToken)
        {
            await using var stream = OpenEmbeddedResource(resourceName);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                Async         = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver   = null
            });

            return await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken).ConfigureAwait(false);
        }

        private static XmlSchemaSet CompileSchemaSet()
        {
            var schemaSet = new XmlSchemaSet
            {
                XmlResolver = null
            };

            // Add imported schemas first so xs:import resolves strictly from in-memory schemas with XmlResolver = null
            foreach (var resourceName in new[] { XmlDSigEmbeddedResourceName, SIEmbeddedResourceName, DCCEmbeddedResourceName })
            {
                var document = LoadEmbeddedDocument(resourceName);
                if (resourceName is SIEmbeddedResourceName or DCCEmbeddedResourceName)
                    EnforceLexicalSpace(document);

                using var reader = document.CreateReader();
                var schema = XmlSchema.Read(
                    reader,
                    (_, args) => throw new XmlSchemaException($"Failed to read embedded schema '{resourceName}': {args.Message}", args.Exception));

                if (schema is not null)
                    schemaSet.Add(schema);
            }

            schemaSet.Compile();
            return schemaSet;
        }

        // System.Xml accepts offsets beyond 14:00 and case variants of NaN in
        // the bounded double arm of the D-SI union. Constrain the in-memory
        // schema once for all readers. Keep the published resources unchanged.
        private static void EnforceLexicalSpace(XDocument document)
        {
            XNamespace xs = XmlSchema.Namespace;
            const String date = @"-?[0-9]{4,}-[0-9]{2}-[0-9]{2}";
            const String time = @"T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?";
            const String zone = @"(Z|[+-]((0[0-9]|1[0-3]):[0-5][0-9]|14:00))?";

            foreach (var node in document.Descendants().Where(n => n.Name == xs + "element" || n.Name == xs + "list").ToArray())
            {
                var attribute = node.Attribute(node.Name == xs + "list" ? "itemType" : "type");
                if (attribute?.Value is not ("xs:date" or "xs:dateTime"))
                    continue;

                var pattern = date + (attribute.Value == "xs:dateTime" ? time : "") + zone;
                node.Add(new XElement(xs + "simpleType",
                             new XElement(xs + "restriction", new XAttribute("base", attribute.Value),
                                 new XElement(xs + "pattern", new XAttribute("value", pattern)))));
                attribute.Remove();
            }

            // The other union arm already admits exactly the spelling "NaN".
            if (document.Root?.Attribute("targetNamespace")?.Value == SINamespaceUri)
            {
                var interval = document.Root.Elements(xs + "simpleType")
                                       .Single(t => t.Attribute("name")?.Value == "doubleIntervalOneType");
                interval.Element(xs + "restriction")!.Add(
                    new XElement(xs + "pattern", new XAttribute("value", @"[-+0-9.eE]+")));
            }
        }

        private static XmlReaderSettings CreateValidatingReaderSettings(List<String> errors,
                                                                        List<String> warnings)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing   = DtdProcessing.Prohibit,
                XmlResolver     = null,
                ValidationType  = ValidationType.Schema,
                Schemas         = GetCompiledSchemaSet(),
                ValidationFlags = XmlSchemaValidationFlags.ReportValidationWarnings
                                  | XmlSchemaValidationFlags.ProcessIdentityConstraints
            };

            settings.ValidationEventHandler += (_, args) =>
            {
                if (args.Severity == XmlSeverityType.Warning)
                    warnings.Add(FormatValidationEvent(args));
                else
                    errors.Add(FormatValidationEvent(args));
            };

            return settings;
        }

        private static String FormatValidationEvent(ValidationEventArgs args)
            => args.Exception is { LineNumber: > 0 } ex
                   ? $"Line {ex.LineNumber}, Pos {ex.LinePosition}: {args.Message}"
                   : args.Message;
    }

}
