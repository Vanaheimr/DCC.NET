using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCSchemaTests
    {
        private static readonly XNamespace XsNamespace = "http://www.w3.org/2001/XMLSchema";

        private static readonly String[] ExpectedV340ChildElements =
        [
            "reportTitle",
            "administrativeData",
            "measurementResults",
            "comment",
            "document"
        ];

        private static String MinimalExamplePath
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml");

        [Test]
        public void OpenSchemaStreams_AllThreeBundledSchemasAreReadable()
        {
            using var dccStream  = DCCSchema.OpenSchemaStream();
            using var siStream   = DCCSchema.OpenSISchemaStream();
            using var dsigStream = DCCSchema.OpenXmlDSigSchemaStream();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dccStream.CanRead,  Is.True);
                Assert.That(dccStream.Length,   Is.GreaterThan(0));
                Assert.That(siStream.CanRead,   Is.True);
                Assert.That(siStream.Length,    Is.GreaterThan(0));
                Assert.That(dsigStream.CanRead, Is.True);
                Assert.That(dsigStream.Length,  Is.GreaterThan(0));
            }
        }

        [Test]
        public void LoadSchemaDocuments_HaveExpectedTargetNamespacesAndVersions()
        {
            var dccRoot = DCCSchema.LoadSchemaDocument().Root;
            var siRoot  = DCCSchema.LoadSISchemaDocument().Root;

            Assert.That(dccRoot, Is.Not.Null);
            Assert.That(siRoot,  Is.Not.Null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dccRoot!.Name, Is.EqualTo(XsNamespace + "schema"));
                Assert.That(dccRoot.Attribute("targetNamespace")?.Value, Is.EqualTo(DCCSchema.NamespaceUri));
                Assert.That(dccRoot.Attribute("version")?.Value,         Is.EqualTo(DCCSchema.SchemaVersion));
                Assert.That(DCCSchema.SchemaVersion,                     Does.StartWith(DCCSchema.SchemaFamilyVersion));

                Assert.That(siRoot!.Name, Is.EqualTo(XsNamespace + "schema"));
                Assert.That(siRoot.Attribute("targetNamespace")?.Value, Is.EqualTo(DCCSchema.SINamespaceUri));
                Assert.That(siRoot.Attribute("version")?.Value,         Is.EqualTo(DCCSchema.SISchemaVersion));
            }
        }

        [Test]
        public async Task LoadSchemaDocumentAsync_HasExpectedTargetNamespaceAndVersion()
        {
            var document = await DCCSchema.LoadSchemaDocumentAsync();
            var root     = document.Root;

            Assert.That(root, Is.Not.Null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(root!.Name, Is.EqualTo(XsNamespace + "schema"));
                Assert.That(root.Attribute("targetNamespace")?.Value, Is.EqualTo(DCCSchema.NamespaceUri));
                Assert.That(root.Attribute("version")?.Value,         Is.EqualTo(DCCSchema.SchemaVersion));
            }
        }

        [Test]
        public void LoadSchemaDocument_DefinesRootCertificateElementAndFiveV340Sections()
        {
            var root = DCCSchema.LoadSchemaDocument().Root!;

            var rootElement = root
                .Elements(XsNamespace + "element")
                .FirstOrDefault(e => e.Attribute("name")?.Value == "digitalCalibrationCertificate");

            var rootComplexType = root
                .Elements(XsNamespace + "complexType")
                .FirstOrDefault(ct => ct.Attribute("name")?.Value == "digitalCalibrationCertificateType");

            Assert.That(rootElement,     Is.Not.Null);
            Assert.That(rootComplexType, Is.Not.Null);

            var childElementNames = rootComplexType!
                .Elements(XsNamespace + "sequence")
                .Elements(XsNamespace + "element")
                .Select(e => e.Attribute("name")?.Value)
                .Where(name => name is not null)
                .ToArray();

            Assert.That(childElementNames, Is.EqualTo(ExpectedV340ChildElements));
        }

        [Test]
        public void GetCompiledSchemaSet_CompilesAllThreeNamespacesOffline()
        {
            var schemaSet = DCCSchema.GetCompiledSchemaSet();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(schemaSet.IsCompiled, Is.True);
                Assert.That(schemaSet.Contains(DCCSchema.NamespaceUri),       Is.True);
                Assert.That(schemaSet.Contains(DCCSchema.SINamespaceUri),     Is.True);
                Assert.That(schemaSet.Contains(DCCSchema.XmlDSigNamespaceUri), Is.True);
            }
        }

        [Test]
        public async Task Validate_OfficialMinimalV340Xml_PassesSyncAndAsync()
        {
            var doc        = XDocument.Load(MinimalExamplePath);
            var syncResult = DCCSchema.Validate(doc);

            await using var fileStream = File.OpenRead(MinimalExamplePath);
            var asyncResult            = await DCCSchema.ValidateAsync(fileStream);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(syncResult.IsValid,   Is.True, String.Join(Environment.NewLine, syncResult.Errors));
                Assert.That(syncResult.Errors,    Is.Empty);
                Assert.That(syncResult.Warnings,  Is.Empty);

                Assert.That(asyncResult.IsValid,  Is.True, String.Join(Environment.NewLine, asyncResult.Errors));
                Assert.That(asyncResult.Errors,   Is.Empty);
                Assert.That(asyncResult.Warnings, Is.Empty);
            }
        }

        [Test]
        public void Validate_LegacyV321SchemaVersion_IsRejected()
        {
            var doc = XDocument.Load(MinimalExamplePath);
            doc.Root!.SetAttributeValue("schemaVersion", "3.2.1");

            var result = DCCSchema.Validate(doc);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.IsValid, Is.False);
                Assert.That(result.Errors,  Has.Some.Contains("schemaVersion"));
            }
        }

        [Test]
        public void Validate_NonDCCRootElement_IsRejected()
        {
            var doc    = new XDocument(new XElement("notACalibrationCertificate"));
            var result = DCCSchema.Validate(doc);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.IsValid, Is.False);
                Assert.That(result.Errors,  Is.Not.Empty);
            }
        }

        [Test]
        public async Task Validate_DuplicateXmlIds_IsRejectedByXDocumentAndStreams()
        {
            var doc  = XDocument.Load(MinimalExamplePath);
            var item = doc.Descendants(DCCSchema.Namespace + "item").Single();
            item.SetAttributeValue("id", "meter");
            item.AddAfterSelf(new XElement(item));

            var xdocResult = DCCSchema.Validate(doc);

            var bytes = System.Text.Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
            using var syncStream  = new MemoryStream(bytes);
            var streamResult      = DCCSchema.Validate(syncStream);

            using var asyncStream = new MemoryStream(bytes);
            var asyncStreamResult = await DCCSchema.ValidateAsync(asyncStream);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(xdocResult.IsValid,        Is.False);
                Assert.That(streamResult.IsValid,      Is.False);
                Assert.That(asyncStreamResult.IsValid, Is.False);
            }
        }
    }

}
