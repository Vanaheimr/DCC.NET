using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DigitalCalibrationCertificateTests
    {
        private static String MinimalExamplePath
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml");

        [Test]
        public async Task OfficialMinimalV340Xml_LoadsSavesAndRoundtripsLosslessly()
        {
            await using var inputStream = File.OpenRead(MinimalExamplePath);
            var cert = await DigitalCalibrationCertificate.LoadAsync(inputStream, validateSchema: true);

            using var outputStream = new MemoryStream();
            await cert.SaveAsync(outputStream, formatted: true);
            outputStream.Position = 0;

            var reparsed = await DigitalCalibrationCertificate.LoadAsync(outputStream, validateSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reparsed.SchemaVersion, Is.EqualTo(DCCSchema.SchemaVersion));
                Assert.That(reparsed.AdministrativeData.CoreData.CountryCode, Is.EqualTo(ISO3166CountryCode.DE));
                Assert.That(reparsed.AdministrativeData.CoreData.UniqueIdentifier, Is.EqualTo("ID"));
                Assert.That(reparsed.AdministrativeData.CoreData.PerformanceLocation.Kind, Is.EqualTo(DCCPerformanceLocationKind.Laboratory));
                Assert.That(reparsed.AdministrativeData.Items.Items, Has.Count.EqualTo(1));
                Assert.That(reparsed.MeasurementResults.MeasurementResults, Has.Count.EqualTo(1));
            }
        }

        [Test]
        public void ComprehensiveEVChargerDCCV340_AllFourRingsFormulasSubItemsAndHybridEnergy_ValidatesAndRoundtrips()
        {
            var previousPayload = Encoding.UTF8.GetBytes("<previous-dcc-2024/>");
            var previousHash    = DCCHash.ComputeSha256(previousPayload, "Initial Factory Calibration 2024", "PTB-EVSE-2024-0007", inValidityRange: true, traceable: true);

            var labLocation = new DCCLocation(
                street:      "Bundesallee",
                streetNo:    "100",
                postCode:    "38116",
                city:        "Braunschweig",
                countryCode: ISO3166CountryCode.DE,
                positionCoordinates: new DCCPositionCoordinates(
                    CoordinateSystem: "WGS84",
                    Coordinate1:      new DSIReal(52.2954m, @"\degree", Label: "Latitude"),
                    Coordinate2:      new DSIReal(10.4632m, @"\degree", Label: "Longitude")));

            var labContact      = new DCCContact("Physikalisch-Technische Bundesanstalt", labLocation, EMail: "dcc@ptb.de", Link: new Uri("https://www.ptb.de"));
            var customerContact = new DCCContact("OpenChargingCloud Grid Operator GmbH", new DCCLocation(city: "Jena", postCode: "07743", countryCode: ISO3166CountryCode.DE));

            // Calibrated DC Charger with recursive SubItem (DC Measurement Capsule)
            var dcCapsuleSubItem = new DCCItem(
                name: "DC Measurement Capsule Shunt A1",
                identifications:
                [
                    new DCCIdentification(DCCIdentificationIssuer.Manufacturer, "SHUNT-2026-9981", "Serial Number"),
                    new DCCIdentification(DCCIdentificationIssuer.Unknown,      "LEGACY-TAG-01")
                ],
                installedSoftwares: [new DCCSoftware("Capsule-DSP", "3.4.2", DCCSoftwareKind.Firmware)],
                model:              "MCAP-1000V-500A",
                itemQuantities:
                [
                    new DCCInstrumentQuantity(
                        Value:        Volt.FromV(1000m).ToDSIReal(),
                        Name:         "Rated Maximum Voltage",
                        MetaDataList: [new DCCStatementMetaData(Convention: "IEC 62053-41")])
                ]);

            var chargerItem = new DCCItem(
                name: DCCText.Multilingual((ISO639LanguageCode.German, "DC-Schnellladesäule 300 kW"), (ISO639LanguageCode.English, "DC Fast Charger 300 kW")),
                identifications: [new DCCIdentification(DCCIdentificationIssuer.Manufacturer, "HPC300-DE-0042", "Charger Serial Number")],
                equipmentClasses: [new DCCEquipmentClass("ECLASS-14.0", "27-14-47-01", new Uri("https://eclass.eu"))],
                manufacturer: new DCCContactNotStrict("GraphDefined Hardware Labs"),
                model: "GD-HPC-300",
                subItems: new DCCItemList([dcCapsuleSubItem]));

            var adminData = new DCCAdministrativeData(
                dccSoftware: [new DCCSoftware("DCC.NET", "1.0.0", DCCSoftwareKind.Library)],
                refTypeDefinitions:
                [
                    new DCCRefTypeDefinition("Basic Metrology RefTypes", "basic", new Uri("https://ptb.de/dcc/refTypes/basic"), Release: "3.4.0")
                ],
                coreData: new DCCCoreData(
                    countryCode:              ISO3166CountryCode.DE,
                    usedLanguages:            [ISO639LanguageCode.German, ISO639LanguageCode.English],
                    mandatoryLanguages:       [ISO639LanguageCode.German],
                    uniqueIdentifier:         "PTB-EVSE-2026-0042",
                    beginPerformanceDate:     new DateOnly(2026, 12, 17),
                    endPerformanceDate:       new DateOnly(2026, 12, 18),
                    performanceLocation:      DCCPerformanceLocationKind.Laboratory,
                    receiptDate:              new DateOnly(2026, 12, 15),
                    issueDate:                new DateOnly(2026, 12, 19),
                    reportAmendedSubstituted: new DCCReportAmendedSubstituted(DCCReportAmendmentKind.Substituted, "PTB-EVSE-2024-0007"),
                    previousReport:           previousHash),
                items:                 new DCCItemList([chargerItem]),
                calibrationLaboratory: new DCCCalibrationLaboratory(labContact, CalibrationLaboratoryCode: "D-K-00001", CryptElectronicSignature: true),
                responsiblePersons:
                [
                    new DCCResponsiblePerson(
                        new DCCContactNotStrict("Dr. Erika Mustermann", EMail: "erika.mustermann@ptb.de"),
                        Role:                     "Head of DC Metrology",
                        MainSigner:               true,
                        CryptElectronicSignature: true)
                ],
                customer: customerContact,
                statements:
                [
                    new DCCStatementMetaData(
                        Name:          "MessEV Conformity Statement",
                        CountryCodes:  [ISO3166CountryCode.DE],
                        Traceable:     true,
                        Norms:         ["MessEG", "MessEV Anlage 2", "PTB-A 50.7"],
                        Valid:         true,
                        Date:          new DateOnly(2026, 12, 19),
                        Period:        "P2Y",
                        Conformity:    DCCConformityStatus.Pass,
                        RespAuthority: labContact)
                ]);

            // Ring 2: MeasurementResults with Reference Equipment, Conditions, Calibration Table + Relative & Formula Uncertainties + Hybrid Energy
            var refAnalyzerCert = DCCHash.ComputeSha256(Encoding.UTF8.GetBytes("<ref-analyzer-cert/>"), "Reference DC Power Analyzer DCC", "PTB-REF-2026-100", inValidityRange: true, traceable: true);

            var equipmentList = new DCCMeasuringEquipmentList(
            [
                new DCCMeasuringEquipment(
                    Name:              "Precision DC Power Reference Standard",
                    Certificate:       refAnalyzerCert,
                    Model:             "LMG671-PTB",
                    Identifications:   [new DCCIdentification(DCCIdentificationIssuer.CalibrationLaboratory, "INV-8841")],
                    InstalledSoftware: [new DCCSoftware("LMG-FW", "7.12", DCCSoftwareKind.Firmware)])
            ]);

            var conditions = new[]
            {
                new DCCInfluenceCondition(
                    Name: "Ambient Air Temperature",
                    Data: DCCDataBlock.FromQuantities(
                        DCCQuantity.FromDSI(
                            Celsius.FromC(23.1m).ToDSIReal(uncertainty: new MeasurementUncertainty(0.2m, CoverageFactor: 2m, CoverageProbability: 0.95)),
                            name: "T_amb"))),
                // DCC v3.4.0-rc.4 allows status-only influenceCondition without <dcc:data>
                new DCCInfluenceCondition(
                    Name:   "Adjustment State",
                    Status: DCCItemStatus.AfterAdjustment)
            };

            MetrologicalValue[] voltagePoints =
            [
                MetrologicalValue.Parse("(200.00 ±0.04) V, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(500.00 ±0.08) V, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(800.00 ±0.12) V, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(1000.00 ±0.15) V, k=2, p=0.95, dist=normal")
            ];

            var voltageCurveQuantity = new DCCQuantity(
                Value:      DCCQuantityValue.FromDSI(voltagePoints.ToDSIRealListXmlList()),
                Name:       "DC Voltage Calibration Curve",
                References: DCCReferenceAttributes.WithRefType("basic_measuredValue", id: "qty_u_curve"),
                Uncertainties: new DCCUncertaintyList(
                [
                    DCCUncertaintyEntry.FromRelative(
                        DCCRelativeUncertainty.FromXmlList(
                            values:                [0.020m, 0.016m, 0.015m, 0.015m],
                            units:                 [DCCRelativeUncertaintyUnit.Percent],
                            coverageFactors:       [2m],
                            coverageProbabilities: [0.95],
                            distributions:         ["normal"]),
                        name: "Relative Expanded Uncertainty"),
                    DCCUncertaintyEntry.FromFormula(
                        new DCCFormulaUncertainty(
                            Formula: DCCFormula.FromLatex(
                                @"U(V) = a + b \cdot V",
                                parameters:
                                [
                                    new DCCPrimitiveQuantity(new DSIReal(0.02m,    @"\volt"), Name: "a"),
                                    new DCCPrimitiveQuantity(new DSIReal(0.00013m, @"\one"),  Name: "b")
                                ],
                                variables:
                                [
                                    DCCFormulaVariable.FromUnit(@"\volt", name: "V", inputQuantityRefList: new DCCRefList(["qty_u_curve"]))
                                ],
                                codomainUnit: @"\volt"),
                            CoverageFactor:      2m,
                            CoverageProbability: 0.95),
                        name: "Linear Uncertainty Model")
                ]));

            var hybridBillingEnergyQuantity = DCCQuantity.FromDSI(
                MetrologicalValue.Parse("(50.000 ±0.025) kWh, k=2, p=0.95, dist=normal").ToDSIHybridWithCoherentSI(label: "E_del"),
                name:    "Delivered Eichrecht Billing Energy",
                refType: "basic_measuredValue",
                id:      "qty_e_hybrid");

            var resultTable = new DCCResultDataList(
                entries:
                [
                    voltageCurveQuantity,
                    hybridBillingEnergyQuantity,
                    DCCListEntry.FromRefList(new DCCRefList(["qty_u_curve", "qty_e_hybrid"], id: "ref_summary"))
                ],
                name:          "DC Output Calibration Matrix",
                listDimension: 1);

            var measurementResults = new DCCMeasurementResultList(
                measurementResults:
                [
                    new DCCMeasurementResult(
                        name: "DC High-Power Metering Calibration",
                        measurands:
                        [
                            new DCCMeasurand(
                                Name:               "DC Output Energy & Voltage",
                                InformationSources: [new DCCInformationSource("IEC 62053-41:2021", "Clause 8")])
                        ],
                        usedMethods:
                        [
                            new DCCUsedMethod(
                                Name:  "Comparison with Reference DC Power Standard",
                                Norms: ["PTB-A 20.1", "IEC 62053-41"])
                        ],
                        measuringEquipments: equipmentList,
                        influenceConditions: conditions,
                        results:
                        [
                            new DCCResult("Calibration Results After Adjustment", new DCCDataBlock([resultTable]))
                        ])
                ]);

            // Ring 3: Custom EVSE / OCMF public key metadata in foreign namespace
            XNamespace evseNs = "https://openchargingcloud.org/ns/dcc-evse";
            var comment = new DCCComment(
            [
                new XElement(
                    evseNs + "ocmfIdentity",
                    new XAttribute("publicKeyAlgorithm", "ECDSA-secp256r1"),
                    "3059301306072A8648CE3D020106082A8648CE3D03010703420004...")
            ]);

            // Ring 4: Embedded human-readable PDF report
            var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7\n% PTB DCC Human-Readable Summary\n%%EOF\n");
            var document = new DCCByteData("PTB-EVSE-2026-0042.pdf", "application/pdf", pdfBytes, name: "Calibration Certificate PDF");

            var certificate = new DigitalCalibrationCertificate(
                administrativeData: adminData,
                measurementResults: measurementResults,
                reportTitle:        DCCText.Multilingual((ISO639LanguageCode.German, "Kalibrierschein"), (ISO639LanguageCode.English, "Calibration Certificate")),
                comment:            comment,
                document:           document);

            // 1. Validate offline against PTB DCC v3.4.0 + D-SI v2.3.0 XSDs
            var validation = certificate.Validate();
            Assert.That(validation.IsValid,  Is.True, String.Join(Environment.NewLine, validation.Errors));
            Assert.That(validation.Warnings, Is.Empty);

            // 2. Full XML serialization & parsing roundtrip
            var xmlText  = certificate.ToXmlString();
            var reparsed = DigitalCalibrationCertificate.Parse(xmlText, validateSchema: true);

            var allQuantities = reparsed.MeasurementResults.EnumerateAllQuantities().ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reparsed.ReportTitle?.GetPreferredText(ISO639LanguageCode.German),  Is.EqualTo("Kalibrierschein"));
                Assert.That(reparsed.ReportTitle?.GetPreferredText(ISO639LanguageCode.English), Is.EqualTo("Calibration Certificate"));
                Assert.That(reparsed.AdministrativeData.Items.Items[0].SubItems?.Items[0].Model, Is.EqualTo("MCAP-1000V-500A"));
                Assert.That(reparsed.AdministrativeData.CoreData.PreviousReport?.Verify(previousPayload), Is.True);
                Assert.That(reparsed.Comment?.Elements, Has.Count.EqualTo(1));
                Assert.That(reparsed.Document?.Data, Is.EqualTo(pdfBytes));
                Assert.That(allQuantities, Has.Length.EqualTo(2));

                // Extract billing kWh directly from the reparsed <si:hybrid> DCC quantity via MetrologicalCBOR.NET
                Assert.That(allQuantities[1].TryToMetrologicalValue(out var extractedEnergy, UnitOfMeasure.WattHour), Is.True);
                Assert.That(extractedEnergy.TryToWattHour(out var wh), Is.True);
                Assert.That(wh.kWh, Is.EqualTo(50.000m));
            }
        }

        [Test]
        public void XmlDigitalSignature_SignWithX509Certificate_PassesSchemaAndDetectsAnyTampering()
        {
            var baseDoc = XDocument.Load(MinimalExamplePath);
            var cert    = DigitalCalibrationCertificate.Parse(baseDoc, validateSchema: true);

            // Replace placeholder <dcc:text> with a calibrated 800.00 V MetrologicalValue quantity
            var measured800V = new MetrologicalValue(
                800.00m,
                UnitOfMeasure.Volt,
                Uncertainty: new MeasurementUncertainty(0.12m, CoverageFactor: 2m, CoverageProbability: 0.95, Distribution: UncertaintyDistribution.Normal));

            var updatedResults = new DCCMeasurementResultList(
            [
                new DCCMeasurementResult(
                    name: "DC Voltage Test",
                    results:
                    [
                        new DCCResult("DC Voltage", DCCDataBlock.FromQuantities(DCCQuantity.FromMetrological(measured800V, "U_DC")))
                    ])
            ]);

            var calibratedCert = cert with
            {
                ReportTitle        = DCCText.From("Signed DC Charger Calibration Certificate", ISO639LanguageCode.English),
                MeasurementResults = updatedResults
            };

            using var rsa = RSA.Create(2048);
            var certReq   = new CertificateRequest("CN=PTB Digital Calibration Seal, O=GraphDefined GmbH, C=DE", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var x509 = certReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(2));

            // 1. Sign certificate & verify both XMLDSig + offline PTB DCC v3.4.0 / XMLDSig XSD schema!
            var signedXml    = calibratedCert.SignToXmlString(x509, signatureId: "sig-ptb-seal-1");
            var verification = DCCXmlSignature.Verify(signedXml, x509, validateSchema: true);
            var verifyEmbed  = DCCXmlSignature.Verify(signedXml, trustedKey: null, validateSchema: true);
            var parsedSigned = DigitalCalibrationCertificate.Parse(signedXml, validateSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(verification.IsSigned,       Is.True);
                Assert.That(verification.SignatureCount, Is.EqualTo(1));
                Assert.That(verification.AllValid,       Is.True, String.Join(Environment.NewLine, verification.Errors));
                Assert.That(verification.Errors,         Is.Empty);

                Assert.That(verifyEmbed.AllValid,        Is.True);
                Assert.That(verifyEmbed.SignerSubjects,  Has.Some.Contains("CN=PTB Digital Calibration Seal"));
                Assert.That(parsedSigned.Signatures,     Has.Count.EqualTo(1));
            }

            // 2. Tamper with a single digit in <si:value>800.00</si:value> -> signature verification MUST fail!
            var tamperedXml    = signedXml.Replace("<si:value>800.00</si:value>", "<si:value>800.01</si:value>", StringComparison.Ordinal);
            var tamperedResult = DCCXmlSignature.Verify(tamperedXml, x509, validateSchema: true);

            Assert.That(tamperedResult.IsSigned, Is.True);
            Assert.That(tamperedResult.AllValid, Is.False);
            Assert.That(tamperedResult.Errors,   Is.Not.Empty);

            // 3. Verify intact signedXml against a different RSA public key -> verification MUST fail!
            using var wrongRsa    = RSA.Create(2048);
            var wrongKeyCheck     = DCCXmlSignature.Verify(signedXml, wrongRsa, validateSchema: true);
            Assert.That(wrongKeyCheck.AllValid, Is.False);
        }

        [Test]
        public void Location_RepeatedChoiceFields_PreservesAllElementsAndOrderAcrossRoundtrip()
        {
            var doc = XDocument.Load(MinimalExamplePath);
            var labLocation = doc.Descendants(DCCSchema.Namespace + "calibrationLaboratory")
                                 .Descendants(DCCSchema.Namespace + "location")
                                 .Single();
            labLocation.Element(DCCSchema.Namespace + "city")!.Value = "Jena";
            labLocation.Add(new XElement(DCCSchema.Namespace + "city", "Berlin"));
            labLocation.Add(new XElement(DCCSchema.Namespace + "postCode", "07743"));
            labLocation.Add(new XElement(DCCSchema.Namespace + "city", "Köln"));

            var xml      = doc.ToString(SaveOptions.DisableFormatting);
            var parsed   = DigitalCalibrationCertificate.Parse(xml, validateSchema: true);
            var location = parsed.AdministrativeData.CalibrationLaboratory.Contact.Location;

            var serialized = parsed.ToXmlString();
            var reparsed   = DigitalCalibrationCertificate.Parse(serialized, validateSchema: true);
            var roundtrip  = reparsed.AdministrativeData.CalibrationLaboratory.Contact.Location;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(location.City, Is.EqualTo("Jena"));
                Assert.That(location.PostCode, Is.EqualTo("07743"));
                Assert.That(location.Fields, Has.Count.EqualTo(4));
                Assert.That(location.Fields.Select(f => (f.Kind, f.TextValue)), Is.EqualTo(new[]
                {
                    (DCCLocationFieldKind.City,     (String?)"Jena"),
                    (DCCLocationFieldKind.City,     (String?)"Berlin"),
                    (DCCLocationFieldKind.PostCode, (String?)"07743"),
                    (DCCLocationFieldKind.City,     (String?)"Köln")
                }));
                Assert.That(roundtrip, Is.EqualTo(location));
                Assert.That(DCCSchema.Validate(XDocument.Parse(serialized)).IsValid, Is.True);
            }
        }
    }

}
