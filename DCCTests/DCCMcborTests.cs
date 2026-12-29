#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCMcborTests
    {
        private static readonly String[] AllBundledAssetFileNames =
        [
            "minimal_v3.4.0.xml",
            "eichrecht_dc_hpc_charger_v3.4.0.xml",
            "gp_temperature_its90_prt_v3.4.0.xml",
            "gp_mass_oiml_e1_weights_v3.4.0.xml",
            "gp_pressure_deadweight_balance_v3.4.0.xml",
            "gp_ac_power_impedance_three_phase_v3.4.0.xml"
        ];

        private static readonly Byte[]    ExpectedHalfFloatNaN      = [0xf9, 0x7e, 0x00];
        private static readonly Byte[]    ExpectedHalfFloatPosInf   = [0xf9, 0x7c, 0x00];
        private static readonly Decimal[] ExpectedDeprecatedRelList = [0.0005m, 0.0004m];

        private static String GetAssetPath(String fileName)
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", fileName);

        [TestCase(false)]
        [TestCase(true)]
        public void CustomXmlPreservesInheritedSiPrefixOrExplicitDefault(Boolean explicitDefault)
        {
            var si   = DCCSchema.SINamespace;
            var doc  = XDocument.Load(GetAssetPath("minimal_v3.4.0.xml"));
            var data = doc.Descendants(XName.Get("data", DCCSchema.NamespaceUri)).First();
            doc.Root!.SetAttributeValue(XNamespace.Xmlns + "si", si.NamespaceName);
            var real = new XElement(si + "real", new XElement(si + "value", "1.200"), new XElement(si + "unit", @"\volt"));
            if (explicitDefault)
                real.SetAttributeValue("xmlns", si.NamespaceName);
            data.ReplaceNodes(new XElement(data.Name.Namespace + "xml", real));

            var original = DigitalCalibrationCertificate.Parse(doc, validateSchema: true);
            var restored = DigitalCalibrationCertificate.FromMcborBytes(original.ToMcborBytes());
            foreach (var cert in new[] { original, restored })
            {
                var results = FindMapEntry(cert.ToMcborValue().UntaggedValue, "measurementResults");
                var first   = FindMapEntry(results, "measurementResults").AsArray()[0];
                var result  = FindMapEntry(first, "results").AsArray()[0];
                var item    = FindMapEntry(FindMapEntry(result, "data"), "items").AsArray()[0];
                var element = FindMapEntry(FindMapEntry(item, "xml"), "element");
                if (explicitDefault)
                    Assert.That(FindMapEntry(FindMapEntry(element, "nsDecls"), "").AsText(), Is.EqualTo(si.NamespaceName));
                else
                {
                    Assert.That(FindMapEntry(element, "prefix").AsText(), Is.EqualTo("si"));
                    Assert.That(element.AsMap().Any(pair => pair.Key.AsText() == "nsDecls"), Is.False);
                    foreach (var child in FindMapEntry(element, "children").AsArray())
                        Assert.That(FindMapEntry(child, "prefix").AsText(), Is.EqualTo("si"));
                }
            }
            Assert.That(restored.ToMcborBytes(), Is.EqualTo(original.ToMcborBytes()));
        }

        [Test]
        public void PreservesCorrelationScaleAcrossXmlAndMcbor()
        {
            const String coefficients = "0.250 -0.10 NaN 0.1234567890123456789012345678";
            var si  = DCCSchema.SINamespace;
            var doc = XDocument.Load(GetAssetPath("minimal_v3.4.0.xml"));
            var data = doc.Descendants(XName.Get("data", "https://ptb.de/dcc")).First();
            data.ReplaceNodes(new XElement(data.Name.Namespace + "quantity", XElement.Parse($"""
                <constant xmlns="{si}">
                    <value>1.20000</value><unit>\volt</unit>
                    <correlations>
                        <valueCorrelation>{coefficients}</valueCorrelation>
                        <correlatedQuantityID>a b c d</correlatedQuantityID>
                    </correlations>
                </constant>
                """)));
            var original = DigitalCalibrationCertificate.Parse(doc, validateSchema: true);
            var restored = DigitalCalibrationCertificate.FromMcborBytes(original.ToMcborBytes());
            foreach (var cert in new[] { original, restored })
            {
                var xml = XDocument.Parse(cert.ToCanonicalXmlString());
                Assert.That(xml.Descendants(si + "valueCorrelation").Single().Value, Is.EqualTo(coefficients));
            }
        }

        private static DigitalCalibrationCertificate LoadMinimalWithMeasuredVoltage(Decimal value = 800.00m)
        {
            var xmlText  = File.ReadAllText(GetAssetPath("minimal_v3.4.0.xml"), Encoding.UTF8);
            var baseCert = DigitalCalibrationCertificate.Parse(xmlText, validateSchema: true);
            var mv = new MetrologicalValue(
                value,
                UnitOfMeasure.Volt,
                Uncertainty: new MeasurementUncertainty(
                    0.12m,
                    CoverageFactor:      2m,
                    CoverageProbability: 0.95,
                    Distribution:        UncertaintyDistribution.Normal));

            return baseCert with
            {
                ReportTitle = DCCText.From("mCBOR-DCC Conformance Certificate", ISO639LanguageCode.English),
                MeasurementResults = new DCCMeasurementResultList(
                [
                    new DCCMeasurementResult(
                        name: "DC High-Voltage Calibration",
                        results:
                        [
                            new DCCResult("DC Voltage", DCCDataBlock.FromQuantities(DCCQuantity.FromMetrological(mv, "U_DC")))
                        ])
                ])
            };
        }

        #region 1. Canonical DateTime Formatting & Canonical DCC-XML Profile

        [Test]
        public void FormatDateTime_OmitsZeroFractionalTicks_AndTrimsTrailingFractionalZeros()
        {
            var utcZero      = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
            var offsetZero   = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.FromHours(1));
            var utcMillis120 = new DateTimeOffset(2026, 12, 20, 12, 0, 0, 120, TimeSpan.Zero);
            var offsetTicks  = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.FromMinutes(-90)).AddTicks(1234500);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(DSIXmlFormatting.FormatDateTime(utcZero),      Is.EqualTo("2026-12-20T12:00:00Z"));
                Assert.That(DSIXmlFormatting.FormatDateTime(offsetZero),   Is.EqualTo("2026-12-20T12:00:00+01:00"));
                Assert.That(DSIXmlFormatting.FormatDateTime(utcMillis120), Is.EqualTo("2026-12-20T12:00:00.12Z"));
                Assert.That(DSIXmlFormatting.FormatDateTime(offsetTicks),  Is.EqualTo("2026-12-20T12:00:00.12345-01:30"));
            }
        }

        [Test]
        public void CanonicalBodyPreservesForeignNamespacesAndCompactReferences()
        {
            var xml = File.ReadAllText(GetAssetPath("eichrecht_dc_hpc_charger_v3.4.0.xml"), Encoding.UTF8);
            var cert = DigitalCalibrationCertificate.Parse(xml);
            var canonical = cert.ToCanonicalXmlString();
            Assert.That(canonical, Does.Contain("refId=\"qty_u_ref_curve\"/>"));
            Assert.That(canonical, Does.Contain("<evse:ocmfPublicKeyIdentity xmlns:evse="));
            Assert.That(DigitalCalibrationCertificate.FromMcborBytes(cert.ToMcborBytes()).ToCanonicalXmlString(),
                        Is.EqualTo(canonical));
        }

        [Test]
        public void CanonicalEmptyElementsPreserveLiteralTextAndLineEndings()
        {
            var source = File.ReadAllText(GetAssetPath("eichrecht_dc_hpc_charger_v3.4.0.xml"), Encoding.UTF8);
            var xml = source.Replace("DCBM-2026-77801", "A /&gt;B&#xD;&#xA;C", StringComparison.Ordinal);
            var canonical = DigitalCalibrationCertificate.Parse(xml).ToCanonicalXmlString();
            Assert.That(canonical, Does.Contain("refId=\"qty_u_ref_curve\"/>"));
            Assert.That(canonical, Does.Contain("A /&gt;B&#xD;\nC"));
            Assert.That(DigitalCalibrationCertificate.Parse(canonical).ToCanonicalXmlString(), Is.EqualTo(canonical));
        }

        [Test]
        public void ToCanonicalXmlString_EnforcesCompactUtf8Header_AndOptionalSchemaLocationPreservation()
        {
            var minimalText = File.ReadAllText(GetAssetPath("minimal_v3.4.0.xml"), Encoding.UTF8);
            var withLoc     = DigitalCalibrationCertificate.Parse(minimalText, validateSchema: true);
            var withoutLoc  = withLoc with { SchemaLocation = null };

            var canonicalNoLoc   = DigitalCalibrationCertificate.FromMcborBytes(withoutLoc.ToMcborBytes()).ToCanonicalXmlString();
            var canonicalWithLoc = DigitalCalibrationCertificate.FromMcborBytes(withLoc.ToMcborBytes()).ToCanonicalXmlString();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(withoutLoc.SchemaLocation, Is.Null);
                Assert.That(canonicalNoLoc, Does.StartWith(
                    $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><dcc:digitalCalibrationCertificate xmlns:dcc=\"https://ptb.de/dcc\" xmlns:si=\"https://ptb.de/si\" schemaVersion=\"{DCCSchema.SchemaVersion}\">"));
                Assert.That(canonicalNoLoc, Does.Not.Contain("xsi:schemaLocation"));

                Assert.That(withLoc.SchemaLocation, Is.Not.Null.And.Not.Empty);
                Assert.That(canonicalWithLoc, Does.StartWith(
                    $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><dcc:digitalCalibrationCertificate xmlns:dcc=\"https://ptb.de/dcc\" xmlns:si=\"https://ptb.de/si\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:schemaLocation=\"{withLoc.SchemaLocation}\" schemaVersion=\"{DCCSchema.SchemaVersion}\">"));
                Assert.That(DCCSchema.Validate(XDocument.Parse(canonicalNoLoc)).IsValid,   Is.True);
                Assert.That(DCCSchema.Validate(XDocument.Parse(canonicalWithLoc)).IsValid, Is.True);
            }
        }

        #endregion

        #region 2. All Bundled PTB v3.4.0 XML Assets -> mCBOR -> Canonical XML -> mCBOR Determinism

        [TestCaseSource(nameof(AllBundledAssetFileNames))]
        public void AllBundledTestAssets_RoundTripLosslesslyAndDeterministicallyThroughMcborAndCanonicalXml(String fileName)
        {
            var path        = GetAssetPath(fileName);
            var rawXmlText  = File.ReadAllText(path, Encoding.UTF8);
            var originalDoc = XDocument.Parse(rawXmlText, LoadOptions.PreserveWhitespace);
            var cert        = DigitalCalibrationCertificate.Parse(rawXmlText, validateSchema: true);

            // 1. Encode to deterministic mCBOR-DCC bytes (Tag 55799)
            var mcborBytes1 = cert.ToMcborBytes();

            // Verify Self-Described CBOR Tag 55799 (0xd9, 0xd9, 0xf7) header
            Assert.That(mcborBytes1.Length, Is.GreaterThan(16));
            Assert.That(mcborBytes1[0], Is.EqualTo(0xd9));
            Assert.That(mcborBytes1[1], Is.EqualTo(0xd9));
            Assert.That(mcborBytes1[2], Is.EqualTo(0xf7));

            // 2. Decode from mCBOR and emit Canonical DCC-XML
            var decodedCert  = DigitalCalibrationCertificate.FromMcborBytes(mcborBytes1);
            var canonicalXml = decodedCert.ToCanonicalXmlString();

            // 3. Offline PTB DCC v3.4.0 XSD validation on reconstructed Canonical DCC-XML
            var canonicalDoc = XDocument.Parse(canonicalXml, LoadOptions.PreserveWhitespace);
            var xsdCheck     = DCCSchema.Validate(canonicalDoc);

            // 4. Re-encode both decodedCert and re-parsed Canonical XML to mCBOR: must be byte-for-byte identical!
            var mcborBytes2  = decodedCert.ToMcborBytes();
            var reparsedCert = DigitalCalibrationCertificate.Parse(canonicalXml, validateSchema: true);
            var mcborBytes3  = reparsedCert.ToMcborBytes();

            // 5. Verify exact preservation of every <si:value>, <si:valueXMLList>, and <si:unit>
            var si = DCCSchema.SINamespace;
            var origValues      = originalDoc.Descendants(si + "value").Select(e => e.Value.Trim()).ToArray();
            var roundtripValues = canonicalDoc.Descendants(si + "value").Select(e => e.Value.Trim()).ToArray();
            var origLists       = originalDoc.Descendants(si + "valueXMLList").Select(e => e.Value.Trim()).ToArray();
            var roundtripLists  = canonicalDoc.Descendants(si + "valueXMLList").Select(e => e.Value.Trim()).ToArray();
            var origUnits       = originalDoc.Descendants(si + "unit").Select(e => e.Value.Trim()).ToArray();
            var roundtripUnits  = canonicalDoc.Descendants(si + "unit").Select(e => e.Value.Trim()).ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(xsdCheck.IsValid, Is.True, $"{fileName}: {String.Join(Environment.NewLine, xsdCheck.Errors)}");
                Assert.That(mcborBytes2,      Is.EqualTo(mcborBytes1), $"{fileName}: FromMcborBytes -> ToMcborBytes must be byte-identical.");
                Assert.That(mcborBytes3,      Is.EqualTo(mcborBytes1), $"{fileName}: Canonical XML -> Parse -> ToMcborBytes must be byte-identical.");
                Assert.That(roundtripValues,  Is.EqualTo(origValues));
                Assert.That(roundtripLists,   Is.EqualTo(origLists));
                Assert.That(roundtripUnits,   Is.EqualTo(origUnits));
            }
        }

        #endregion

        #region 3. Wire-Format Invariants: Tag 44252, mJSON-DCC, DsiNumber Scale & IEEE-754 Avoidance, ParseAuto

        [Test]
        public void WireFormat_EmitsDirectTag44252_ExactDsiNumberScales_AndCanonicalHalfFloats()
        {
            // Quantity 1: Direct Tag 44252 candidate (800.00 V, k=2, p=0.95, normal)
            var qDirect = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(
                    Value:       800.00m,
                    Unit:        "\\volt",
                    Uncertainty: new DSIExpandedMU(
                        ValueExpandedMU:     0.12m,
                        CoverageFactor:      2m,
                        CoverageProbability: 0.95,
                        Distribution:        "normal"))),
                Name: DCCText.From("DirectTag44252", ISO639LanguageCode.English));

            // Quantity 2: DsiRealMap fallback (carries Label, scale 0: 800m, k=2m, p=0.95)
            var qMapScale0 = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(
                    Value:       800m,
                    Unit:        "\\volt",
                    Label:       "U_nom",
                    Uncertainty: new DSIExpandedMU(
                        ValueExpandedMU:     1m,
                        CoverageFactor:      2m,
                        CoverageProbability: 0.95,
                        Distribution:        "rectangular"))),
                Name: DCCText.From("Scale0", ISO639LanguageCode.English));

            var qMapScale1 = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(800.0m, "\\volt", Label: "U_nom")),
                Name: DCCText.From("Scale1", ISO639LanguageCode.English));

            var qMapScale2 = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(800.00m, "\\volt", Label: "U_nom")),
                Name: DCCText.From("Scale2", ISO639LanguageCode.English));

            var qConstNan = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIConstant(
                    Value:           299792458m,
                    Unit:            "\\metre\\second\\tothe{-1}",
                    ValueStandardMU: 0m,
                    Distribution:    "normal")),
                Name: DCCText.From("ConstC", ISO639LanguageCode.English));

            var qRealNanDof = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(
                    Value:       10.0m,
                    Unit:        "\\volt",
                    Label:       "U_nan_dof",
                    Uncertainty: new DSIStandardMU(
                        ValueStandardMU:  0.01m,
                        DegreesOfFreedom: Double.NaN))));

            var qRealInfDof = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(
                    Value:       10.0m,
                    Unit:        "\\volt",
                    Label:       "U_inf_dof",
                    Uncertainty: new DSIStandardMU(
                        ValueStandardMU:  0.01m,
                        DegreesOfFreedom: Double.PositiveInfinity))));

            var baseCert = LoadMinimalWithMeasuredVoltage();
            var cert = baseCert with
            {
                MeasurementResults = new DCCMeasurementResultList(
                [
                    new DCCMeasurementResult(
                        "Wire-Format Invariants",
                        [
                            new DCCResult("Invariants", DCCDataBlock.FromQuantities(
                                qDirect, qMapScale0, qMapScale1, qMapScale2, qConstNan, qRealNanDof, qRealInfDof))
                        ])
                ])
            };

            var cborRoot = cert.ToMcborValue();
            Assert.That(cborRoot.HasTag(CBORTag.SelfDescribedCBOR), Is.True);

            // Navigate AST to inspect exact CBOR items
            var dataItems = FindMapEntry(
                FindMapEntry(
                    FindMapEntry(cborRoot.UntaggedValue, "measurementResults"),
                    "measurementResults").AsArray()[0],
                "results").AsArray()[0];
            var itemsArray = FindMapEntry(FindMapEntry(dataItems, "data"), "items").AsArray();

            // Item 0: Direct Tag 44252 (#6.44252) without DsiRealMap wrapper
            var item0Val = FindMapEntry(FindMapEntry(itemsArray[0], "quantity"), "value");
            Assert.That(item0Val.HasTag(CBORTag.MetrologicalValue), Is.True, "Standard <si:real> must encode directly as CBOR Tag 44252.");

            // Item 1: DsiRealMap with scale == 0 (800m, k=2m) -> plain CBOR UnsignedInteger, NOT Tag 4!
            // And CoverageProbability = 0.95 (Double) -> exact DecimalFraction #6.4([-2, 95]), NOT IEEE-754 float64!
            var item1Map   = FindMapEntry(FindMapEntry(itemsArray[1], "quantity"), "value");
            var item1Value = FindMapEntry(item1Map, "value");
            var item1Unc   = FindMapEntry(item1Map, "uncertainty");
            var item1K     = FindMapEntry(item1Unc, "coverageFactor");
            var item1Prob  = FindMapEntry(item1Unc, "coverageProbability");

            // Item 2 & 3: 800.0m (#6.4([-1, 8000])) vs 800.00m (#6.4([-2, 80000]))
            var item2Bytes = itemsArray[2].ToByteArray(CBORWriterOptions.Canonical);
            var item3Bytes = itemsArray[3].ToByteArray(CBORWriterOptions.Canonical);

            // Item 5 & 6: NaN -> canonical float16 0xf97e00; +INF -> canonical float16 0xf97c00
            var dofNanBytes = FindMapEntry(FindMapEntry(FindMapEntry(FindMapEntry(itemsArray[5], "quantity"), "value"), "uncertainty"), "degreesOfFreedom")
                                  .ToByteArray(CBORWriterOptions.Canonical);
            var dofInfBytes = FindMapEntry(FindMapEntry(FindMapEntry(FindMapEntry(itemsArray[6], "quantity"), "value"), "uncertainty"), "degreesOfFreedom")
                                  .ToByteArray(CBORWriterOptions.Canonical);

            // mJSON-DCC rendering
            var mjson = cert.ToMcborJsonString(indented: true);

            // Full round-trip preserving exact trailing zeros ("800", "800.0", "800.00")
            var roundtrip = DigitalCalibrationCertificate.FromMcborBytes(cert.ToMcborBytes());
            var rtQuants  = roundtrip.MeasurementResults.EnumerateAllQuantities().ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(item1Value.Kind,                            Is.EqualTo(CBORValueKind.UnsignedInteger));
                Assert.That(item1Value.HasTag(CBORTag.DecimalFraction), Is.False, "scale==0 decimal 800m must NOT emit Tag 4 [0, 800].");
                Assert.That(item1K.Kind,                                Is.EqualTo(CBORValueKind.UnsignedInteger));
                Assert.That(item1Prob.HasTag(CBORTag.DecimalFraction),  Is.True, "Finite Double 0.95 must encode as exact Tag 4 [-2, 95], not IEEE-754 float.");
                Assert.That(item2Bytes,                                 Is.Not.EqualTo(item3Bytes));

                Assert.That(dofNanBytes, Is.EqualTo(ExpectedHalfFloatNaN));
                Assert.That(dofInfBytes, Is.EqualTo(ExpectedHalfFloatPosInf));

                Assert.That(mjson, Does.Contain("mCBOR-DCC"));
                Assert.That(mjson, Does.Contain("(800.00 ±0.12) V, k=2, p=0.95, dist=normal"));

                Assert.That(DSIXmlFormatting.FormatDecimal(((DSIReal) rtQuants[1].Value.DSIQuantityValue!).Value), Is.EqualTo("800"));
                Assert.That(DSIXmlFormatting.FormatDecimal(((DSIReal) rtQuants[2].Value.DSIQuantityValue!).Value), Is.EqualTo("800.0"));
                Assert.That(DSIXmlFormatting.FormatDecimal(((DSIReal) rtQuants[3].Value.DSIQuantityValue!).Value), Is.EqualTo("800.00"));
                Assert.That(Double.IsNaN(((DSIStandardMU) ((DSIReal) rtQuants[5].Value.DSIQuantityValue!).Uncertainty!).DegreesOfFreedom!.Value),              Is.True);
                Assert.That(Double.IsPositiveInfinity(((DSIStandardMU) ((DSIReal) rtQuants[6].Value.DSIQuantityValue!).Uncertainty!).DegreesOfFreedom!.Value), Is.True);
            }
        }

        [Test]
        public void ParseAuto_DetectsUnsignedTag55799_SignedTag98_SelfDescribedTag98_AndUtf8XmlWithOrWithoutBom()
        {
            var cert          = LoadMinimalWithMeasuredVoltage();
            var unsignedMcbor = cert.ToMcborBytes();

            using var ecdsa  = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var signedMcbor  = cert.SignToMcborBytes(ecdsa, signatureId: "auto-sig");
            var taggedSigned = CBORValue.Tagged(CBORTag.SelfDescribedCBOR, CBORValue.Parse(signedMcbor, CBORReaderOptions.Canonical))
                                        .ToByteArray(CBORWriterOptions.Canonical);

            var xmlNoBom   = Encoding.UTF8.GetBytes(cert.ToCanonicalXmlString());
            var xmlWithBom = (Byte[]) [0xEF, 0xBB, 0xBF, .. xmlNoBom];

            var p1 = DigitalCalibrationCertificate.ParseAuto(unsignedMcbor);
            var p2 = DigitalCalibrationCertificate.ParseAuto(signedMcbor);
            var p3 = DigitalCalibrationCertificate.ParseAuto(taggedSigned);
            var p4 = DigitalCalibrationCertificate.ParseAuto(xmlNoBom,   validateXmlSchema: true);
            var p5 = DigitalCalibrationCertificate.ParseAuto(xmlWithBom, validateXmlSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(p1.ToMcborBytes(), Is.EqualTo(unsignedMcbor));
                Assert.That(p2.ToMcborBytes(), Is.EqualTo(unsignedMcbor));
                Assert.That(p3.ToMcborBytes(), Is.EqualTo(unsignedMcbor));
                Assert.That(p4.ToMcborBytes(), Is.EqualTo(unsignedMcbor));
                Assert.That(p5.ToMcborBytes(), Is.EqualTo(unsignedMcbor));
            }
        }

        #endregion

        #region 4. Model Parity: Deprecated RelativeUncertainty, Container References, Locations, Formulas, Custom XML & Full D-SI

        [Test]
        public void ModelParity_DeprecatedRelativeUncertainty_AttributedListContainers_Locations_Formulas_CustomXml_AndAllDsiTypes_RoundTrip()
        {
            var baseCert = DigitalCalibrationCertificate.Parse(File.ReadAllText(GetAssetPath("minimal_v3.4.0.xml"), Encoding.UTF8), validateSchema: true);

            // 1. Repeated interleaved <dcc:location> choices
            var richLoc = new DCCLocation(
            [
                DCCLocationField.FromStreet("Bundesallee"),
                DCCLocationField.FromStreetNo("100"),
                DCCLocationField.FromFurther(DCCRichContent.FromText("Building A")),
                DCCLocationField.FromStreet("Campus Entrance"),
                DCCLocationField.FromPositionCoordinates(new DCCPositionCoordinates(
                    "WGS84",
                    new DSIReal(52.2954m, "\\degree"),
                    new DSIReal(10.4619m, "\\degree"),
                    new DSIReal(82.5m, "\\metre"),
                    "ETRS89",
                    DCCRichContent.FromText("GNSS Survey"),
                    new Uri("https://ptb.de/gnss"),
                    new DCCReferenceAttributes("pos_1"))),
                DCCLocationField.FromCity("Braunschweig"),
                DCCLocationField.FromPostCode("38116"),
                DCCLocationField.FromCountryCode(new ISO3166CountryCode("DE"))
            ]);

            // 2. LaTeX formula with container @id/@refType on <dcc:parameters>, <dcc:domain>, and <dcc:codomain>
            var latexFormula = DCCFormula.FromLatex(
                latex: "y = a \\cdot x + b",
                parameters:
                [
                    new DCCPrimitiveQuantity(DCCQuantityValue.FromDSI(new DSIReal(1.0002m, "\\one")), Name: DCCText.From("a", ISO639LanguageCode.English)),
                    new DCCPrimitiveQuantity(DCCQuantityValue.FromDSI(new DSIReal(-0.005m, "\\volt")), Name: DCCText.From("b", ISO639LanguageCode.English))
                ],
                variables:
                [
                    DCCFormulaVariable.FromDomain(
                        domain:           [new DCCPrimitiveQuantity(DCCQuantityValue.FromDSI(new DSIRealInterval(0m, 100m, "\\volt")))],
                        name:             DCCText.From("x", ISO639LanguageCode.English),
                        domainReferences: new DCCReferenceAttributes("dom_x", null, ["basic_domain"]))
                ],
                codomain:             [new DCCPrimitiveQuantity(DCCQuantityValue.FromDSI(new DSIRealInterval(0m, 100.02m, "\\volt")))],
                references:           new DCCReferenceAttributes("formula_latex"),
                parametersReferences: new DCCReferenceAttributes("params_1", null, ["basic_params"]),
                codomainReferences:   new DCCReferenceAttributes("codom_1",  null, ["basic_codomain"]));

            var uncFormula = DCCFormula.FromLatex(
                latex:                "u_c = 0.0002 \\cdot y",
                codomainUnit:         new DSIUnit("\\volt"),
                references:           new DCCReferenceAttributes("formula_unc"),
                parametersReferences: null,
                codomainReferences:   null);

            // 3. Helper creating distinct xs:ID measurands with container @id/@refType on <dcc:informationSources> & <dcc:measurandSpecifications>
            static DCCMeasurand CreateMeasurand(String suffix) => new(
                Name: DCCText.From("DC Output Voltage", ISO639LanguageCode.English),
                InformationSources:
                [
                    new DCCInformationSource("IEC 61851-23", "IEC-2023", new Uri("https://iec.ch"))
                ],
                MeasurandSpecifications:
                [
                    new DCCMeasurandSpecification(
                        Name:                         DCCText.From("Steady-State Voltage", ISO639LanguageCode.English),
                        InformationSources:           [new DCCInformationSource("PTB Guide 1", "PTB-G1")],
                        InformationSourcesReferences: new DCCReferenceAttributes($"infosrc_inner_{suffix}"))
                ],
                References:                        new DCCReferenceAttributes($"meas_{suffix}"),
                InformationSourcesReferences:      new DCCReferenceAttributes($"infosrc_outer_{suffix}", null, ["basic_info"]),
                MeasurandSpecificationsReferences: new DCCReferenceAttributes($"measspec_{suffix}",      null, ["basic_spec"]));

            // 4. Deprecated <dcc:relativeUncertainty> directly on <dcc:quantity> (Single and XmlList)
            var qDeprecatedSingle = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(500.0m, "\\volt")),
                Name:                          DCCText.From("U_dep_single", ISO639LanguageCode.English),
                RelativeUncertaintyDeprecated: DCCRelativeUncertaintyDeprecated.FromSingle(new DSIReal(0.0002m, "\\one")),
                Measurands:                    [CreateMeasurand("qty")],
                MeasurandsReferences:          new DCCReferenceAttributes("q_meas_container", null, ["basic_measurands"]));

            var qDeprecatedXmlList = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIRealListXmlList([100.0m, 200.0m], [new DSIUnit("\\volt")])),
                Name: DCCText.From("U_dep_list", ISO639LanguageCode.English),
                RelativeUncertaintyDeprecated: DCCRelativeUncertaintyDeprecated.FromXmlList(
                    new DSIRealListXmlList(
                        values: [0.0005m, 0.0004m],
                        units:  [new DSIUnit("\\one")],
                        univariateUncertainties:
                        [
                            new DSIStandardMU(0.00025m, "rectangular", 0.0m, 0.001m, Double.PositiveInfinity, new DSICorrelations([0.25], ["src_2"])),
                            new DSIStandardMU(0.00020m, "rectangular", 0.0m, 0.001m, 50.0)
                        ])));

            // 5. Full D-SI types: DSIRealList with inherited list attributes (inside <si:list> per dcc.xsd),
            //    DSIComplex (polar + ellipsoidal bivariate), DSIHybrid, DSICoverageIntervalMU, DSIRealIntervalXmlList, DSIComplexListXmlList
            var sharedUnc = new DSIExpandedMU(0.02m, 2m, 0.95, "normal");
            var realListInherited = new DSIRealList(
                items:
                [
                    new DSIReal(10.00m, "\\ampere", QuantityKind: DSIQuantityKindPid.QUDTElectricCurrent, SignificantDigit: 4, Uncertainty: sharedUnc),
                    new DSIReal(20.00m, "\\ampere", QuantityKind: DSIQuantityKindPid.QUDTElectricCurrent, SignificantDigit: 4, Uncertainty: sharedUnc)
                ],
                listQuantityKind:          DSIQuantityKindPid.QUDTElectricCurrent,
                listUnit:                  new DSIUnit("\\ampere"),
                listSignificantDigit:      4,
                listUnivariateUncertainty: sharedUnc);

            var cov2x2 = new DSICovarianceMatrix(
            [
                [new DSICovarianceComponent(0.0004m, "\\ohm\\tothe{2}"), new DSICovarianceComponent(0.0001m, "\\ohm\\tothe{2}")],
                [new DSICovarianceComponent(0.0001m, "\\ohm\\tothe{2}"), new DSICovarianceComponent(0.0009m, "\\ohm\\tothe{2}")]
            ]);

            var polarComplex = DSIComplex.FromPolar(
                valueMagnitude:       50.0m,
                valuePhase:           0.5236m,
                unit:                 "\\ohm",
                unitPhase:            "\\radian",
                bivariateUncertainty: new DSIRegionMU(DSIRegionKind.Ellipsoidal, cov2x2, 2.45m, 0.95, "normal"));
            var qComplexPolar = new DCCQuantity(DCCQuantityValue.FromDSI(polarComplex));

            var qHybrid = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIHybrid(
                [
                    new DSIReal(1000.0m, "\\pascal"),
                    new DSIReal(0.01000m, "\\bar")
                ])));

            var qHybridIntervals = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIHybrid(
                [
                    new DSIRealIntervalXmlList([0.0m, 10.0m], [10.0m, 20.0m], [new DSIUnit("\\volt")]),
                    new DSIRealIntervalXmlList([0.0m, 0.01m], [0.01m, 0.02m], [new DSIUnit("\\kilovolt")])
                ])));

            var qCoverageMu = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIReal(
                    Value:       25.00m,
                    Unit:        "\\degreecelsius",
                    Uncertainty: new DSICoverageIntervalMU(
                        ValueStandardMU:     0.05m,
                        IntervalMin:         24.90m,
                        IntervalMax:         25.10m,
                        CoverageProbability: 0.95,
                        Distribution:        "normal"))));

            var qInterval = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIRealInterval(0.0m, 20.0m, "\\volt")));

            var qComplexXmlList = new DCCQuantity(
                DCCQuantityValue.FromDSI(DSIComplexListXmlList.FromCartesian(
                    [1.0m, 2.0m],
                    [-0.1m, -0.2m],
                    [new DSIUnit("\\ohm")],
                    bivariateUncertainty: new DSIRegionMU(DSIRegionKind.Rectangular, cov2x2, 2m, 0.95))));

            var qRecursiveList = new DCCQuantity(
                DCCQuantityValue.FromDSI(new DSIList(
                    children:
                    [
                        realListInherited,
                        new DSIComplexList([polarComplex])
                    ],
                    label: "Recursive Table")));

            // 6. <dcc:byteData>, empty XSD-strict <dcc:xml id="..."/>, and <dcc:comment> (lax foreign namespace + CDATA + comment)
            var customNs   = XNamespace.Get("https://example.org/ptb-custom");
            var emptyXmlEl = new DCCCustomXml(null, new DCCReferenceAttributes("cust_xml_empty"));
            var attachment = new DCCByteData(
                "raw_capture.bin",
                "application/octet-stream",
                [0x00, 0x01, 0xFE, 0xFF, 0x42],
                DCCText.From("Raw Capture", ISO639LanguageCode.English));

            var dataBlock = new DCCDataBlock(
                items:
                [
                    DCCDataItem.FromFormula(latexFormula),
                    DCCDataItem.FromCustomXml(emptyXmlEl),
                    DCCDataItem.FromByteData(attachment),
                    DCCDataItem.FromQuantity(qDeprecatedSingle),
                    DCCDataItem.FromQuantity(qDeprecatedXmlList),
                    DCCDataItem.FromQuantity(qComplexPolar),
                    DCCDataItem.FromQuantity(qHybrid),
                    DCCDataItem.FromQuantity(qHybridIntervals),
                    DCCDataItem.FromQuantity(qCoverageMu),
                    DCCDataItem.FromQuantity(qInterval),
                    DCCDataItem.FromQuantity(qComplexXmlList),
                    DCCDataItem.FromQuantity(qRecursiveList)
                ],
                uncertainties: new DCCUncertaintyList(
                    [DCCUncertaintyEntry.FromFormula(new DCCFormulaUncertainty(uncFormula, 2m, 0.95))],
                    new DCCReferenceAttributes("unc_container_1", null, ["basic_unc"])));

            var existingLab     = baseCert.AdministrativeData.CalibrationLaboratory;
            var existingContact = existingLab.Contact;
            var updatedContact  = new DCCContact(
                existingContact.Name,
                richLoc,
                existingContact.EMail,
                existingContact.Phone,
                existingContact.Fax,
                existingContact.Link,
                existingContact.DescriptionData,
                existingContact.References);
            var updatedLab = new DCCCalibrationLaboratory(
                updatedContact,
                existingLab.CalibrationLaboratoryCode,
                existingLab.CryptElectronicSeal,
                existingLab.CryptElectronicSignature,
                existingLab.CryptElectronicTimeStamp);

            var fullCert = baseCert with
            {
                AdministrativeData = new DCCAdministrativeData(
                    baseCert.AdministrativeData.DccSoftware,
                    baseCert.AdministrativeData.CoreData,
                    baseCert.AdministrativeData.Items,
                    updatedLab,
                    baseCert.AdministrativeData.ResponsiblePersons,
                    baseCert.AdministrativeData.Customer,
                    baseCert.AdministrativeData.RefTypeDefinitions,
                    baseCert.AdministrativeData.Statements),
                MeasurementResults = new DCCMeasurementResultList(
                    measurementResults:
                    [
                        new DCCMeasurementResult(
                            name:                 "Full Model Parity",
                            results:              [new DCCResult("Parity Data", dataBlock)],
                            measurands:           [CreateMeasurand("mr")],
                            measurandsReferences: new DCCReferenceAttributes("mr_meas_container"))
                    ],
                    measurands:           [CreateMeasurand("root")],
                    measurandsReferences: new DCCReferenceAttributes("root_meas_container")),
                Comment  = new DCCComment([
                    new XElement(customNs + "auditTrail",
                        new XAttribute(XNamespace.Xmlns + "cust", customNs.NamespaceName),
                        new XAttribute("channel", "CH1"),
                        new XComment(" preservation check "),
                        new XCData("raw <sensor> & payload"))
                ]),
                Document = attachment
            };

            // Round-trip 1 (Offline XSD-validated): Model -> Canonical XML -> Validate XSD -> Parse -> mCBOR -> FromMcbor -> Canonical XML -> mCBOR
            var canonical1 = fullCert.ToCanonicalXmlString();
            var xsdCheck1  = DCCSchema.Validate(XDocument.Parse(canonical1));
            Assert.That(xsdCheck1.IsValid, Is.True, String.Join(Environment.NewLine, xsdCheck1.Errors));

            var parsedFromXml = DigitalCalibrationCertificate.Parse(canonical1, validateSchema: true);
            var mcbor1        = parsedFromXml.ToMcborBytes();
            var fromMcbor     = DigitalCalibrationCertificate.FromMcborBytes(mcbor1);
            var canonical2    = fromMcbor.ToCanonicalXmlString();
            var mcbor2        = DigitalCalibrationCertificate.Parse(canonical2, validateSchema: true).ToMcborBytes();

            // Round-trip 2: MathML <dcc:mathml> and foreign-element <dcc:xml> (whose foreign XSDs are external to offline dcc.xsd)
            var mathns = XNamespace.Get("http://www.w3.org/1998/Math/MathML");
            var mathChildEl = new XElement(mathns + "math",
                new XAttribute(XNamespace.Xmlns + "m", mathns.NamespaceName),
                new XElement(mathns + "mrow",
                    new XElement(mathns + "mi", "R"),
                    new XElement(mathns + "mo", "="),
                    new XElement(mathns + "mfrac", new XElement(mathns + "mi", "U"), new XElement(mathns + "mi", "I"))));
            var mathmlFormula = DCCFormula.FromMathML(new DCCCustomXml(mathChildEl), references: new DCCReferenceAttributes("formula_mathml"));
            var richCustomXml = new DCCCustomXml(
                new XElement(customNs + "calibrationNote",
                    new XAttribute(XNamespace.Xmlns + "cust", customNs.NamespaceName),
                    new XComment(" custom xml comment "),
                    new XCData("custom <xml> cdata")),
                new DCCReferenceAttributes("cust_xml_rich"));
            var mathAndXmlCert = baseCert with
            {
                MeasurementResults = new DCCMeasurementResultList(
                [
                    new DCCMeasurementResult("MathML & Custom XML",
                    [
                        new DCCResult("Foreign XML", new DCCDataBlock([DCCDataItem.FromFormula(mathmlFormula), DCCDataItem.FromCustomXml(richCustomXml)]))
                    ])
                ])
            };
            var mathXmlCanonical1 = mathAndXmlCert.ToCanonicalXmlString();
            var mathXmlMcbor      = DigitalCalibrationCertificate.Parse(mathXmlCanonical1, validateSchema: false).ToMcborBytes();
            var mathXmlCanonical2 = DigitalCalibrationCertificate.FromMcborBytes(mathXmlMcbor).ToCanonicalXmlString();

            // Check that DSIRealList child <si:real> elements did NOT duplicate list-level <si:unit> or <si:expandedMU>
            var canonicalDoc = XDocument.Parse(canonical2);
            var realListEl   = canonicalDoc.Descendants(DCCSchema.SINamespace + "realList").First();
            var childReals   = realListEl.Elements(DCCSchema.SINamespace + "real").ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(canonical2,        Is.EqualTo(canonical1));
                Assert.That(mcbor2,            Is.EqualTo(mcbor1));
                Assert.That(mathXmlCanonical2, Is.EqualTo(mathXmlCanonical1));
                Assert.That(mathXmlCanonical2, Does.Contain("<m:mfrac><m:mi>U</m:mi><m:mi>I</m:mi></m:mfrac>"));
                Assert.That(mathXmlCanonical2, Does.Contain("<![CDATA[custom <xml> cdata]]>"));
                Assert.That(mathXmlCanonical2, Does.Contain("<!-- custom xml comment -->"));

                Assert.That(fromMcbor.AdministrativeData.CalibrationLaboratory.Contact.Location.Fields.Select(f => f.Kind),
                            Is.EqualTo(richLoc.Fields.Select(f => f.Kind)));
                Assert.That(fromMcbor.MeasurementResults.MeasurandsReferences?.Id,                       Is.EqualTo("root_meas_container"));
                Assert.That(fromMcbor.MeasurementResults.MeasurementResults[0].MeasurandsReferences?.Id, Is.EqualTo("mr_meas_container"));

                var rtItems = fromMcbor.MeasurementResults.MeasurementResults[0].Results[0].Data.Items;
                Assert.That(rtItems[0].Formula!.ParametersReferences?.Id,                               Is.EqualTo("params_1"));
                Assert.That(rtItems[0].Formula!.CodomainReferences?.Id,                                 Is.EqualTo("codom_1"));
                Assert.That(rtItems[0].Formula!.Variables![0].DomainReferences?.Id,                     Is.EqualTo("dom_x"));
                Assert.That(rtItems[1].CustomXml!.References?.Id,                                       Is.EqualTo("cust_xml_empty"));
                Assert.That(rtItems[2].ByteData!.Data,                                                  Is.EqualTo(attachment.Data));
                Assert.That(rtItems[3].Quantity!.RelativeUncertaintyDeprecated?.Single?.Value,          Is.EqualTo(0.0002m));
                Assert.That(rtItems[3].Quantity!.MeasurandsReferences?.Id,                              Is.EqualTo("q_meas_container"));
                Assert.That(rtItems[3].Quantity!.Measurands![0].InformationSourcesReferences?.Id,       Is.EqualTo("infosrc_outer_qty"));
                Assert.That(rtItems[3].Quantity!.Measurands![0].MeasurandSpecificationsReferences?.Id,  Is.EqualTo("measspec_qty"));
                Assert.That(rtItems[4].Quantity!.RelativeUncertaintyDeprecated?.XmlList?.Values,        Is.EqualTo(ExpectedDeprecatedRelList));
                Assert.That(fromMcbor.Comment!.Elements[0].ToString(SaveOptions.DisableFormatting),     Does.Contain("<![CDATA[raw <sensor> & payload]]>"));
                Assert.That(fromMcbor.Comment!.Elements[0].ToString(SaveOptions.DisableFormatting),     Does.Contain("<!-- preservation check -->"));

                // Inherited list attributes suppressed on child <si:real>
                Assert.That(childReals, Has.Length.EqualTo(2));
                Assert.That(childReals[0].Element(DCCSchema.SINamespace + "unit"),       Is.Null);
                Assert.That(childReals[0].Element(DCCSchema.SINamespace + "expandedMU"), Is.Null);
                Assert.That(childReals[0].Attribute("significantDigit"),                 Is.Null);
            }
        }

        #endregion

        #region 5. Signed Canonical XML -> mCBOR -> Canonical XML -> DCCXmlSignature.Verify & Non-Canonical Guard

        [Test]
        public void SignedCanonicalXml_Single_DualHybrid_AndComposite_RoundTripThroughMcborWithValidXmlSignatures()
        {
            var cert         = LoadMinimalWithMeasuredVoltage();
            var canonicalDoc = XDocument.Parse(cert.ToCanonicalXmlString(), LoadOptions.PreserveWhitespace);

            // 1. Single X.509 RSA signature over Canonical DCC-XML
            using var rsa     = RSA.Create(2048);
            var certReq       = new CertificateRequest("CN=PTB Canonical XML Signer, O=PTB, C=DE", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var x509    = certReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
            var signedSingle  = DCCXmlSignature.SignToXmlString(canonicalDoc, x509, signatureId: "xml-sig-single");

            var singleMcbor    = DigitalCalibrationCertificate.Parse(signedSingle, validateSchema: true).ToMcborBytes();
            var singleRestored = DigitalCalibrationCertificate.FromMcborBytes(singleMcbor).ToCanonicalXmlString();
            var singleVerify   = DCCXmlSignature.Verify(singleRestored, x509, validateSchema: true);

            // 2. Dual-Hybrid XML signature (ECDSA P-256 + portable SLH-DSA-SHA2-128f) over Canonical DCC-XML
            using var ecdsa   = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var slh     = DCCSlhDsaKey.GenerateKey(SlhDsaAlgorithm.SlhDsaSha2_128f);
            using var credEc  = DCCSigningCredential.FromECDsa(ecdsa, signatureId: "xml-sig-ec");
            using var credSlh = DCCSigningCredential.FromSlhDsa(slh,   signatureId: "xml-sig-slh");
            var signedDual    = DCCXmlSignature.SignHybridDualToXmlString(
                                    XDocument.Parse(cert.ToCanonicalXmlString(), LoadOptions.PreserveWhitespace),
                                    credEc,
                                    credSlh);

            var dualMcbor    = DigitalCalibrationCertificate.Parse(signedDual, validateSchema: true).ToMcborBytes();
            var dualRestored = DigitalCalibrationCertificate.FromMcborBytes(dualMcbor).ToCanonicalXmlString();
            var dualVerify   = DCCSlhDsaKey.VerifyEmbedded(dualRestored, validateSchema: true, policy: DCCSignaturePolicy.RequireHybrid);

            // 3. Atomic Composite XML signature (MLDsa65WithECDsaP256) over Canonical DCC-XML
            using var compKey = DCCCompositeKey.GenerateKey(CompositeMLDsaAlgorithm.MLDsa65WithECDsaP256);
            using var credCmp = DCCSigningCredential.FromCompositeMLDsa(compKey, signatureId: "xml-sig-comp");
            var signedComp    = DCCXmlSignature.SignToXmlString(
                                    XDocument.Parse(cert.ToCanonicalXmlString(), LoadOptions.PreserveWhitespace),
                                    credCmp);

            var compMcbor    = DigitalCalibrationCertificate.Parse(signedComp, validateSchema: true).ToMcborBytes();
            var compRestored = DigitalCalibrationCertificate.FromMcborBytes(compMcbor).ToCanonicalXmlString();
            var compVerify   = DCCCompositeKey.VerifyEmbedded(compRestored, validateSchema: true, policy: DCCSignaturePolicy.RequireHybrid);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(singleVerify.AllValid,       Is.True, String.Join(Environment.NewLine, singleVerify.Errors));
                Assert.That(singleVerify.SignatureCount, Is.EqualTo(1));

                Assert.That(dualVerify.AllValid,          Is.True, String.Join(Environment.NewLine, dualVerify.Errors));
                Assert.That(dualVerify.SignatureCount,    Is.EqualTo(2));
                Assert.That(dualVerify.IsHybridProtected, Is.True);

                Assert.That(compVerify.AllValid,          Is.True, String.Join(Environment.NewLine, compVerify.Errors));
                Assert.That(compVerify.SignatureCount,    Is.EqualTo(1));
                Assert.That(compVerify.IsHybridProtected, Is.True);
            }
        }

        [Test]
        public void NonCanonicalPrettyPrintedSignedXml_ThrowsOnToMcborBytes_UnlessStripFlagIsTrue()
        {
            var cert = LoadMinimalWithMeasuredVoltage();
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var cred  = DCCSigningCredential.FromECDsa(ecdsa, signatureId: "non-canonical-sig");

            // Sign pretty-printed indented XML (SaveOptions.None) so Exclusive-C14N digest covers indentation whitespace
            var prettyUnsignedXml = cert.ToXmlString(SaveOptions.None);
            var prettySignedXml   = DCCXmlSignature.AppendSignatureToXmlString(prettyUnsignedXml, cred);
            var parsedPretty      = DigitalCalibrationCertificate.Parse(prettySignedXml, validateSchema: true);

            Assert.That(DCCXmlSignature.Verify(prettySignedXml, ecdsa, validateSchema: true).AllValid, Is.True);
            Assert.That(parsedPretty.HasNonCanonicalXmlSignatures, Is.True);
            Assert.Throws<InvalidOperationException>(() => parsedPretty.ToMcborBytes());

            var strippedBytes = parsedPretty.ToMcborBytes(stripNonCanonicalXmlSignatures: true);
            var restored      = DigitalCalibrationCertificate.FromMcborBytes(strippedBytes);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(restored.Signatures, Is.Empty);
                Assert.That(DCCSchema.Validate(XDocument.Parse(restored.ToCanonicalXmlString())).IsValid, Is.True);
            }
        }

        #endregion

        #region 6. Native COSE_Sign (Tag 98) mCBOR Multi-Signatures: Classical, EdDSA, PQC, Hybrid, Composite & Adversarial

        [Test]
        public void McborSignature_BindsCertificateBeforeSigningAndChecksCoSignerHeaders()
        {
            var dcc = LoadMinimalWithMeasuredVoltage();
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var now = DateTimeOffset.UtcNow;
            using var leaf = new CertificateRequest("CN=Lab", key, HashAlgorithmName.SHA256)
                .CreateSelfSigned(now.AddMinutes(-1), now.AddDays(1));
            using var wrong = DCCSigningCredential.FromECDsa(other, leaf);
            Assert.Throws<ArgumentException>(() => DCCMcborSignature.Sign(dcc, wrong));

            using var signer = DCCSigningCredential.FromECDsa(key, leaf);
            var signed = DCCMcborSignature.Sign(dcc, signer);
            var message = CBORValue.Parse(signed, CBORReaderOptions.Canonical).UntaggedValue.AsArray();
            var entry = message[3].AsArray().Single().AsArray();
            var headers = CBORValue.Parse(entry[0].AsBytes(), CBORReaderOptions.Canonical).AsMap();
            Assert.That(headers.Single(h => h.Key.TryGetInt64(out var n) && n == 33).Value.AsBytes(), Is.EqualTo(leaf.RawData));
            Assert.That(entry[1].AsMap().Any(h => h.Key.TryGetInt64(out var n) && n == 33), Is.False);
            Assert.That(DCCMcborSignature.Verify(signed).KeyTrust, Is.EqualTo(DCCKeyTrust.Untrusted));
            var pair = DCCMcborSignature.AppendSignature(signed, signer);
            Assert.That(DCCMcborSignature.Verify(pair, key).Authenticated, Is.True);

            // The extra header contains the original leaf, so a key-only check would succeed.
            var duplicate = CBORValue.FromMap([new(CBORValue.FromInt64(33), CBORValue.FromBytes(leaf.RawData))]);
            var slot = CBORValue.FromArray([entry[0], duplicate, entry[2]]);
            var ambiguous = CBORValue.Tagged(CBORTag.COSESign, CBORValue.FromArray([
                message[0], message[1], message[2], CBORValue.FromArray([slot])
            ])).ToByteArray(CBORWriterOptions.Canonical);
            Assert.That(DCCMcborSignature.Verify(ambiguous, key).AllValid, Is.False);
            Assert.Throws<FormatException>(() => DCCMcborSignature.AppendSignature(ambiguous, signer));
        }

        [TestCase(-16)]
        [TestCase(-43)]
        [TestCase(-44)]
        public void McborSignature_VerifiesThumbprintOverExactLeafDer(Int32 algorithm)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var now = DateTimeOffset.UtcNow;
            using var leaf = new CertificateRequest("CN=Lab", key, HashAlgorithmName.SHA256)
                .CreateSelfSigned(now.AddMinutes(-1), now.AddDays(1));
            using var replacement = new CertificateRequest("CN=Other", key, HashAlgorithmName.SHA256)
                .CreateSelfSigned(now.AddMinutes(-1), now.AddDays(1));
            var hash = algorithm switch
            {
                -16 => SHA256.HashData(leaf.RawData),
                -43 => SHA384.HashData(leaf.RawData),
                _   => SHA512.HashData(leaf.RawData)
            };
            var payload = CBORValue.FromBytes(LoadMinimalWithMeasuredVoltage().ToMcborBytes());
            var body = CBORValue.FromBytes(CBORValue.FromMap([
                new(CBORValue.FromInt64(3), CBORValue.FromText(DCCMcborSignature.ContentType))
            ]).ToByteArray(CBORWriterOptions.Canonical));

            Byte[] Sign(X509Certificate2 presented, Boolean bind)
            {
                var headers = new List<KeyValuePair<CBORValue, CBORValue>>
                {
                    new(CBORValue.FromInt64(1), CBORValue.FromInt64(-7))
                };
                if (bind)
                    headers.Add(new(CBORValue.FromInt64(34),
                        CBORValue.FromArray([CBORValue.FromInt64(algorithm), CBORValue.FromBytes(hash)])));
                var protectedBytes = CBORValue.FromBytes(CBORValue.FromMap(headers).ToByteArray(CBORWriterOptions.Canonical));
                var input = CBORValue.FromArray([
                    CBORValue.FromText("Signature"), body, protectedBytes, CBORValue.FromBytes([]), payload
                ]).ToByteArray(CBORWriterOptions.Canonical);
                var signature = key.SignData(input, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
                var chain = CBORValue.FromMap([new(CBORValue.FromInt64(33), CBORValue.FromBytes(presented.RawData))]);
                var slot = CBORValue.FromArray([protectedBytes, chain, CBORValue.FromBytes(signature)]);
                return CBORValue.Tagged(CBORTag.COSESign, CBORValue.FromArray([
                    body, CBORValue.FromMap([]), payload, CBORValue.FromArray([slot])
                ])).ToByteArray(CBORWriterOptions.Canonical);
            }

            Assert.That(DCCMcborSignature.Verify(Sign(leaf, true), key).Authenticated, Is.True);
            Assert.That(DCCMcborSignature.Verify(Sign(replacement, true), key).AllValid, Is.False);
            Assert.That(DCCMcborSignature.Verify(Sign(leaf, false), key).AllValid, Is.False);
        }

        [Test]
        public void McborSignature_ClassicalEcdsa_RsaPkcs1AndPss_Ed25519AndEd448_AndX509Chain_SignAndVerify()
        {
            var cert = LoadMinimalWithMeasuredVoltage();

            // 1. ECDSA P-256 (-7), P-384 (-35), P-521 (-36)
            using var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            using var p521 = ECDsa.Create(ECCurve.NamedCurves.nistP521);

            var s256 = cert.SignToMcborBytes(p256, signatureId: "ec-256");
            var s384 = cert.SignToMcborBytes(p384, signatureId: "ec-384");
            var s521 = cert.SignToMcborBytes(p521, signatureId: "ec-521");

            var v256 = DCCMcborSignature.Verify(s256, p256);
            var v384 = DCCMcborSignature.Verify(s384, p384);
            var v521 = DCCMcborSignature.Verify(s521, p521);

            // 2. RSA PKCS#1 v1.5 (-257) and RSASSA-PSS (-38 SHA-384) + X.509 certificate (33: x5chain)
            using var rsa  = RSA.Create(2048);
            var req        = new CertificateRequest("CN=PTB mCBOR RSA Seal, O=PTB, C=DE", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var x509 = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));

            var sRsaCert = cert.SignToMcborBytes(x509, signatureId: "rsa-x509");
            var vRsaCert = DCCMcborSignature.Verify(sRsaCert, x509);
            var vRsaEmb  = DCCMcborSignature.Verify(sRsaCert);

            // Spoofed unprotected x5chain (33) certificate with different RSA key MUST fail even when trusted signer cert is supplied
            using var spoofRsa  = RSA.Create(2048);
            var spoofReq        = new CertificateRequest("CN=Spoofed Unprotected Cert", spoofRsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var spoofX509 = spoofReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
            var rsaCoseArr      = CBORValue.Parse(sRsaCert, CBORReaderOptions.Canonical).UntaggedValue.AsArray();
            var rsaSig0         = rsaCoseArr[3].AsArray()[0].AsArray();
            var spoofedEnv      = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([
                    rsaCoseArr[0],
                    rsaCoseArr[1],
                    rsaCoseArr[2],
                    CBORValue.FromArray([
                        CBORValue.FromArray([
                            rsaSig0[0],
                            CBORValue.FromMap([new(CBORValue.FromInt64(33), CBORValue.FromBytes(spoofX509.RawData))]),
                            rsaSig0[2]
                        ])
                    ])
                ])).ToByteArray(CBORWriterOptions.Canonical);
            var vRsaSpoofTrusted = DCCMcborSignature.Verify(spoofedEnv, x509);

            using var rsaPssCred = DCCSigningCredential.FromRSA(rsa, HashAlgorithmName.SHA384, RSASignaturePadding.Pss, signatureId: "rsa-pss-384");
            var sRsaPss = DCCMcborSignature.Sign(cert, rsaPssCred);
            var vRsaPss = DCCMcborSignature.Verify(sRsaPss, rsa);

            // 3. Portable Ed25519 & Ed448 (-8) + PKCS#8 / SPKI roundtrip
            using var ed25519         = DCCPortableEdDsa.GenerateKey(DCCEdDsaAlgorithm.Ed25519);
            using var ed448           = DCCPortableEdDsa.GenerateKey(DCCEdDsaAlgorithm.Ed448);
            using var ed25519Reloaded = DCCPortableEdDsa.ImportPkcs8PrivateKey(ed25519.ExportPkcs8PrivateKey());

            var sEd25519 = cert.SignToMcborBytes(ed25519Reloaded, signatureId: "ed25519-key");
            var sEd448   = cert.SignToMcborBytes(ed448,           signatureId: "ed448-key");

            var vEd25519Trusted  = DCCMcborSignature.Verify(sEd25519, ed25519);
            var vEd25519Embedded = DCCPortableEdDsa.VerifyEmbeddedMcbor(sEd25519);
            var vEd448Embedded   = DCCCompositeKey.VerifyEmbeddedMcbor(sEd448);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(v256.AllValid && v256.Signatures[0].AlgorithmId == "-7"  && v256.Signatures[0].KeyId == "ec-256", Is.True);
                Assert.That(v384.AllValid && v384.Signatures[0].AlgorithmId == "-35" && v384.Signatures[0].KeyId == "ec-384", Is.True);
                Assert.That(v521.AllValid && v521.Signatures[0].AlgorithmId == "-36" && v521.Signatures[0].KeyId == "ec-521", Is.True);

                Assert.That(vRsaCert.AllValid,                          Is.True);
                Assert.That(vRsaCert.Signatures[0].AlgorithmId,         Is.EqualTo("-257"));
                Assert.That(vRsaCert.SignerSubjects,                    Has.Some.Contains("CN=PTB mCBOR RSA Seal"));
                Assert.That(vRsaEmb.AllValid,                           Is.True);
                Assert.That(vRsaSpoofTrusted.AllValid,                  Is.False);
                Assert.That(vRsaSpoofTrusted.SignerSubjects,            Is.Empty);

                Assert.That(vRsaPss.AllValid,                           Is.True);
                Assert.That(vRsaPss.Signatures[0].AlgorithmId,          Is.EqualTo("-38"));

                Assert.That(vEd25519Trusted.AllValid,                   Is.True);
                Assert.That(vEd25519Trusted.Signatures[0].AlgorithmId,  Is.EqualTo("-8"));
                Assert.That(vEd25519Embedded.AllValid,                  Is.True);
                Assert.That(vEd448Embedded.AllValid,                    Is.True);
                Assert.That(vEd25519Embedded.Certificate?.ToMcborBytes(), Is.EqualTo(cert.ToMcborBytes()));
            }
        }

        [Test]
        public void McborSignature_PostQuantum_DualHybrid_AndMultiPartyAppendSignature_PreservePayloadVerbatim()
        {
            var cert            = LoadMinimalWithMeasuredVoltage();
            var expectedPayload = cert.ToMcborBytes();

            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var slh   = DCCSlhDsaKey.GenerateKey(SlhDsaAlgorithm.SlhDsaSha2_128f);
            using var ed    = DCCPortableEdDsa.GenerateKey(DCCEdDsaAlgorithm.Ed25519);

            using var credEc  = DCCSigningCredential.FromECDsa(ecdsa, signatureId: "lab-ecdsa");
            using var credSlh = DCCSigningCredential.FromSlhDsa(slh,   signatureId: "ptb-slh");
            using var credEd  = DCCSigningCredential.FromEdDsa(ed,    signatureId: "auditor-ed25519");

            // 1. Dual-Hybrid signing (Classical + PQC)
            var dualSigned = cert.SignHybridDualToMcborBytes(credEc, credSlh);

            // 2. Append 3rd co-signature without re-encoding payload
            var tripleSigned = DCCMcborSignature.AppendSignature(dualSigned, credEd);

            // Extract inner payload bytes from both envelopes and assert byte-identity
            var dualPayload   = CBORValue.Parse(dualSigned,   CBORReaderOptions.Canonical).UntaggedValue.AsArray()[2].AsBytes();
            var triplePayload = CBORValue.Parse(tripleSigned, CBORReaderOptions.Canonical).UntaggedValue.AsArray()[2].AsBytes();

            using var vkEc  = DCCVerificationKey.FromECDsa(ecdsa);
            using var vkSlh = DCCVerificationKey.FromSlhDsa(slh);
            using var vkEd  = DCCVerificationKey.FromEdDsa(ed);

            var trustedResult  = DCCMcborSignature.Verify(tripleSigned, [vkEc, vkSlh, vkEd], DCCSignaturePolicy.RequireHybrid);
            var embeddedResult = DCCCompositeKey.VerifyEmbeddedMcbor(tripleSigned, policy: DCCSignaturePolicy.RequireHybrid);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dualPayload,                      Is.EqualTo(expectedPayload));
                Assert.That(triplePayload,                    Is.EqualTo(expectedPayload));
                Assert.That(trustedResult.AllValid,           Is.True, String.Join(Environment.NewLine, trustedResult.Errors));
                Assert.That(trustedResult.SignatureCount,     Is.EqualTo(3));
                Assert.That(trustedResult.IsQuantumResistant, Is.True);
                Assert.That(trustedResult.IsHybridProtected,  Is.True);
                Assert.That(embeddedResult.AllValid,          Is.True, String.Join(Environment.NewLine, embeddedResult.Errors));
            }

            // Also test native NIST FIPS 204 ML-DSA (-48 / -49 / -50) when supported by runtime
            if (MLDsa.IsSupported)
            {
                using var mldsa65 = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
                var mlSigned      = cert.SignToMcborBytes(mldsa65, signatureId: "mldsa-65");
                var mlVerified    = DCCMcborSignature.Verify(mlSigned, mldsa65, DCCSignaturePolicy.RequirePostQuantum);
                var mlHybridFail  = DCCMcborSignature.Verify(mlSigned, mldsa65, DCCSignaturePolicy.RequireHybrid);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(mlVerified.AllValid,                  Is.True);
                    Assert.That(mlVerified.Signatures[0].AlgorithmId, Is.EqualTo("-49"));
                    Assert.That(mlVerified.IsQuantumResistant,        Is.True);
                    Assert.That(mlHybridFail.AllValid,                Is.False, "Pure PQC alone must not satisfy RequireHybrid.");
                }
            }
        }

        [Test]
        public void McborSignature_CompositeMLDsaProfiles_AndMinus58AliasForMlDsa44Ed25519_SignAndVerify()
        {
            var cert = LoadMinimalWithMeasuredVoltage();

            CompositeMLDsaAlgorithm[] profiles =
            [
                CompositeMLDsaAlgorithm.MLDsa44WithEd25519,
                CompositeMLDsaAlgorithm.MLDsa65WithECDsaP256,
                CompositeMLDsaAlgorithm.MLDsa65WithRSA3072Pss,
                CompositeMLDsaAlgorithm.MLDsa87WithEd448
            ];

            foreach (var alg in profiles)
            {
                using var compKey = DCCCompositeKey.GenerateKey(alg, CompositeSignatureProvider.Portable);
                var signed        = cert.SignToMcborBytes(compKey, signatureId: "comp-sig");

                var trusted  = DCCMcborSignature.Verify(signed, compKey, DCCSignaturePolicy.RequireHybrid);
                var embedded = DCCCompositeKey.VerifyEmbeddedMcbor(signed, CompositeSignatureProvider.Portable, DCCSignaturePolicy.RequireHybrid);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(trusted.AllValid,          Is.True, $"{alg.Name} (trusted): {String.Join("; ", trusted.Errors)}");
                    Assert.That(trusted.IsHybridProtected, Is.True);
                    Assert.That(embedded.AllValid,         Is.True, $"{alg.Name} (embedded): {String.Join("; ", embedded.Errors)}");
                }
            }

            // Verify provisional integer COSE alg = -58 alias acceptance for mldsa44-ed25519-sha512
            using var comp44Ed  = DCCCompositeKey.GenerateKey(CompositeMLDsaAlgorithm.MLDsa44WithEd25519, CompositeSignatureProvider.Portable);
            var payloadBytes    = cert.ToMcborBytes();
            var bodyProtected   = CBORValue.FromMap([new(CBORValue.FromInt64(3), CBORValue.FromText(DCCMcborSignature.ContentType))])
                                           .ToByteArray(CBORWriterOptions.Canonical);
            var signProtected58 = CBORValue.FromMap([new(CBORValue.FromInt64(1), CBORValue.FromInt64(-58))])
                                           .ToByteArray(CBORWriterOptions.Canonical);
            var sigStructure58  = CBORValue.FromArray([
                                      CBORValue.FromText("Signature"),
                                      CBORValue.FromBytes(bodyProtected),
                                      CBORValue.FromBytes(signProtected58),
                                      CBORValue.FromBytes([]),
                                      CBORValue.FromBytes(payloadBytes)
                                  ]).ToByteArray(CBORWriterOptions.Canonical);
            var rawSig58        = comp44Ed.SignData(sigStructure58);
            var envelope58      = CBORValue.Tagged(
                                      CBORTag.COSESign,
                                      CBORValue.FromArray([
                                          CBORValue.FromBytes(bodyProtected),
                                          CBORValue.FromMap(Array.Empty<KeyValuePair<CBORValue, CBORValue>>()),
                                          CBORValue.FromBytes(payloadBytes),
                                          CBORValue.FromArray([
                                              CBORValue.FromArray([
                                                  CBORValue.FromBytes(signProtected58),
                                                  CBORValue.FromMap([new(CBORValue.FromText("spki"), CBORValue.FromBytes(comp44Ed.ExportSubjectPublicKeyInfo()))]),
                                                  CBORValue.FromBytes(rawSig58)
                                              ])
                                          ])
                                      ])).ToByteArray(CBORWriterOptions.Canonical);

            var verify58 = DCCCompositeKey.VerifyEmbeddedMcbor(envelope58, CompositeSignatureProvider.Portable, DCCSignaturePolicy.RequireHybrid);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(verify58.AllValid,                  Is.True, String.Join("; ", verify58.Errors));
                Assert.That(verify58.Signatures[0].AlgorithmId, Is.EqualTo("-58"));
                Assert.That(verify58.Signatures[0].Family,      Is.EqualTo(DCCSignatureFamily.HybridComposite));
            }
        }

        [Test]
        public void McborSignature_AdversarialTampering_WrongKey_StrippedHybrid_UnprotectedAlg_AndNonDeterministicCbor_AreRejected()
        {
            var cert800_00 = LoadMinimalWithMeasuredVoltage(800.00m);
            var cert800_0  = LoadMinimalWithMeasuredVoltage(800.0m);
            var cert800_01 = LoadMinimalWithMeasuredVoltage(800.01m);

            using var ecdsa1 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var ecdsa2 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var slh    = DCCSlhDsaKey.GenerateKey(SlhDsaAlgorithm.SlhDsaSha2_128f);

            using var credEc  = DCCSigningCredential.FromECDsa(ecdsa1, signatureId: "ec-1");
            using var credSlh = DCCSigningCredential.FromSlhDsa(slh,    signatureId: "slh-1");

            var signedDual = cert800_00.SignHybridDualToMcborBytes(credEc, credSlh);
            var coseArr    = CBORValue.Parse(signedDual, CBORReaderOptions.Canonical).UntaggedValue.AsArray();

            // 1. Wrong trusted key
            var wrongKeyCheck = DCCMcborSignature.Verify(cert800_00.SignToMcborBytes(ecdsa1), ecdsa2);

            // 2. External AAD mismatch
            var aadSigned   = DCCMcborSignature.Sign(cert800_00, credEc, "ptb-context-v1"u8);
            var aadValid    = DCCMcborSignature.Verify(aadSigned, ecdsa1, externalAad: "ptb-context-v1"u8);
            var aadMismatch = DCCMcborSignature.Verify(aadSigned, ecdsa1, externalAad: "ptb-context-v2"u8);

            // 3. Tampered Tag-44252 value (800.00 -> 800.01) AND tampered decimal scale (800.00 -> 800.0)
            var tamperedValueEnv = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([coseArr[0], coseArr[1], CBORValue.FromBytes(cert800_01.ToMcborBytes()), coseArr[3]]))
                .ToByteArray(CBORWriterOptions.Canonical);

            var tamperedScaleEnv = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([coseArr[0], coseArr[1], CBORValue.FromBytes(cert800_0.ToMcborBytes()), coseArr[3]]))
                .ToByteArray(CBORWriterOptions.Canonical);

            var tamperedValueCheck = DCCCompositeKey.VerifyEmbeddedMcbor(tamperedValueEnv);
            var tamperedScaleCheck = DCCCompositeKey.VerifyEmbeddedMcbor(tamperedScaleEnv);

            // 4. Downgrade attack: strip PQC signature from Dual-Hybrid COSE_Sign leaving only Classical ECDSA
            var strippedToClassicalEnv = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([
                    coseArr[0],
                    coseArr[1],
                    coseArr[2],
                    CBORValue.FromArray([coseArr[3].AsArray()[0]])
                ])).ToByteArray(CBORWriterOptions.Canonical);

            var strippedHybridCheck = DCCCompositeKey.VerifyEmbeddedMcbor(strippedToClassicalEnv, policy: DCCSignaturePolicy.RequireHybrid);
            var strippedPqcCheck    = DCCCompositeKey.VerifyEmbeddedMcbor(strippedToClassicalEnv, policy: DCCSignaturePolicy.RequirePostQuantum);

            // 5. 'alg' (label 1) injected into unprotected header MUST be rejected
            var firstSigArr = coseArr[3].AsArray()[0].AsArray();
            var unprotWithAlgEntries = new List<KeyValuePair<CBORValue, CBORValue>>(firstSigArr[1].AsMap())
            {
                new(CBORValue.FromInt64(1), CBORValue.FromInt64(-7))
            };
            var unprotAlgEnv = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([
                    coseArr[0],
                    coseArr[1],
                    coseArr[2],
                    CBORValue.FromArray([
                        CBORValue.FromArray([firstSigArr[0], CBORValue.FromMap(unprotWithAlgEntries), firstSigArr[2]])
                    ])
                ])).ToByteArray(CBORWriterOptions.Canonical);

            var unprotAlgCheck = DCCMcborSignature.Verify(unprotAlgEnv, ecdsa1);

            // 6. Non-deterministic CBOR rejection (wrap signed COSE_Sign array with non-minimal 4-byte Tag 98: 0xda 0x00 0x00 0x00 0x62)
            Assert.That(signedDual[0], Is.EqualTo(0xd8));
            Assert.That(signedDual[1], Is.EqualTo(0x62));
            Byte[] nonDeterministicSigned = [0xda, 0x00, 0x00, 0x00, 0x62, .. signedDual[2..]];
            var nonDetVerify = DCCMcborSignature.Verify(nonDeterministicSigned);

            // Non-deterministic unsigned Tag 55799 (4-byte tag 0xda 0x00 0x00 0xd9 0xf7 instead of 3-byte 0xd9 0xd9 0xf7)
            var unsignedCanonical = cert800_00.ToMcborBytes();
            Byte[] nonDeterministicUnsigned = [0xda, 0x00, 0x00, 0xd9, 0xf7, .. unsignedCanonical[3..]];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(wrongKeyCheck.AllValid,       Is.False);
                Assert.That(wrongKeyCheck.Certificate,    Is.Null);

                Assert.That(aadValid.AllValid,            Is.True);
                Assert.That(aadMismatch.AllValid,         Is.False);

                Assert.That(tamperedValueCheck.AllValid,  Is.False);
                Assert.That(tamperedScaleCheck.AllValid,  Is.False, "Changing 800.00 to 800.0 inside Tag 44252 MUST invalidate COSE signature.");

                Assert.That(strippedHybridCheck.AllValid, Is.False);
                Assert.That(strippedHybridCheck.Errors,   Has.Some.Contains("RequireHybrid"));
                Assert.That(strippedPqcCheck.AllValid,    Is.False);
                Assert.That(strippedPqcCheck.Errors,      Has.Some.Contains("RequirePostQuantum"));

                Assert.That(unprotAlgCheck.AllValid,      Is.False);
                Assert.That(unprotAlgCheck.Errors,        Has.Some.Contains("MUST NOT appear in unprotected headers"));

                Assert.That(nonDetVerify.AllValid,        Is.False);
                Assert.Throws<CBORException>(() => DigitalCalibrationCertificate.FromMcborBytes(nonDeterministicUnsigned));
            }
        }

        [Test]
        public async Task AsyncStreamMcbor_And_PreHashPostQuantum_CoseSign_RoundTrip()
        {
            var cert = DigitalCalibrationCertificate.Parse(File.ReadAllText(GetAssetPath("gp_temperature_its90_prt_v3.4.0.xml"), Encoding.UTF8), validateSchema: true);

            using var ms = new MemoryStream();
            await cert.SaveMcborAsync(ms);
            ms.Position = 0;
            var loaded = await DigitalCalibrationCertificate.LoadMcborAsync(ms);

            using var hashMl  = DCCMLDsaKey.GenerateHashKey(MLDsaAlgorithm.MLDsa65, MLDsaSignatureProvider.Portable);
            using var hashSlh = DCCSlhDsaKey.GenerateHashKey(SlhDsaAlgorithm.SlhDsaSha2_128f, SlhDsaSignatureProvider.Portable);

            var signedHashMl  = loaded.SignToMcborBytes(hashMl, signatureId: "kid-hml65");
            var signedHashSlh = loaded.SignToMcborBytes(hashSlh, signatureId: "kid-hslh128f");

            using var signedStream = new MemoryStream(signedHashMl);
            var autoParsed = await DigitalCalibrationCertificate.ParseAutoAsync(signedStream);

            using var pubHashMl  = DCCMLDsaKey.ImportHashSubjectPublicKeyInfo(hashMl.ExportSubjectPublicKeyInfo(), MLDsaSignatureProvider.Portable);
            using var pubHashSlh = DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo(hashSlh.ExportSubjectPublicKeyInfo(), SlhDsaSignatureProvider.Portable);

            var verMl      = DCCMcborSignature.Verify(signedHashMl, pubHashMl, DCCSignaturePolicy.RequirePostQuantum);
            var verMlEmb   = DCCMLDsaKey.VerifyEmbeddedMcbor(signedHashMl, MLDsaSignatureProvider.Portable, DCCSignaturePolicy.RequirePostQuantum);
            var verSlh     = DCCMcborSignature.Verify(signedHashSlh, pubHashSlh, DCCSignaturePolicy.RequirePostQuantum);
            var verSlhEmb  = DCCSlhDsaKey.VerifyEmbeddedMcbor(signedHashSlh, SlhDsaSignatureProvider.Portable, DCCSignaturePolicy.RequirePostQuantum);
            var crossWrong = DCCMcborSignature.Verify(signedHashMl, pubHashSlh, DCCSignaturePolicy.RequirePostQuantum);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(loaded.ToCanonicalXmlString(),     Is.EqualTo(cert.ToCanonicalXmlString()));
                Assert.That(autoParsed.ToCanonicalXmlString(), Is.EqualTo(cert.ToCanonicalXmlString()));
                Assert.That(verMl.AllValid,                    Is.True, String.Join("; ", verMl.Errors));
                Assert.That(verMl.IsQuantumResistant,          Is.True);
                Assert.That(verMl.Signatures[0].AlgorithmId,   Is.EqualTo("hash-ml-dsa-65-with-sha512"));
                Assert.That(verMlEmb.AllValid,                 Is.True, String.Join("; ", verMlEmb.Errors));
                Assert.That(verSlh.AllValid,                   Is.True, String.Join("; ", verSlh.Errors));
                Assert.That(verSlh.IsQuantumResistant,         Is.True);
                Assert.That(verSlh.Signatures[0].AlgorithmId,  Is.EqualTo("hash-slh-dsa-sha2-128f-with-sha256"));
                Assert.That(verSlhEmb.AllValid,                Is.True, String.Join("; ", verSlhEmb.Errors));
                Assert.That(crossWrong.AllValid,               Is.False);
            }
        }

        #endregion

        private static CBORValue FindMapEntry(CBORValue mapValue, String key)
        {
            Assert.That(mapValue.Kind, Is.EqualTo(CBORValueKind.Map));
            foreach (var (k, v) in mapValue.AsMap())
            {
                if (k.Kind == CBORValueKind.TextString && String.Equals(k.AsText(), key, StringComparison.Ordinal))
                    return v;
            }
            Assert.Fail($"Expected CBOR map key '{key}' was not found.");
            return default!;
        }
    }

}
