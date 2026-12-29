using System.Xml;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCSchematronTests
    {
        private static readonly String[] ReferenceErrors = ["REF-UNKNOWN", "SPACE-REFID"];

        private static String Minimal
            => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml"));

        [Test]
        public void SeparatesXsdAndSchematronForXmlDocumentAndModel()
        {
            var xml = Minimal;
            var certificate = DigitalCalibrationCertificate.Parse(xml);
            Assert.That(certificate.Validate().IsValid, Is.True);
            var result = DCCSchematron.Validate(xml);
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Findings.Single(f => f.Role == "error").Id, Is.EqualTo("RELEASE"));
            Assert.That(certificate.ValidateSchematron().Findings, Is.EqualTo(result.Findings));
            var doc = certificate.ToXDocument();
            var copy = new XDocument(doc);
            Assert.That(DCCSchematron.Validate(doc).Findings, Is.EqualTo(result.Findings));
            Assert.That(XNode.DeepEquals(doc, copy), Is.True);
            Assert.That(DCCSchematron.Validate(xml.Replace(">1.0.0<", ">v1.0.0<", StringComparison.Ordinal)).IsValid, Is.True);
        }

        [Test]
        public void UsesExpandedNamesAndIndexesInAttributeLocations()
        {
            var result = DCCSchematron.Validate("""
                <digitalCalibrationCertificate xmlns="https://ptb.de/dcc" schemaVersion="3.4.0-rc.4">
                  <item id="a"/><item refId="a&#9;b"/><item xmlns="urn:other" id="b"/>
                </digitalCalibrationCertificate>
                """);
            Assert.That(result.Findings.Select(f => f.Id), Is.EquivalentTo(ReferenceErrors));
            Assert.That(result.Findings.Select(f => f.Location), Is.All.EndsWith("/Q{https://ptb.de/dcc}item[2]/@Q{}refId"));
        }

        [Test]
        public void DistinguishesWarningsAndVersionErrors()
        {
            var doc = new XDocument(new XElement(DCCSchema.RootElementName,
                new XAttribute("schemaVersion", DCCSchema.SchemaVersion), new XAttribute("id", "unused")));
            var advisory = DCCSchematron.Validate(doc);
            Assert.That(advisory.IsValid, Is.True);
            Assert.That(advisory.Findings.Single().Id, Is.EqualTo("ID-UNUSED"));
            doc.Root!.Attribute("schemaVersion")!.Remove();
            var missing = DCCSchematron.Validate(doc);
            Assert.That(missing.IsValid, Is.False);
            Assert.That(missing.Findings.Single(f => f.Role == "error").Id, Is.EqualTo("VERSION"));
        }

        [Test]
        public void ComparesRatiosBeyondFixedDecimalPrecision()
        {
            const String ratio = "0.123456789012345678901234567890123456789";
            static String Document(String value) => $"""
                <digitalCalibrationCertificate xmlns="https://ptb.de/dcc" xmlns:s="https://ptb.de/si" schemaVersion="3.4.0-rc.4">
                  <quantity>
                    <s:real><s:value>-1</s:value><s:expandedUnc><s:uncertainty>{ratio}</s:uncertainty></s:expandedUnc></s:real>
                    <relativeUncertainty><relativeUncertaintySingle><s:value>{value}</s:value><s:unit>\one</s:unit>
                    </relativeUncertaintySingle></relativeUncertainty>
                  </quantity>
                </digitalCalibrationCertificate>
                """;
            Assert.That(DCCSchematron.Validate(Document(ratio)).Findings, Is.Empty);
            var rounded = DCCSchematron.Validate(Document(ratio[..^1]));
            Assert.That(rounded.Findings.Single().Id, Is.EqualTo("REL-RATIO"));
            Assert.That(rounded.IsValid, Is.True);

            var scientific = Document("5e-1").Replace(@"\one", @"\percent", StringComparison.Ordinal)
                                             .Replace(">-1<", ">-4E-500<", StringComparison.Ordinal)
                                             .Replace(ratio, "2e-502", StringComparison.Ordinal);
            Assert.That(DCCSchematron.Validate(scientific).Findings, Is.Empty);
            var mismatch = scientific.Replace("5e-1", "5.01e-1", StringComparison.Ordinal);
            Assert.That(DCCSchematron.Validate(mismatch).Findings.Single().Id, Is.EqualTo("REL-RATIO"));
        }

        [Test]
        public void ComparesTinyBoundsCovarianceProductsAndSIPrefixesExactly()
        {
            const String source = """
                <digitalCalibrationCertificate xmlns="https://ptb.de/dcc" xmlns:s="https://ptb.de/si" schemaVersion="3.4.0-rc.4">
                  <s:realInterval>
                    <s:valueLowerBoundIncluded>2E-500</s:valueLowerBoundIncluded>
                    <s:valueUpperBoundIncluded>1e-500</s:valueUpperBoundIncluded>
                  </s:realInterval>
                  <s:covarianceMatrixXMLList>
                    <s:columnXMLList><s:covarianceXMLList>
                      <s:valueXMLList>1E-500 2e-500</s:valueXMLList><s:unitXMLList>\one</s:unitXMLList>
                    </s:covarianceXMLList></s:columnXMLList>
                    <s:columnXMLList><s:covarianceXMLList>
                      <s:valueXMLList>2E-500 1e-500</s:valueXMLList><s:unitXMLList>\one</s:unitXMLList>
                    </s:covarianceXMLList></s:columnXMLList>
                  </s:covarianceMatrixXMLList>
                  <s:hybrid>
                    <s:real><s:value>1</s:value><s:unit>\volt</s:unit></s:real>
                    <s:real><s:value>999.999999999999999999999</s:value><s:unit>\milli\volt</s:unit></s:real>
                  </s:hybrid>
                </digitalCalibrationCertificate>
                """;
            var result = DCCSchematron.Validate(source);
            Assert.That(result.Findings.Where(f => f.Role == "error").Select(f => f.Id),
                        Is.EquivalentTo(new List<String> { "COV-BOUND", "RANGE-ORDER" }));
            Assert.That(result.Findings.Single(f => f.Role == "warning").Id, Is.EqualTo("HYBRID-VALUE"));
            var valid = source.Replace("2E-500", "1e-500", StringComparison.OrdinalIgnoreCase)
                              .Replace("999.999999999999999999999", "1000", StringComparison.Ordinal);
            Assert.That(DCCSchematron.Validate(valid).Findings, Is.Empty);
        }

        [TestCase("<digitalCalibrationCertificate/>")]
        [TestCase("<broken>")]
        [TestCase("<!DOCTYPE x><x/>")]
        public void RejectsForeignMalformedOrProhibitedInput(String xml)
            => Assert.Throws<XmlException>(() => DCCSchematron.Validate(xml));

        [Test]
        public void RejectsDocumentTypeOnParsedTree()
        {
            var doc = new XDocument(new XDocumentType("digitalCalibrationCertificate", null, null, null),
                                    new XElement(DCCSchema.RootElementName));
            Assert.Throws<XmlException>(() => DCCSchematron.Validate(doc));
        }
    }

}
