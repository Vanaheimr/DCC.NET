#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCNegativeValidationAndSecurityTests
    {
        private static String MinimalExamplePath
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml");

        private static XDocument LoadMinimalClone()
            => XDocument.Load(MinimalExamplePath);

        #region 1. Hardened Offline XML Security (DTD / XXE / Entity Expansion Prohibition)

        private static readonly String[] ProhibitedDtdAndXxePayloads =
        [
            // 1. Plain DOCTYPE declaration
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE digitalCalibrationCertificate>
            <dcc:digitalCalibrationCertificate xmlns:dcc="https://ptb.de/dcc" schemaVersion="3.4.0-rc.4"/>
            """,

            // 2. Classic XXE external file entity attack
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE foo [
              <!ENTITY xxe SYSTEM "file:///etc/passwd">
            ]>
            <dcc:digitalCalibrationCertificate xmlns:dcc="https://ptb.de/dcc" schemaVersion="3.4.0-rc.4">
              <dcc:reportTitle><dcc:content>&xxe;</dcc:content></dcc:reportTitle>
            </dcc:digitalCalibrationCertificate>
            """,

            // 3. Internal entity expansion bomb ("Billion Laughs" seed)
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE lolz [
              <!ENTITY lol "lol">
              <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
            ]>
            <dcc:digitalCalibrationCertificate xmlns:dcc="https://ptb.de/dcc" schemaVersion="3.4.0-rc.4">
              <dcc:reportTitle><dcc:content>&lol2;</dcc:content></dcc:reportTitle>
            </dcc:digitalCalibrationCertificate>
            """
        ];

        [TestCaseSource(nameof(ProhibitedDtdAndXxePayloads))]
        public async Task ProhibitedDtdAndXxePayloads_AreBlockedAcrossSyncAndAsyncValidatorsAndParsers(String maliciousXml)
        {
            var utf8Bytes = Encoding.UTF8.GetBytes(maliciousXml);

            using var syncStream = new MemoryStream(utf8Bytes);
            var syncValidation   = DCCSchema.Validate(syncStream);

            await using var asyncStream = new MemoryStream(utf8Bytes);
            var asyncValidation         = await DCCSchema.ValidateAsync(asyncStream);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(syncValidation.IsValid,  Is.False);
                Assert.That(syncValidation.Errors,   Has.Some.Contains("DTD").IgnoreCase);

                Assert.That(asyncValidation.IsValid, Is.False);
                Assert.That(asyncValidation.Errors,  Has.Some.Contains("DTD").IgnoreCase);

                Assert.Throws<XmlException>(() => DigitalCalibrationCertificate.Parse(maliciousXml));
            }

            _ = await Assert.ThrowsAsync<XmlException>(async () =>
            {
                await using var parseStream = new MemoryStream(utf8Bytes);
                _ = await DigitalCalibrationCertificate.LoadAsync(parseStream);
            });
        }

        [Test]
        public async Task MalformedAndEmptyXmlStreams_ReportStructuredValidationErrorsWithoutThrowing()
        {
            var truncatedBytes = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><dcc:digitalCalibrationCertificate xmlns:dcc=\"https://ptb.de/dcc\" schemaVersion=\"3.4.0-rc.4\"><dcc:unclosed>");
            var emptyBytes     = Array.Empty<Byte>();

            using var s1       = new MemoryStream(truncatedBytes);
            var syncTruncated  = DCCSchema.Validate(s1);

            await using var s2 = new MemoryStream(truncatedBytes);
            var asyncTruncated = await DCCSchema.ValidateAsync(s2);

            using var s3       = new MemoryStream(emptyBytes);
            var syncEmpty      = DCCSchema.Validate(s3);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(syncTruncated.IsValid,  Is.False);
                Assert.That(syncTruncated.Errors,   Has.Some.Contains("XML syntax error"));

                Assert.That(asyncTruncated.IsValid, Is.False);
                Assert.That(asyncTruncated.Errors,  Has.Some.Contains("XML syntax error"));

                Assert.That(syncEmpty.IsValid,      Is.False);
                Assert.That(syncEmpty.Errors,       Is.Not.Empty);
            }
        }

        #endregion

        #region 2. PTB DCC v3.4.0 & D-SI v2.3.0 Negative XSD Conformance Vectors

        [TestCase("dccSoftware")]
        [TestCase("coreData")]
        [TestCase("items")]
        [TestCase("calibrationLaboratory")]
        [TestCase("respPersons")]
        [TestCase("customer")]
        public void Validate_MissingRequiredAdministrativeSection_IsRejectedByXsdAndParser(String requiredElementName)
        {
            var doc = LoadMinimalClone();
            var dcc = DCCSchema.Namespace;

            doc.Root!
               .Element(dcc + "administrativeData")!
               .Element(dcc + requiredElementName)!
               .Remove();

            var validation = DCCSchema.Validate(doc);
            var parsedOk   = DigitalCalibrationCertificate.TryParse(doc, validateSchema: false, out _);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(validation.IsValid, Is.False);
                Assert.That(validation.Errors,  Is.Not.Empty);
                Assert.That(parsedOk,           Is.False);
            }
        }

        [Test]
        public void Validate_WrongRootElementSequenceOrder_CommentBeforeMeasurementResults_IsRejected()
        {
            var doc = LoadMinimalClone();
            var dcc = DCCSchema.Namespace;

            // dcc:comment is only valid AFTER dcc:measurementResults, never before
            doc.Root!.Element(dcc + "measurementResults")!
               .AddBeforeSelf(new XElement(dcc + "comment"));

            var validation = DCCSchema.Validate(doc);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(validation.IsValid, Is.False);
                Assert.That(validation.Errors,  Has.Some.Contains("comment"));
            }
        }

        [TestCase("countryCodeISO3166_1",      "DEU",        "ISO 3166-1 must be 2 uppercase letters")]
        [TestCase("countryCodeISO3166_1",      "de",         "ISO 3166-1 must not be lowercase")]
        [TestCase("usedLangCodeISO639_1",      "eng",        "ISO 639-1 must be 2 lowercase letters")]
        [TestCase("mandatoryLangCodeISO639_1", "EN",         "ISO 639-1 must not be uppercase")]
        [TestCase("beginPerformanceDate",      "2026-02-29", "2026 is not a leap year")]
        [TestCase("endPerformanceDate",        "2026-13-01", "Month 13 is invalid")]
        [TestCase("performanceLocation",       "marsBase",   "Not in stringPerformanceLocationType enumeration")]
        [TestCase("uniqueIdentifier",          "   ",        "notEmptyStringType rejects whitespace-only strings")]
        public void Validate_InvalidCoreDataLexicalFacets_AreRejectedByXsd(String elementName, String invalidValue, String reason)
        {
            var doc = LoadMinimalClone();
            var dcc = DCCSchema.Namespace;

            doc.Root!
               .Element(dcc + "administrativeData")!
               .Element(dcc + "coreData")!
               .Element(dcc + elementName)!.Value = invalidValue;

            var validation = DCCSchema.Validate(doc);

            Assert.That(validation.IsValid, Is.False, reason);
            Assert.That(validation.Errors,  Is.Not.Empty);
        }

        [TestCase("800,00", "2",   "0.95", "Decimal comma is prohibited in xs:double / si:decimalType")]
        [TestCase("800.00", "0.5", "0.95", "GUM coverageFactor < 1.0 is prohibited by SI_Format.xsd")]
        [TestCase("800.00", "2",   "1.25", "GUM coverageProbability > 1.0 is prohibited by SI_Format.xsd")]
        [TestCase("800.00", "2",  "-0.05", "GUM coverageProbability < 0.0 is prohibited by SI_Format.xsd")]
        public void Validate_InvalidDSINumericAndUncertaintyFacets_AreRejectedByXsdAndModelParser(
            String rawValue,
            String rawCoverageFactor,
            String rawCoverageProbability,
            String reason)
        {
            var doc = LoadMinimalClone();
            var dcc = DCCSchema.Namespace;
            var si  = DCCSchema.SINamespace;

            var invalidQuantity = new XElement(
                dcc + "quantity",
                new XElement(
                    si + "real",
                    new XElement(si + "value", rawValue),
                    new XElement(si + "unit",  @"\volt"),
                    new XElement(
                        si + "measurementUncertaintyUnivariate",
                        new XElement(
                            si + "expandedMU",
                            new XElement(si + "valueExpandedMU",     "0.12"),
                            new XElement(si + "coverageFactor",      rawCoverageFactor),
                            new XElement(si + "coverageProbability", rawCoverageProbability)))));

            doc.Descendants(dcc + "data").Single().ReplaceNodes(invalidQuantity);

            var validation = DCCSchema.Validate(doc);
            var parsedOk   = DigitalCalibrationCertificate.TryParse(doc, validateSchema: false, out _);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(validation.IsValid, Is.False, reason);
                Assert.That(parsedOk,           Is.False, reason);
            }
        }

        [Test]
        public void Validate_DuplicateXsId_And_DanglingXsIdRef_AreRejectedByOfflineXsd()
        {
            // 1. Duplicate xs:ID across two elements
            var dupDoc = LoadMinimalClone();
            var dcc    = DCCSchema.Namespace;
            dupDoc.Descendants(dcc + "item").Single().SetAttributeValue("id", "dup_id_1");
            dupDoc.Descendants(dcc + "result").Single().SetAttributeValue("id", "dup_id_1");

            var dupResult = DCCSchema.Validate(dupDoc);

            // 2. Dangling xs:IDREF pointing to a non-existent xs:ID
            var danglingDoc = LoadMinimalClone();
            danglingDoc.Descendants(dcc + "result").Single().SetAttributeValue("refId", "missing_target_id");

            var danglingResult = DCCSchema.Validate(danglingDoc);

            // 3. DCCCustomXml rejects child elements in the https://ptb.de/dcc namespace (must be ##other)
            var invalidCustom = new DCCCustomXml(new XElement(dcc + "illegalDccNamespaceChild"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dupResult.IsValid,      Is.False);
                Assert.That(danglingResult.IsValid, Is.False);
                Assert.Throws<InvalidOperationException>(() =>
                {
                    var cert = DigitalCalibrationCertificate.Parse(LoadMinimalClone()) with
                    {
                        MeasurementResults = new DCCMeasurementResultList(
                        [
                            new DCCMeasurementResult("Invalid Custom XML", [new DCCResult("R", new DCCDataBlock([DCCDataItem.FromCustomXml(invalidCustom)]))])
                        ])
                    };
                    _ = cert.ToXDocument();
                });
            }
        }

        #endregion

        #region 3. SI Prefix-Folding Safety & All-24-Prefix Metrology Invariants

        [Test]
        public void DSIUnit_ExponentiatedPrefixes_FoldOrScaleSafelyWithoutCorruptingValues()
        {
            // 1. \kilo\metre\tothe{2} -> (10^3)^2 m^2 = 10^6 m^2 (Mega)
            var km2Unit = new DSIUnit(@"\kilo\metre\tothe{2}");
            var km2Real = new DSIReal(3.50m, km2Unit, Uncertainty: new DSIExpandedMU(0.05m, 2m, 0.95, "normal"));

            // 2. \centi\metre\tothe{3} -> (10^-2)^3 m^3 = 10^-6 m^3 (Micro)
            var cm3Real = new DSIReal(250.0m, new DSIUnit(@"\centi\metre\tothe{3}"));

            // 3. \milli\second\tothe{-1} -> (10^-3)^-1 s^-1 = 10^3 s^-1 (Kilo)
            var invMsReal = new DSIReal(4.00m, new DSIUnit(@"\milli\second\tothe{-1}"));

            // 4. \centi\metre\tothe{2} -> (10^-2)^2 m^2 = 10^-4 m^2 (no standard SI prefix for 10^-4 -> scales Decimal to SIPrefix.None!)
            var cm2Real = new DSIReal(50.0m, new DSIUnit(@"\centi\metre\tothe{2}"), Uncertainty: new DSIExpandedMU(0.2m, 2m, 0.95, "normal"));

            using (Assert.EnterMultipleScope())
            {
                // Direct unscaled mapping MUST refuse exponentiated prefixes
                Assert.That(km2Unit.TryToMetrologicalUnit(out _, out _), Is.False);

                Assert.That(km2Real.TryToMetrologicalValue(out var km2Mv), Is.True);
                Assert.That(km2Mv.Value,               Is.EqualTo(3.50m));
                Assert.That(km2Mv.Prefix,              Is.EqualTo(SIPrefix.Mega));
                Assert.That(km2Mv.Uncertainty?.Value,  Is.EqualTo(0.05m));

                Assert.That(cm3Real.TryToMetrologicalValue(out var cm3Mv), Is.True);
                Assert.That(cm3Mv.Value,  Is.EqualTo(250.0m));
                Assert.That(cm3Mv.Prefix, Is.EqualTo(SIPrefix.Micro));

                Assert.That(invMsReal.TryToMetrologicalValue(out var invMsMv), Is.True);
                Assert.That(invMsMv.Value,  Is.EqualTo(4.00m));
                Assert.That(invMsMv.Prefix, Is.EqualTo(SIPrefix.Kilo));

                Assert.That(cm2Real.TryToMetrologicalValue(out var cm2Mv), Is.True);
                Assert.That(cm2Mv.Prefix,             Is.EqualTo(SIPrefix.None));
                Assert.That(cm2Mv.Value,              Is.EqualTo(0.0050m));
                Assert.That(cm2Mv.Uncertainty?.Value, Is.EqualTo(0.00002m));
            }
        }

        [Test]
        public void DSIUnit_All24SIPrefixesAndHybridCoherentConversions_RoundtripCleanly()
        {
            (SIPrefix Prefix, String ExpectedDsiToken)[] all24Prefixes =
            [
                (SIPrefix.Quecto, @"\quecto\metre"),
                (SIPrefix.Ronto,  @"\ronto\metre"),
                (SIPrefix.Yocto,  @"\yocto\metre"),
                (SIPrefix.Zepto,  @"\zepto\metre"),
                (SIPrefix.Atto,   @"\atto\metre"),
                (SIPrefix.Femto,  @"\femto\metre"),
                (SIPrefix.Pico,   @"\pico\metre"),
                (SIPrefix.Nano,   @"\nano\metre"),
                (SIPrefix.Micro,  @"\micro\metre"),
                (SIPrefix.Milli,  @"\milli\metre"),
                (SIPrefix.Centi,  @"\centi\metre"),
                (SIPrefix.Deci,   @"\deci\metre"),
                (SIPrefix.Deca,   @"\deca\metre"),
                (SIPrefix.Hecto,  @"\hecto\metre"),
                (SIPrefix.Kilo,   @"\kilo\metre"),
                (SIPrefix.Mega,   @"\mega\metre"),
                (SIPrefix.Giga,   @"\giga\metre"),
                (SIPrefix.Tera,   @"\tera\metre"),
                (SIPrefix.Peta,   @"\peta\metre"),
                (SIPrefix.Exa,    @"\exa\metre"),
                (SIPrefix.Zetta,  @"\zetta\metre"),
                (SIPrefix.Yotta,  @"\yotta\metre"),
                (SIPrefix.Ronna,  @"\ronna\metre"),
                (SIPrefix.Quetta, @"\quetta\metre")
            ];

            using (Assert.EnterMultipleScope())
            {
                foreach (var (prefix, expectedToken) in all24Prefixes)
                {
                    var mv      = new MetrologicalValue(1.25m, UnitOfMeasure.Meter, prefix);
                    var dsiReal = mv.ToDSIReal();

                    Assert.That(dsiReal.Unit.Text,                        Is.EqualTo(expectedToken));
                    Assert.That(dsiReal.TryToMetrologicalValue(out var rt), Is.True);
                    Assert.That(rt,                                       Is.EqualTo(mv));
                }

                // Additional coherent <si:hybrid> pairs: Wh -> J + Wh, Ah -> C + Ah, t -> kg + t
                var whHybrid    = new MetrologicalValue(10.0m, UnitOfMeasure.WattHour).ToDSIHybridWithCoherentSI();
                var ahHybrid    = new MetrologicalValue(2.50m, UnitOfMeasure.AmpereHour).ToDSIHybridWithCoherentSI();
                var tonneHybrid = new MetrologicalValue(1.500m, UnitOfMeasure.Tonne).ToDSIHybridWithCoherentSI();

                Assert.That(whHybrid.AreRealsPhysicallyConsistent(),    Is.True);
                Assert.That(ahHybrid.AreRealsPhysicallyConsistent(),    Is.True);
                Assert.That(tonneHybrid.AreRealsPhysicallyConsistent(), Is.True);
                Assert.That(((DSIReal) whHybrid.Representations[0]).Value,    Is.EqualTo(36_000.0m));
                Assert.That(((DSIReal) ahHybrid.Representations[0]).Value,    Is.EqualTo(9_000.00m));
                Assert.That(((DSIReal) tonneHybrid.Representations[0]).Value, Is.EqualTo(1_500.000m));
            }
        }

        #endregion

        #region 4. BSI Brainpool, NIST FIPS 205 SLH-DSA, Co-Signature Tampering & Certificate Hash-Chaining

        [Test]
        public void BsiBrainpoolEcdsaCurves_SignAndVerifyValidDccWhenSupportedByPlatform()
        {
            ECDsa? brainpoolKey = null;
            try
            {
                brainpoolKey = ECDsa.Create(ECCurve.NamedCurves.brainpoolP256r1);
            }
            catch (PlatformNotSupportedException)
            {
                Assert.Ignore("BSI brainpoolP256r1 is not supported by the underlying OS cryptographic provider.");
            }
            catch (CryptographicException)
            {
                Assert.Ignore("BSI brainpoolP256r1 is not supported by the underlying OS cryptographic provider.");
            }

            using (brainpoolKey!)
            {
                var dcc       = DigitalCalibrationCertificate.Parse(LoadMinimalClone(), validateSchema: true);
                var signedXml = dcc.SignToXmlString(brainpoolKey, signatureId: "sig-brainpool-p256r1");

                var explicitCheck = DCCXmlSignature.Verify(signedXml, brainpoolKey, validateSchema: true);
                var embeddedCheck = DCCXmlSignature.Verify(signedXml, validateSchema: true);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(explicitCheck.AllValid, Is.True, String.Join(Environment.NewLine, explicitCheck.Errors));
                    Assert.That(embeddedCheck.AllValid, Is.True, String.Join(Environment.NewLine, embeddedCheck.Errors));
                }
            }
        }

        [Test]
        public void PostQuantumSlhDsa_Fips205_SignsAndVerifiesUnderRequirePostQuantum()
        {
            var dcc            = DigitalCalibrationCertificate.Parse(LoadMinimalClone(), validateSchema: true);
            using var slhKey   = DCCSlhDsaKey.GenerateKey(SlhDsaAlgorithm.SlhDsaSha2_128f);
            var signedXml      = dcc.SignToXmlString(slhKey, signatureId: "sig-slhdsa-128f");

            var explicitCheck  = DCCXmlSignature.Verify(signedXml, slhKey, validateSchema: true, policy: DCCSignaturePolicy.RequirePostQuantum);
            var embeddedCheck  = DCCSlhDsaKey.VerifyEmbedded(signedXml, validateSchema: true, policy: DCCSignaturePolicy.RequirePostQuantum);
            var hybridRejected = DCCXmlSignature.Verify(signedXml, slhKey, validateSchema: true, policy: DCCSignaturePolicy.RequireHybrid);

            var tamperedXml    = signedXml.Replace("<dcc:content>Text</dcc:content>", "<dcc:content>Tampered</dcc:content>", StringComparison.Ordinal);
            var tamperedCheck  = DCCXmlSignature.Verify(tamperedXml, slhKey, validateSchema: true, policy: DCCSignaturePolicy.RequirePostQuantum);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(explicitCheck.AllValid,             Is.True, String.Join(Environment.NewLine, explicitCheck.Errors));
                Assert.That(explicitCheck.Signatures[0].Family, Is.EqualTo(DCCSignatureFamily.PostQuantum));
                Assert.That(explicitCheck.IsQuantumResistant,   Is.True);
                Assert.That(embeddedCheck.AllValid,             Is.True);
                Assert.That(hybridRejected.AllValid,            Is.False);
                Assert.That(tamperedCheck.AllValid,             Is.False);
            }
        }

        [Test]
        public void NegativeSignatureVectors_UnsignedDocumentCorruptedSignatureValueAndPartialCoSignatureTampering_AreRejected()
        {
            var dcc = DigitalCalibrationCertificate.Parse(LoadMinimalClone(), validateSchema: true);

            // 1. Unsigned document must NEVER pass Verify
            var unsignedResult = DCCXmlSignature.Verify(dcc.ToXmlString(), validateSchema: true);

            // 2. Dual co-signed document where ONLY the 2nd signature's SignatureValue bytes are corrupted
            using var ec1   = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var ec2   = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            using var cred1 = DCCSigningCredential.FromECDsa(ec1, signatureId: "sig-1");
            using var cred2 = DCCSigningCredential.FromECDsa(ec2, signatureId: "sig-2");

            var singleSigned = dcc.SignToXmlString(ec1, signatureId: "sig-1", allowCoSignatures: true);
            var coSigned     = DCCXmlSignature.AppendSignatureToXmlString(singleSigned, cred2);

            using var vk1 = DCCVerificationKey.FromECDsa(ec1);
            using var vk2 = DCCVerificationKey.FromECDsa(ec2);
            var intactCheck = DCCXmlSignature.Verify(coSigned, trustedKeys: [vk1, vk2], validateSchema: true);

            // Corrupt the 2nd <SignatureValue> Base64 payload while keeping XML well-formed and 1st signature untouched
            var sigDoc       = XDocument.Parse(coSigned, LoadOptions.PreserveWhitespace);
            var sigValNodes  = sigDoc.Descendants(DCCSchema.XmlDSigNamespace + "SignatureValue").ToArray();
            var rawSig2Bytes = Convert.FromBase64String(sigValNodes[1].Value.Trim());
            rawSig2Bytes[0] ^= 0xFF;
            sigValNodes[1].Value = Convert.ToBase64String(rawSig2Bytes);

            var partialTamperedXml   = sigDoc.ToString(SaveOptions.DisableFormatting);
            var partialTamperedCheck = DCCXmlSignature.Verify(partialTamperedXml, trustedKeys: [vk1, vk2], validateSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unsignedResult.IsSigned, Is.False);
                Assert.That(unsignedResult.AllValid, Is.False);

                Assert.That(intactCheck.AllValid,       Is.True, String.Join(Environment.NewLine, intactCheck.Errors));
                Assert.That(intactCheck.SignatureCount, Is.EqualTo(2));

                // 1st signature remains valid, 2nd fails -> overall AllValid MUST be false!
                Assert.That(partialTamperedCheck.AllValid,              Is.False);
                Assert.That(partialTamperedCheck.Signatures[0].IsValid, Is.True);
                Assert.That(partialTamperedCheck.Signatures[1].IsValid, Is.False);
            }
        }

        [Test]
        public void CertificateHashChaining_CreateSha256ReferenceAndSha512Base64Verification_VerifyEndToEnd()
        {
            var predecessorCert = DigitalCalibrationCertificate.Parse(LoadMinimalClone(), validateSchema: true);
            var predecessorXml  = Encoding.UTF8.GetBytes(predecessorCert.ToXmlString(SaveOptions.DisableFormatting));
            var sha256Ref       = predecessorCert.CreateSha256Reference(referral: "Predecessor DCC 2025", inValidityRange: true, traceable: true);

            var sha512Base64 = Convert.ToBase64String(SHA512.HashData(predecessorXml));
            var sha512Ref    = new DCCHash("Predecessor DCC (SHA-512 Base64)", "ID", DCCHash.Sha512Procedure, sha512Base64);

            var prevAdmin = predecessorCert.AdministrativeData;
            var successorCoreData = new DCCCoreData(
                countryCode:              ISO3166CountryCode.DE,
                usedLanguages:            [ISO639LanguageCode.English],
                mandatoryLanguages:       [ISO639LanguageCode.English],
                uniqueIdentifier:         "ID-SUCCESSOR-2026",
                beginPerformanceDate:     new DateOnly(2026, 12, 19),
                endPerformanceDate:       new DateOnly(2026, 12, 19),
                performanceLocation:      DCCPerformanceLocationKind.Laboratory,
                reportAmendedSubstituted: new DCCReportAmendedSubstituted(DCCReportAmendmentKind.Amended, "ID"),
                previousReport:           sha256Ref);

            var successorCert = predecessorCert with
            {
                AdministrativeData = new DCCAdministrativeData(
                    dccSoftware:           prevAdmin.DccSoftware,
                    coreData:              successorCoreData,
                    items:                 prevAdmin.Items,
                    calibrationLaboratory: prevAdmin.CalibrationLaboratory,
                    responsiblePersons:    prevAdmin.ResponsiblePersons,
                    customer:              prevAdmin.Customer,
                    refTypeDefinitions:    prevAdmin.RefTypeDefinitions,
                    statements:            prevAdmin.Statements)
            };

            var reparsedSuccessor = DigitalCalibrationCertificate.Parse(successorCert.ToXmlString(), validateSchema: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(sha256Ref.Verify(predecessorXml), Is.True);
                Assert.That(sha512Ref.Verify(predecessorXml), Is.True);
                Assert.That(reparsedSuccessor.AdministrativeData.CoreData.PreviousReport?.Verify(predecessorXml), Is.True);
                Assert.That(reparsedSuccessor.AdministrativeData.CoreData.PreviousReport?.Verify("wrong"u8),      Is.False);
            }
        }

        #endregion
    }

}
