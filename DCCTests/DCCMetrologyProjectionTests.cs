using System.Globalization;
using System.Text;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCMetrologyProjectionTests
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

        // All 13 cross-implementation golden CBOR Tag 44252 (0xACDC) vectors shared with DCC.TS & DCCConformanceTests
        private static IEnumerable<TestCaseData> GoldenMcborConformanceVectors()
        {
            yield return new TestCaseData("800.00",                         @"\volt",       "d9acdc82c482211a0001388005").SetName("GoldenMcbor_DcVoltage");
            yield return new TestCaseData("-12.3450",                       @"\ampere",     "d9acdc82c482233a0001e23904").SetName("GoldenMcbor_ReverseCurrent");
            yield return new TestCaseData("0.000",                          @"\ampere",     "d9acdc82c482220004").SetName("GoldenMcbor_ZeroCurrent");
            yield return new TestCaseData("1456.70",                        @"\watt",       "d9acdc82c482211a0002390603").SetName("GoldenMcbor_ActivePower");
            yield return new TestCaseData("22.50",                          @"\kilo\watt",  "d9acdc83c482211908ca0303").SetName("GoldenMcbor_Kilowatt");
            yield return new TestCaseData("49.9999",                        @"\hertz",      "d9acdc82c482231a0007a11f09").SetName("GoldenMcbor_Frequency");
            yield return new TestCaseData("0.0100",                         @"\ohm",        "d9acdc82c4822318640e").SetName("GoldenMcbor_Resistance");
            yield return new TestCaseData("293.150",                        @"\kelvin",     "d9acdc82c482221a0004791e11").SetName("GoldenMcbor_Temperature");
            yield return new TestCaseData("3600.00",                        @"\second",     "d9acdc82c482211a00057e4008").SetName("GoldenMcbor_Duration");
            yield return new TestCaseData("1.2300",                         @"\metre",      "d9acdc82c4822319300c0f").SetName("GoldenMcbor_Length");
            yield return new TestCaseData("-0.007",                         @"\milli\volt", "d9acdc83c48222260522").SetName("GoldenMcbor_MilliVolt");
            yield return new TestCaseData("9007199254740993.00",            @"\volt",       "d9acdc82c482211b0c8000000000006405").SetName("GoldenMcbor_BeyondJsSafeInteger");
            yield return new TestCaseData("0.0000000000000000000000000001", @"\ampere",     "d9acdc82c482381b0104").SetName("GoldenMcbor_SmallCurrent1eMinus28");
        }

        private static String GetAssetPath(String fileName)
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", fileName);

        [Test]
        public void NegativeZeroPreservesEveryDecimalScale()
        {
            for (var scale = 0; scale <= 28; scale++)
            {
                var token = scale == 0 ? "-0" : "-0." + new String('0', scale);
                var input = XElement.Parse($@"<si:real xmlns:si=""https://ptb.de/si""><si:value>{token}</si:value><si:unit>\volt</si:unit></si:real>");
                var real  = DSIReal.Parse(input);
                var bytes = DCCMcborCodec.EncodeReading(real);
                var copy  = DCCMcborCodec.DecodeReading(bytes);

                Assert.That(real.Value, Is.Zero);
                Assert.That(DSIXmlFormatting.IsNegativeZero(real.Value), Is.True);
                Assert.That(real.TryToMetrologicalValue(out _), Is.False);
                Assert.That(DSIXmlFormatting.FormatDecimal(copy.Value), Is.EqualTo(token));
                Assert.That(copy.ToXml().Element(XName.Get("value", "https://ptb.de/si"))!.Value, Is.EqualTo(token));
                Assert.That(DCCMcborCodec.EncodeReading(copy), Is.EqualTo(bytes));
                Assert.That(DCCMcborCodec.EncodeReading(real with { Value = Decimal.Abs(real.Value) }), Is.Not.EqualTo(bytes));
            }
        }

        [Test]
        public void RejectRoundingToNegativeZero()
        {
            foreach (var token in new[] { "-0." + new String('0', 29), "-0e-29", "-1e-29" })
            {
                var input = XElement.Parse($@"<si:real xmlns:si=""https://ptb.de/si""><si:value>{token}</si:value><si:unit>\volt</si:unit></si:real>");
                Assert.That(DSIReal.TryParse(input, out _), Is.False);
            }
        }

        [Test]
        public void RejectNoncanonicalNegativeZeroTokens()
        {
            var bytes = DCCMcborCodec.EncodeReading(new DSIReal(new Decimal(0, 0, 0, true, 2), @"\volt"));
            foreach (var token in new[] { "+0.00", "-0.01", "-00.0", " -0.0", "-0e00" })
            {
                var invalid = bytes.ToArray();
                Encoding.ASCII.GetBytes(token).CopyTo(invalid, bytes.Length - 5);
                Assert.Throws<FormatException>(() => DCCMcborCodec.DecodeReading(invalid));
            }
        }

        [TestCaseSource(nameof(GoldenMcborConformanceVectors))]
        public void SingleQuantityMcborBridges_MatchCrossImplementationGoldenVectorsAndPreserveScale(
            String rawDecimalText,
            String dsiUnitText,
            String expectedMcborHex)
        {
            var parsedVal = Decimal.Parse(rawDecimalText, NumberStyles.Float, CultureInfo.InvariantCulture);
            var original  = new DSIReal(parsedVal, dsiUnitText);

            var mcborBytes = original.EncodeToMcbor();
            var actualHex  = Convert.ToHexStringLower(mcborBytes);
            var decoded    = DSIMetrologyExtensions.DecodeDSIRealFromMcbor(mcborBytes);

            var mcborText  = original.FormatAsMcborText();
            var fromText   = DSIMetrologyExtensions.ParseDSIRealFromMcborText(mcborText);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(actualHex, Is.EqualTo(expectedMcborHex));
                Assert.That(DSIXmlFormatting.FormatDecimal(decoded.Value),  Is.EqualTo(rawDecimalText));
                Assert.That(decoded.Unit.Text,                              Is.EqualTo(dsiUnitText));
                Assert.That(DSIXmlFormatting.FormatDecimal(fromText.Value), Is.EqualTo(rawDecimalText));
                Assert.That(fromText.Unit.Text,                             Is.EqualTo(dsiUnitText));
            }
        }

        [TestCaseSource(nameof(AllBundledAssetFileNames))]
        public void AllBundledAssets_ProjectToDeterministicMcborAndRoundtripByteIdenticallyViaJson(String fileName)
        {
            var cert       = DigitalCalibrationCertificate.Parse(XDocument.Load(GetAssetPath(fileName)), validateSchema: true);
            var projection = cert.ProjectToMetrology(language: ISO639LanguageCode.English);

            var mcborBytes = cert.EncodeProjectionToMcbor(language: ISO639LanguageCode.English);
            var jsonText   = projection.ToJsonString(indented: false);
            var prettyJson = projection.ToJsonString(indented: true);

            // 1. Strict RFC 8949 deterministic CBOR decoding must succeed without duplicate keys or unsorted maps
            var fromMcbor  = DCCMetrologyProjection.DecodeFromMcbor(mcborBytes, requireDeterministic: true);

            // 2. JSON -> schema-aware CBOR Tag 44252 -> deterministic bytes must match original mcborBytes byte-for-byte!
            var fromJson        = DCCMetrologyProjection.ParseJson(jsonText);
            var fromPrettyJson  = DCCMetrologyProjection.ParseJson(prettyJson);
            var roundtrippedBin = fromJson.ToMcborBytes();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(fromMcbor.SchemaVersion,        Is.EqualTo(cert.SchemaVersion));
                Assert.That(fromMcbor.UniqueIdentifier,     Is.EqualTo(cert.AdministrativeData.CoreData.UniqueIdentifier));
                Assert.That(fromMcbor.Quantities,           Has.Count.EqualTo(cert.MeasurementResults.EnumerateAllQuantities().Count()));

                Assert.That(roundtrippedBin,                Is.EqualTo(mcborBytes));
                Assert.That(fromPrettyJson.ToMcborBytes(),  Is.EqualTo(mcborBytes));
            }
        }

        [Test]
        public void EichrechtDcHpcChargerProjection_EncodesCurvesAndHybridBillingEnergyAsTag44252()
        {
            var cert       = DigitalCalibrationCertificate.Parse(XDocument.Load(GetAssetPath("eichrecht_dc_hpc_charger_v3.4.0.xml")), validateSchema: true);
            var mcborBytes = cert.EncodeProjectionToMcbor(language: ISO639LanguageCode.English);
            var decoded    = DCCMetrologyProjection.DecodeFromMcbor(mcborBytes, requireDeterministic: true);

            var byId          = decoded.Quantities.Where(q => q.Id is not null).ToDictionary(q => q.Id!);
            var voltageCurve  = byId["qty_u_ref_curve"];
            var currentCurve  = byId["qty_i_ref_curve"];
            var billingHybrid = byId["qty_e_billing_hybrid"];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(decoded.UniqueIdentifier,     Is.EqualTo("PTB-EVSE-2026-0400"));
                Assert.That(decoded.BeginPerformanceDate, Is.EqualTo("2026-12-17"));
                Assert.That(decoded.EndPerformanceDate,   Is.EqualTo("2026-12-18"));

                Assert.That(voltageCurve.DsiKind,                            Is.EqualTo("realListXMLList"));
                Assert.That(voltageCurve.Readings,                           Has.Count.EqualTo(5));
                Assert.That(voltageCurve.TryGetReadingValues(out var uVals), Is.True);
                Assert.That(uVals[0].Value,                                  Is.EqualTo(200.00m));
                Assert.That(uVals[3].Value,                                  Is.EqualTo(800.00m));
                Assert.That(uVals[4].Uncertainty?.Value,                     Is.EqualTo(0.15m));

                Assert.That(currentCurve.TryGetReadingValues(out var iVals), Is.True);
                Assert.That(iVals[4].Value,                                  Is.EqualTo(500.00m));

                // <si:hybrid> projects both primary reading (180.000 MJ) and full readings[] ([180.000 MJ, 50.000 kWh])
                Assert.That(billingHybrid.DsiKind,                            Is.EqualTo("hybrid"));
                Assert.That(billingHybrid.TryGetReadingValue(out var mjVal),  Is.True);
                Assert.That(mjVal.Value,                                      Is.EqualTo(180.000m));
                Assert.That(mjVal.Prefix,                                     Is.EqualTo(SIPrefix.Mega));
                Assert.That(billingHybrid.TryGetReadingValues(out var hVals), Is.True);
                Assert.That(hVals,                                            Has.Count.EqualTo(2));
                Assert.That(hVals[1].Value,                                   Is.EqualTo(50.000m));
                Assert.That(hVals[1].Prefix,                                  Is.EqualTo(SIPrefix.Kilo));
                Assert.That(hVals[1].Unit,                                    Is.EqualTo((UnitExpression) UnitOfMeasure.WattHour));
            }
        }

        [Test]
        public void SchemaAwareReadingPathPredicate_NeverConvertsProseFieldsLookAlikesIntoCborTag44252()
        {
            // Deliberately populate prose metadata fields with strings that look like valid metrological readings!
            var adversarialProjection = new DCCMetrologyProjection(
                schemaVersion:        "3.4.0-rc.4",
                uniqueIdentifier:     "100.00 V",
                beginPerformanceDate: "2026-12-19",
                endPerformanceDate:   "2026-12-19",
                quantities:
                [
                    new DCCProjectedQuantity(
                        dsiKind:  "real",
                        id:       "50.0 A",
                        name:     "25.000 kWh",
                        refType:  ["230V"],
                        reading:  "(800.00 ±0.12) V, k=2, p=0.95, dist=normal",
                        readings: ["200.00 V", "800.00 V"])
                ]);

            var jsonText = adversarialProjection.ToJsonString();
            var rawCbor  = CBORJSON.ToCBOR(
                Encoding.UTF8.GetBytes(jsonText),
                new CBORJSONOptions { DetectMetrologicalValues = DCCMetrologyProjection.IsProjectedReadingPath });

            var topMap = rawCbor.AsMap().ToDictionary(kv => kv.Key.AsText(), kv => kv.Value);
            var qtyMap = topMap["quantities"].AsArray()[0].AsMap().ToDictionary(kv => kv.Key.AsText(), kv => kv.Value);

            using (Assert.EnterMultipleScope())
            {
                // Prose lookalikes MUST stay plain CBOR TextStrings
                Assert.That(topMap["uniqueIdentifier"].Kind,          Is.EqualTo(CBORValueKind.TextString));
                Assert.That(qtyMap["id"].Kind,                        Is.EqualTo(CBORValueKind.TextString));
                Assert.That(qtyMap["name"].Kind,                      Is.EqualTo(CBORValueKind.TextString));
                Assert.That(qtyMap["refType"].AsArray()[0].Kind,      Is.EqualTo(CBORValueKind.TextString));

                // Actual reading paths MUST be tagged with IANA CBOR Tag 44252 (0xACDC)
                Assert.That(qtyMap["reading"].HasTag(CBORTag.MetrologicalValue),              Is.True);
                Assert.That(qtyMap["readings"].AsArray()[0].HasTag(CBORTag.MetrologicalValue), Is.True);
                Assert.That(qtyMap["readings"].AsArray()[1].HasTag(CBORTag.MetrologicalValue), Is.True);
            }
        }
    }

}
