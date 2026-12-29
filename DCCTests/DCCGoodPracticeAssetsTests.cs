#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCGoodPracticeAssetsTests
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

        private static readonly String[]              ExpectedIts90RefIds         = ["qty_resistance_ratios"];
        private static readonly String[]              ExpectedMassMarkings        = ["1kg", "100g", "1g", "1mg"];
        private static readonly String[]              ExpectedMassRefIds          = ["w_1kg", "w_100g", "w_1g", "w_1mg"];
        private static readonly Boolean[]             ExpectedFourPassesBool      = [true, true, true, true];
        private static readonly DCCConformityStatus[] ExpectedFourPassesStatus    = [DCCConformityStatus.Pass, DCCConformityStatus.Pass, DCCConformityStatus.Pass, DCCConformityStatus.Pass];
        private static readonly String[]              ExpectedPressureDepInputIds = ["q_m_load", "q_a_eff"];
        private static readonly Decimal[]             ExpectedPressureDepContribs = [0.00008m, 0.00015m];

        private static String GetAssetPath(String fileName)
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", fileName);

        [TestCaseSource(nameof(AllBundledAssetFileNames))]
        public async Task AllBundledTestAssets_PassOfflineXsdValidation_SyncAndAsync(String fileName)
        {
            var path       = GetAssetPath(fileName);
            var xdoc       = XDocument.Load(path, LoadOptions.PreserveWhitespace);
            var xdocResult = DCCSchema.Validate(xdoc);

            using var syncStream = File.OpenRead(path);
            var streamResult     = DCCSchema.Validate(syncStream);

            await using var asyncStream = File.OpenRead(path);
            var asyncResult             = await DCCSchema.ValidateAsync(asyncStream);

            var hasForeignCommentExtension = xdoc.Root?.Element(DCCSchema.Namespace + "comment")?.Elements().Any() == true;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(xdocResult.IsValid,    Is.True, $"{fileName} (XDocument): {String.Join(Environment.NewLine, xdocResult.Errors)}");
                Assert.That(xdocResult.Errors,     Is.Empty);
                Assert.That(xdocResult.Warnings,   Is.Empty);

                Assert.That(streamResult.IsValid,  Is.True, $"{fileName} (Stream): {String.Join(Environment.NewLine, streamResult.Errors)}");
                Assert.That(streamResult.Errors,   Is.Empty);

                Assert.That(asyncResult.IsValid,   Is.True, $"{fileName} (Async Stream): {String.Join(Environment.NewLine, asyncResult.Errors)}");
                Assert.That(asyncResult.Errors,    Is.Empty);

                if (hasForeignCommentExtension)
                {
                    // XmlReader with ReportValidationWarnings emits lax-wildcard informational warnings on foreign <dcc:comment> extensions
                    Assert.That(streamResult.Warnings, Is.Not.Empty);
                    Assert.That(streamResult.Warnings, Has.All.Contains("Could not find schema information"));
                    Assert.That(asyncResult.Warnings,  Is.EqualTo(streamResult.Warnings));
                }
                else
                {
                    Assert.That(streamResult.Warnings, Is.Empty);
                    Assert.That(asyncResult.Warnings,  Is.Empty);
                }
            }
        }

        [TestCaseSource(nameof(AllBundledAssetFileNames))]
        public async Task AllBundledTestAssets_ParseRoundtripAndPreserveVerbatimUnitsAndTrailingZeros(String fileName)
        {
            var path        = GetAssetPath(fileName);
            var originalDoc = XDocument.Load(path, LoadOptions.PreserveWhitespace);

            await using var inputStream = File.OpenRead(path);
            var parsed = await DigitalCalibrationCertificate.LoadAsync(inputStream, validateSchema: true);

            // 1. Compact unformatted XML string roundtrip
            var compactXml = parsed.ToXmlString(SaveOptions.DisableFormatting);
            var reparsed   = DigitalCalibrationCertificate.Parse(compactXml, validateSchema: true);

            // 2. Async formatted stream roundtrip
            using var formattedStream = new MemoryStream();
            await reparsed.SaveAsync(formattedStream, formatted: true);
            formattedStream.Position = 0;
            var streamReparsed = await DigitalCalibrationCertificate.LoadAsync(formattedStream, validateSchema: true);

            var si = DCCSchema.SINamespace;
            var originalValues  = originalDoc.Descendants(si + "value").Select(e => e.Value.Trim()).ToArray();
            var reparsedDoc     = streamReparsed.ToXDocument();
            var roundtripValues = reparsedDoc.Descendants(si + "value").Select(e => e.Value.Trim()).ToArray();

            var originalValueLists  = originalDoc.Descendants(si + "valueXMLList").Select(e => e.Value.Trim()).ToArray();
            var roundtripValueLists = reparsedDoc.Descendants(si + "valueXMLList").Select(e => e.Value.Trim()).ToArray();

            var originalUnits  = originalDoc.Descendants(si + "unit").Select(e => e.Value.Trim()).ToArray();
            var roundtripUnits = reparsedDoc.Descendants(si + "unit").Select(e => e.Value.Trim()).ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(streamReparsed.SchemaVersion, Is.EqualTo(DCCSchema.SchemaVersion));
                Assert.That(streamReparsed.AdministrativeData.CoreData.UniqueIdentifier,
                            Is.EqualTo(parsed.AdministrativeData.CoreData.UniqueIdentifier));
                Assert.That(streamReparsed.AdministrativeData.Items.Items,
                            Has.Count.EqualTo(parsed.AdministrativeData.Items.Items.Count));
                Assert.That(streamReparsed.MeasurementResults.MeasurementResults,
                            Has.Count.EqualTo(parsed.MeasurementResults.MeasurementResults.Count));
                Assert.That(streamReparsed.MeasurementResults.EnumerateAllQuantities().Count(),
                            Is.EqualTo(parsed.MeasurementResults.EnumerateAllQuantities().Count()));

                // Exact decimal scale (trailing zeros) and verbatim D-SI unit strings must survive intact!
                Assert.That(roundtripValues,     Is.EqualTo(originalValues));
                Assert.That(roundtripValueLists, Is.EqualTo(originalValueLists));
                Assert.That(roundtripUnits,      Is.EqualTo(originalUnits));
            }
        }

        [TestCaseSource(nameof(AllBundledAssetFileNames))]
        public void AllBundledTestAssets_SignAndVerifyAcrossClassicalPqcAndDualHybrid(String fileName)
        {
            var cert = DigitalCalibrationCertificate.Parse(XDocument.Load(GetAssetPath(fileName)), validateSchema: true);

            using var ecdsaKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var classicalXml   = cert.SignToXmlString(ecdsaKey, signatureId: "sig-ecdsa");
            var classicalCheck = DCCXmlSignature.Verify(classicalXml, ecdsaKey, validateSchema: true);
            var parsedSigned   = DigitalCalibrationCertificate.Parse(classicalXml, validateSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(classicalCheck.AllValid, Is.True, String.Join(Environment.NewLine, classicalCheck.Errors));
                Assert.That(parsedSigned.Signatures, Has.Count.EqualTo(1));
            }

            if (!MLDsa.IsSupported)
                return;

            using var mldsaKey      = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
            using var classicalCred = DCCSigningCredential.FromECDsa(ecdsaKey, signatureId: "sig-classical");
            using var pqcCred       = DCCSigningCredential.FromMLDsa(mldsaKey, signatureId: "sig-mldsa65");

            var dualHybridXml = cert.SignHybridDualToXmlString(classicalCred, pqcCred);

            using var vkEc = DCCVerificationKey.FromECDsa(ecdsaKey);
            using var vkPq = DCCVerificationKey.FromMLDsa(mldsaKey);
            var dualCheck  = DCCXmlSignature.Verify(dualHybridXml, trustedKeys: [vkEc, vkPq], validateSchema: true, policy: DCCSignaturePolicy.RequireHybrid);
            var parsedDual = DigitalCalibrationCertificate.Parse(dualHybridXml, validateSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dualCheck.AllValid,           Is.True, String.Join(Environment.NewLine, dualCheck.Errors));
                Assert.That(dualCheck.SignatureCount,     Is.EqualTo(2));
                Assert.That(dualCheck.IsQuantumResistant, Is.True);
                Assert.That(dualCheck.IsHybridProtected,  Is.True);
                Assert.That(parsedDual.Signatures,        Has.Count.EqualTo(2));
            }
        }

        [Test]
        public void EichrechtDcHpcChargerAsset_EvaluatesCalibrationCurvesMpeConformityAndTwoHopHashChain()
        {
            var cert = DigitalCalibrationCertificate.Parse(
                XDocument.Load(GetAssetPath("eichrecht_dc_hpc_charger_v3.4.0.xml")),
                validateSchema: true);

            // 1. Verify 2-hop SHA-256 hash chain (current -> 2025 initial DCC -> 2024 PTB type examination) + reference analyzer DCC hash
            var initial2025Payload = Encoding.UTF8.GetBytes("<dcc-initial-2025 id=\"PTB-EVSE-2025-0108\"/>");
            var typeExamPayload    = Encoding.UTF8.GetBytes("<ptb-type-exam id=\"DE-24-M-PTB-0042\"/>");
            var refAnalyzerPayload = Encoding.UTF8.GetBytes("<dcc-ref-analyzer id=\"PTB-REF-LMG671-2026\"/>");

            var prevReport   = cert.AdministrativeData.CoreData.PreviousReport;
            var linkedReport = prevReport?.LinkedReport;
            var equipCert    = cert.MeasurementResults.MeasuringEquipments?.Equipments[0].Certificate;

            // 2. Verify 3D WGS84 site coordinates and recursive subItems (DC Meter Capsule + Liquid-Cooled CCS2 Cable)
            var coords   = cert.AdministrativeData.Customer.Location.PositionCoordinates;
            var subItems = cert.AdministrativeData.Items.Items[0].SubItems?.Items;
            var cableOhm = (DSIReal?) subItems?[1].ItemQuantities?[0].Value.DSIQuantityValue;

            // 3. Extract 5-point DC Voltage & DC Current curves and evaluate live CBOR Tag 44252 telemetry
            var quantitiesById = cert.MeasurementResults
                .EnumerateAllQuantities()
                .Where(q => q.References?.Id is not null)
                .ToDictionary(q => q.References!.Id!);

            var uRefList = (DSIRealListXmlList) quantitiesById["qty_u_ref_curve"].Value.DSIQuantityValue!;
            var uDutList = (DSIRealListXmlList) quantitiesById["qty_u_dut_curve"].Value.DSIQuantityValue!;
            var voltageCurve = DCCCalibrationCurve.FromDSIRealLists(uRefList, uDutList);

            var iRefList = (DSIRealListXmlList) quantitiesById["qty_i_ref_curve"].Value.DSIQuantityValue!;
            var iDutList = (DSIRealListXmlList) quantitiesById["qty_i_dut_curve"].Value.DSIQuantityValue!;
            var currentCurve = DCCCalibrationCurve.FromDSIRealLists(iRefList, iDutList);

            // Evaluate midpoint in kV (0.70070 kV == 700.70 V -> 0.70000 kV ± 0.000105 kV) and A (312.75 A -> 312.50 A ± 0.185 A)
            var liveVoltage = MetrologicalValue.Parse("0.70070 kV");
            var uEval       = voltageCurve.Evaluate(liveVoltage);
            var uMpe        = voltageCurve.CheckConformityAtReading(liveVoltage, relativeMpePercent: 1.0m, includeExpandedUncertainty: true);

            var liveCurrent = MetrologicalValue.Parse("312.75 A");
            var iEval       = currentCurve.Evaluate(liveCurrent);
            var iMpe        = currentCurve.CheckConformityAtReading(liveCurrent, relativeMpePercent: 1.0m, includeExpandedUncertainty: true);

            // 4. Extract <si:hybrid> billing energy (180.000 MJ == 50.000 kWh)
            var billingQty    = quantitiesById["qty_e_billing_hybrid"];
            var billingHybrid = (DSIHybrid) billingQty.Value.DSIQuantityValue!;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(prevReport,   Is.Not.Null);
                Assert.That(linkedReport, Is.Not.Null);
                Assert.That(equipCert,    Is.Not.Null);
                Assert.That(prevReport!.Verify(initial2025Payload), Is.True);
                Assert.That(linkedReport!.Verify(typeExamPayload),  Is.True);
                Assert.That(equipCert!.Verify(refAnalyzerPayload),  Is.True);
                Assert.That(prevReport.Verify(typeExamPayload),     Is.False);

                Assert.That(coords, Is.Not.Null);
                Assert.That(coords!.CoordinateSystem,   Is.EqualTo("WGS84"));
                Assert.That(coords.Coordinate1.Value,   Is.EqualTo(50.892410m));
                Assert.That(coords.Coordinate2.Value,   Is.EqualTo(11.856920m));
                Assert.That(coords.Coordinate3?.Value,  Is.EqualTo(334.5m));

                Assert.That(subItems, Has.Count.EqualTo(2));
                Assert.That(cableOhm, Is.Not.Null);
                Assert.That(cableOhm!.TryToOhm(out var cableResistance), Is.True);
                Assert.That(cableResistance.Value, Is.EqualTo(0.002450m));

                Assert.That(uEval.CorrectedValue.Prefix,         Is.EqualTo(SIPrefix.Kilo));
                Assert.That(uEval.CorrectedValue.Value,          Is.EqualTo(0.70000m));
                Assert.That(uEval.CombinedExpandedUncertainty,   Is.EqualTo(0.000105m));
                Assert.That(uMpe.IsCompliant,                    Is.True);

                Assert.That(iEval.CorrectedValue.Value,          Is.EqualTo(312.50m));
                Assert.That(iEval.CombinedExpandedUncertainty,   Is.EqualTo(0.185m));
                Assert.That(iMpe.IsCompliant,                    Is.True);

                Assert.That(billingHybrid.AreRealsPhysicallyConsistent(), Is.True);
                Assert.That(billingQty.TryToMetrologicalValue(out var kwhMv, UnitOfMeasure.WattHour), Is.True);
                Assert.That(kwhMv.Value,  Is.EqualTo(50.000m));
                Assert.That(kwhMv.Prefix, Is.EqualTo(SIPrefix.Kilo));

                Assert.That(cert.Comment?.Elements, Has.Count.EqualTo(1));
                Assert.That(cert.Document?.MimeType, Is.EqualTo("application/pdf"));
                Assert.That(Encoding.ASCII.GetString(cert.Document!.Data), Does.StartWith("%PDF-1.7"));
            }
        }

        [Test]
        public void Its90TemperatureAsset_ParsesNonCanonicalXsAllAdminDataMathMlFormulaAndTrailingZeros()
        {
            var cert = DigitalCalibrationCertificate.Parse(
                XDocument.Load(GetAssetPath("gp_temperature_its90_prt_v3.4.0.xml")),
                validateSchema: true);

            var admin = cert.AdministrativeData;
            var mr    = cert.MeasurementResults.MeasurementResults[0];

            var tpwHybridQty = mr.Results[0].Data.Items[0].Quantity!;
            var tpwOhmQty    = mr.Results[0].Data.Items[1].Quantity!;
            var tpwOhmReal   = (DSIReal) tpwOhmQty.Value.DSIQuantityValue!;
            var ratiosList   = (DSIRealListXmlList) mr.Results[0].Data.Items[3].Quantity!.Value.DSIQuantityValue!;
            var formula      = mr.Results[1].Data.Items[0].Formula!;

            using (Assert.EnterMultipleScope())
            {
                // All 8 xs:all administrative sections must parse regardless of XML element order
                Assert.That(admin.CoreData.UniqueIdentifier,     Is.EqualTo("PTB-TEMP-2026-7410"));
                Assert.That(admin.DccSoftware,                   Has.Count.EqualTo(1));
                Assert.That(admin.RefTypeDefinitions,            Has.Count.EqualTo(2));
                Assert.That(admin.Statements,                    Has.Count.EqualTo(1));
                Assert.That(admin.Customer.Location.City,        Is.EqualTo("Ilmenau"));
                Assert.That(admin.CalibrationLaboratory.CalibrationLaboratoryCode, Is.EqualTo("PTB-7.4"));
                Assert.That(admin.Items.Items[0].ItemQuantities, Has.Count.EqualTo(2));

                // Exact decimal scale / trailing zeros preserved in System.Decimal
                Assert.That(DSIXmlFormatting.FormatDecimal(tpwOhmReal.Value),     Is.EqualTo("25.54320"));
                Assert.That(DSIXmlFormatting.FormatDecimal(ratiosList.Values[1]), Is.EqualTo("1.00000000"));
                Assert.That(tpwOhmReal.TryToOhm(out var rTpw),                    Is.True);
                Assert.That(rTpw.Value,                                           Is.EqualTo(25.54320m));

                // Kelvin + Celsius hybrid representation at Triple Point of Water (273.1600 K / 0.0100 °C)
                Assert.That(tpwHybridQty.TryToMetrologicalValue(out var tpwCelsius, UnitOfMeasure.Celsius), Is.True);
                Assert.That(DSIXmlFormatting.FormatDecimal(tpwCelsius.Value), Is.EqualTo("0.0100"));

                // Formula with parameters, variable domain interval, and codomain interval
                Assert.That(formula.Latex,                    Does.Contain(@"\Delta W(W)"));
                Assert.That(formula.Parameters,               Has.Count.EqualTo(2));
                Assert.That(formula.Variables,                Has.Count.EqualTo(1));
                Assert.That(formula.Variables![0].Domain,     Has.Count.EqualTo(1));
                Assert.That(formula.Variables[0].InputQuantityRefList?.TargetRefIds, Is.EqualTo(ExpectedIts90RefIds));
                Assert.That(formula.Codomain,                 Has.Count.EqualTo(1));
            }
        }

        [Test]
        public void MathMlFormula_RoundtripsInDomainModelWithoutExternalMathMlXsd()
        {
            XNamespace mathNs = "http://www.w3.org/1998/Math/MathML";
            var mathElement   = new XElement(mathNs + "math", new XElement(mathNs + "mrow", new XElement(mathNs + "mi", "R"), new XElement(mathNs + "mo", "="), new XElement(mathNs + "mi", "U")));
            var mathFormula   = DCCFormula.FromMathML(new DCCCustomXml(mathElement), codomainUnit: @"\ohm");

            var baseCert = DigitalCalibrationCertificate.Parse(XDocument.Load(GetAssetPath("minimal_v3.4.0.xml")), validateSchema: true);
            var withMath = baseCert with
            {
                MeasurementResults = new DCCMeasurementResultList(
                [
                    new DCCMeasurementResult("MathML Formula Test", [new DCCResult("Equation", new DCCDataBlock([DCCDataItem.FromFormula(mathFormula)]))])
                ])
            };

            var xmlText  = withMath.ToXmlString();
            var reparsed = DigitalCalibrationCertificate.Parse(xmlText, validateSchema: false);
            var parsedFm = reparsed.MeasurementResults.MeasurementResults[0].Results[0].Data.Items[0].Formula;

            // PTB dcc:xmlType omits processContents="lax" (defaulting to "strict"), so offline XSD without mathml3.xsd rejects <m:math>
            var strictOfflineValidation = withMath.Validate();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(parsedFm,                              Is.Not.Null);
                Assert.That(parsedFm!.Latex,                       Is.Null);
                Assert.That(parsedFm.MathML?.Content?.Name,        Is.EqualTo(mathNs + "math"));
                Assert.That(parsedFm.CodomainUnit?.Text,           Is.EqualTo(@"\ohm"));
                Assert.That(strictOfflineValidation.IsValid,       Is.False);
                Assert.That(strictOfflineValidation.Errors,        Has.Some.Contains("http://www.w3.org/1998/Math/MathML:math"));
            }
        }

        [Test]
        public void OimlE1MassSetAsset_Parses2DTensorListCharsNoQuantityPpmUncertaintyAndMultiScaleMasses()
        {
            var cert = DigitalCalibrationCertificate.Parse(
                XDocument.Load(GetAssetPath("gp_mass_oiml_e1_weights_v3.4.0.xml")),
                validateSchema: true);

            var items      = cert.AdministrativeData.Items;
            var mr         = cert.MeasurementResults.MeasurementResults[0];
            var outerTable = mr.Results[0].Data.Items[0].List!;
            var row0       = outerTable.Entries[0].List!;
            var row1       = outerTable.Entries[1].List!;

            var markingsQty   = row0.Entries[0].Quantity!;
            var inspectionQty = row0.Entries[1].Quantity!;
            var itemRefList   = row0.Entries[2].RefList!;

            var qty1kg  = row1.Entries[0].Quantity!;
            var qty100g = row1.Entries[1].Quantity!;
            var qty1g   = row1.Entries[2].Quantity!;
            var qty1mg  = row1.Entries[3].Quantity!;

            var real1kg = (DSIReal) qty1kg.Value.DSIQuantityValue!;
            var ppmUnc  = qty1kg.Uncertainties?.Entries[0].RelativeUncertainty;
            var metaVec = mr.MeasurementMetaData?[0];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(items.Items,                        Has.Count.EqualTo(4));
                Assert.That(items.EquipmentClasses?[0].ClassId, Is.EqualTo("E1"));
                Assert.That(mr.Measurands?[0].MeasurandSpecifications, Has.Count.EqualTo(1));

                Assert.That(outerTable.ListDimension,   Is.EqualTo(2));
                Assert.That(outerTable.DateTimeXmlList, Has.Count.EqualTo(4));
                Assert.That(row0.ListDimension,         Is.EqualTo(1));
                Assert.That(row1.ListDimension,         Is.EqualTo(1));

                Assert.That(markingsQty.Value.CharsXmlList, Is.EqualTo(ExpectedMassMarkings));
                Assert.That(inspectionQty.Value.NoQuantity?.Parts[0].Text?.Text, Does.Contain("OIML R 111-1"));
                Assert.That(itemRefList.TargetRefIds, Is.EqualTo(ExpectedMassRefIds));

                Assert.That(ppmUnc,         Is.Not.Null);
                Assert.That(ppmUnc!.IsXmlList, Is.False);
                Assert.That(ppmUnc.Values[0],  Is.EqualTo(0.15m));
                Assert.That(ppmUnc.Units[0],   Is.EqualTo(DCCRelativeUncertaintyUnit.Ppm));

                Assert.That(real1kg.TryToKilogram(out var kgVal),                  Is.True);
                Assert.That(kgVal.Value,                                           Is.EqualTo(1.00000012m));
                Assert.That(qty100g.TryToMetrologicalValue(out var mv100g),        Is.True);
                Assert.That(mv100g.Value,                                          Is.EqualTo(100.000015m));
                Assert.That(mv100g.Unit,                                           Is.EqualTo((UnitExpression) UnitOfMeasure.Gram));
                Assert.That(qty1g.TryToMetrologicalValue(out var mv1g),            Is.True);
                Assert.That(mv1g.Value,                                            Is.EqualTo(1.000002m));
                Assert.That(qty1mg.TryToMetrologicalValue(out var mv1mg),          Is.True);
                Assert.That(mv1mg.Prefix,                                          Is.EqualTo(SIPrefix.Milli));

                Assert.That(metaVec?.ValidXmlList,      Is.EqualTo(ExpectedFourPassesBool));
                Assert.That(metaVec?.ConformityXmlList, Is.EqualTo(ExpectedFourPassesStatus));
            }
        }

        [Test]
        public void DkdPressureBalanceAsset_ParsesRichContentConstantDependenciesCorrelationsAndAsymmetricInterval()
        {
            var cert = DigitalCalibrationCertificate.Parse(
                XDocument.Load(GetAssetPath("gp_pressure_deadweight_balance_v3.4.0.xml")),
                validateSchema: true);

            var mr   = cert.MeasurementResults.MeasurementResults[0];
            var desc = mr.Description!;

            var gravityConst = (DSIConstant) mr.UsedMethods![0].UsedMethodQuantities![0].Value.DSIQuantityValue!;
            var massReal     = (DSIReal) mr.Results[0].Data.Items[0].Quantity!.Value.DSIQuantityValue!;
            var depReal      = (DSIReal) mr.Results[0].Data.Items[2].Quantity!.Value.DSIQuantityValue!;
            var zeroReal     = (DSIReal) mr.Results[0].Data.Items[3].Quantity!.Value.DSIQuantityValue!;

            var stdMuWithCorr = (DSIStandardMU) massReal.Uncertainty!;
            var depsMu        = (DSIDependenciesMU) depReal.Uncertainty!;
            var covIntMu      = (DSICoverageIntervalMU) zeroReal.Uncertainty!;

            var refUp   = (DSIRealListXmlList) mr.Results[1].Data.Items[0].Quantity!.Value.DSIQuantityValue!;
            var dutUp   = (DSIRealListXmlList) mr.Results[1].Data.Items[1].Quantity!.Value.DSIQuantityValue!;
            var dutDown = (DSIRealListXmlList) mr.Results[1].Data.Items[2].Quantity!.Value.DSIQuantityValue!;

            var csvFile = desc.Parts[2].File!;
            var csvText = Encoding.UTF8.GetString(csvFile.Data);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(desc.Parts,              Has.Count.EqualTo(4));
                Assert.That(csvFile.FileName,        Is.EqualTo("dkd_r6_1_cycle.csv"));
                Assert.That(csvText,                 Does.Contain("p_ref_MPa,p_dut_MPa"));
                Assert.That(desc.Parts[3].Formula?.CodomainUnit?.Text, Is.EqualTo(@"\mega\pascal"));

                Assert.That(gravityConst.Value,           Is.EqualTo(9.812615m));
                Assert.That(gravityConst.ValueStandardMU, Is.EqualTo(0.000005m));
                Assert.That(gravityConst.TryToMetrologicalValue(out var gMv), Is.True);
                Assert.That(gMv.Value,                    Is.EqualTo(9.812615m));

                Assert.That(stdMuWithCorr.Correlations?.Values[0],              Is.EqualTo(-0.15));
                Assert.That(stdMuWithCorr.Correlations?.CorrelatedQuantityIds[0], Is.EqualTo("q_a_eff"));

                Assert.That(depsMu.InputQuantityIds,          Is.EqualTo(ExpectedPressureDepInputIds));
                Assert.That(depsMu.ValueContributionsMU,      Is.EqualTo(ExpectedPressureDepContribs));
                Assert.That(depsMu.EffectiveDegreesOfFreedom, Is.EqualTo(54.0));
                Assert.That(depReal.TryToMetrologicalValue(out var depMv, allowStandardUncertaintyFallback: true), Is.True);
                Assert.That(depMv.Uncertainty?.StandardUncertainty, Is.EqualTo(0.00018m));

                Assert.That(covIntMu.IntervalMin,  Is.EqualTo(-0.00025m));
                Assert.That(covIntMu.IntervalMax,  Is.EqualTo(0.00040m));
                Assert.That(covIntMu.Distribution, Is.EqualTo("rectangular"));

                // Hysteresis span at 5.0000 MPa: 5.0031 - 5.0025 = 0.0006 MPa
                Assert.That(refUp.Values,                      Has.Count.EqualTo(4));
                Assert.That(dutDown.Values[2] - dutUp.Values[2], Is.EqualTo(0.0006m));
            }
        }

        [Test]
        public void ThreePhaseAcPowerAsset_DisambiguatesPowerTriangleParsesComplexPhasorsAndFoldsMultiPrefixUnit()
        {
            var cert = DigitalCalibrationCertificate.Parse(
                XDocument.Load(GetAssetPath("gp_ac_power_impedance_three_phase_v3.4.0.xml")),
                validateSchema: true);

            var quantitiesById = cert.MeasurementResults
                .EnumerateAllQuantities()
                .Where(q => q.References?.Id is not null)
                .ToDictionary(q => q.References!.Id!);

            var pActive   = (DSIReal) quantitiesById["qty_p_active"].Value.DSIQuantityValue!;
            var sApparent = (DSIReal) quantitiesById["qty_s_apparent"].Value.DSIQuantityValue!;
            var qReactive = (DSIReal) quantitiesById["qty_q_reactive"].Value.DSIQuantityValue!;
            var shuntSense = (DSIReal) quantitiesById["qty_shunt_transconductance"].Value.DSIQuantityValue!;

            var phasors       = (DSIComplexListXmlList) quantitiesById["qty_phasors_u"].Value.DSIQuantityValue!;
            var loopImp       = (DSIComplex) quantitiesById["qty_z_loop"].Value.DSIQuantityValue!;
            var windowsHybrid = (DSIHybrid) quantitiesById["qty_en50160_windows"].Value.DSIQuantityValue!;
            var composite     = (DSIList) quantitiesById["qty_en50160_composite"].Value.DSIQuantityValue!;

            var expandedPhasors = phasors.ExpandToComplexes();
            var vectorSum       = expandedPhasors[0].ToSystemComplex()
                                + expandedPhasors[1].ToSystemComplex()
                                + expandedPhasors[2].ToSystemComplex();

            var intervalList  = (DSIRealIntervalXmlList) windowsHybrid.Representations[0];
            var harmonicsList = (DSIRealListXmlList) composite.Children[0];
            var currentList   = (DSIRealList) composite.Children[1];
            var intervals     = intervalList.ExpandToIntervals();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(pActive.TryToWatt(out var w),                   Is.True);
                Assert.That(w.kW,                                           Is.EqualTo(22.000m));

                Assert.That(sApparent.Unit.Text,                            Is.EqualTo(@"\kilo\volt\ampere"));
                Assert.That(sApparent.TryToVoltAmpere(out var va),          Is.True);
                Assert.That(va.kVA,                                         Is.EqualTo(22.500m));

                Assert.That(qReactive.Unit.Text,                            Is.EqualTo(@"\kilo\volt\ampere"));
                Assert.That(qReactive.TryToVoltAmpereReactive(out var var), Is.True);
                Assert.That(var.kVAr,                                       Is.EqualTo(4.717m));

                // Multi-prefix \milli\volt\kilo\ohm\tothe{-1} folds 10^-3 * (10^3)^-1 = 10^-6 (Micro)
                Assert.That(shuntSense.TryToMetrologicalValue(out var senseMv), Is.True);
                Assert.That(senseMv.Value,                                      Is.EqualTo(25.00m));
                Assert.That(senseMv.Prefix,                                     Is.EqualTo(SIPrefix.Micro));

                // Balanced 3-phase 230 V phasors sum near 0 V
                Assert.That(expandedPhasors,     Has.Count.EqualTo(3));
                Assert.That(vectorSum.Magnitude, Is.LessThan(0.5));

                Assert.That(loopImp.Form,                                            Is.EqualTo(DSIComplexForm.Cartesian));
                Assert.That(loopImp.FirstComponent,                                  Is.EqualTo(0.1240m));
                Assert.That(loopImp.SecondComponent,                                 Is.EqualTo(0.0480m));
                Assert.That(loopImp.BivariateUncertainty?.Kind,                      Is.EqualTo(DSIRegionKind.Ellipsoidal));
                Assert.That(loopImp.BivariateUncertainty?.CovarianceMatrix.Columns,  Has.Count.EqualTo(2));

                Assert.That(intervals, Has.Count.EqualTo(2));
                Assert.That(intervals[0].Contains(MetrologicalValue.Parse("230.0 V")),  Is.True);
                Assert.That(intervals[1].Contains(MetrologicalValue.Parse("50.00 Hz")), Is.True);
                Assert.That(harmonicsList.Values,                                       Has.Count.EqualTo(3));
                Assert.That(currentList.Items,                                          Has.Count.EqualTo(3));
                Assert.That(currentList.Items[0].Unit.Text,                             Is.EqualTo(@"\ampere"));
                Assert.That(currentList.Items[0].TryToAmpere(out var iL1),              Is.True);
                Assert.That(iL1.Value,                                                  Is.EqualTo(31.880m));
            }
        }
    }

}
