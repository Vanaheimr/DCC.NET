using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    public sealed partial class DCCSignaturePqcAndHybridTests
    {
        private static readonly XNamespace Dsig = DCCSchema.XmlDSigNamespaceUri;

        private static void CheckClassicalXml(String xml, DCCSignatureVerificationResult result,
                                              String uri, String digest, Int32 signatureSize)
        {
            var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            var sig = doc.Root!.Elements(Dsig + "Signature").Single();
            var method = sig.Descendants(Dsig + "SignatureMethod").Single();
            Assert.That(result.AllValid, Is.True, String.Join(Environment.NewLine, result.Errors));
            Assert.That(result.Signatures.Single().Family, Is.EqualTo(DCCSignatureFamily.Classical));
            Assert.That(result.Signatures.Single().AlgorithmUri, Is.EqualTo(uri));
            Assert.That(result.Signatures.Single().SignatureId, Is.EqualTo("classical"));
            Assert.That(result.IsQuantumResistant, Is.False);
            Assert.That(method.HasElements, Is.False);
            Assert.That((String?) sig.Descendants(Dsig + "DigestMethod").Single().Attribute("Algorithm"), Is.EqualTo(digest));
            Assert.That(Convert.FromBase64String(sig.Element(Dsig + "SignatureValue")!.Value), Has.Length.EqualTo(signatureSize));
            Assert.That(DCCXmlSignature.Verify(xml).AllValid, Is.True);
            Assert.That(DCCXmlSignature.Verify(xml, policy: DCCSignaturePolicy.RequirePostQuantum).AllValid, Is.False);
            Assert.That(DCCXmlSignature.Verify(xml, policy: DCCSignaturePolicy.RequireHybrid).AllValid, Is.False);

            method.Add(new XElement(Dsig + "HMACOutputLength", 256));
            var invalid = DCCXmlSignature.Verify(doc.ToString(SaveOptions.DisableFormatting), validateSchema: false);
            Assert.That(invalid.AllValid, Is.False);
            Assert.That(invalid.Errors.Single(), Does.Contain("does not accept parameters"));
        }

        [TestCase("SHA256", false, "rsa-sha256",      SignedXml.XmlDsigSHA256Url)]
        [TestCase("SHA384", false, "rsa-sha384",      SignedXml.XmlDsigSHA384Url)]
        [TestCase("SHA512", false, "rsa-sha512",      SignedXml.XmlDsigSHA512Url)]
        [TestCase("SHA256", true,  "sha256-rsa-MGF1", SignedXml.XmlDsigSHA256Url)]
        [TestCase("SHA384", true,  "sha384-rsa-MGF1", SignedXml.XmlDsigSHA384Url)]
        [TestCase("SHA512", true,  "sha512-rsa-MGF1", SignedXml.XmlDsigSHA512Url)]
        public void RsaXmlSignature_SelectsHashAndPadding(String hash, Boolean pss, String method, String digest)
        {
            var dcc = CreateSampleCalibratedDcc();
            using var key = RSA.Create(2048);
            using var other = RSA.Create(2048);
            var padding = pss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;
            var uri = (pss ? "http://www.w3.org/2007/05/" : "http://www.w3.org/2001/04/") + "xmldsig-more#" + method;
            var xml = dcc.SignToXmlString(key, new HashAlgorithmName(hash), padding, signatureId: "classical");
            CheckClassicalXml(xml, DCCXmlSignature.Verify(xml, key), uri, digest, key.KeySize / 8);
            Assert.That(DCCXmlSignature.Verify(xml, other).AllValid, Is.False);
            Assert.That(DCCXmlSignature.Verify(xml.Replace(uri, "http://www.w3.org/2007/05/xmldsig-more#rsa-pss"), key).AllValid, Is.False);

            var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            doc.Descendants(Dsig + "Modulus").Single().Value = "invalid!";
            Assert.That(DCCXmlSignature.Verify(doc.ToString(SaveOptions.DisableFormatting), validateSchema: false).AllValid, Is.False);
            XNamespace ds11 = "http://www.w3.org/2009/xmldsig11#";
            var spki = key.ExportSubjectPublicKeyInfo();
            var der = new XElement(ds11 + "DEREncodedKeyValue", Convert.ToBase64String(spki));
            doc.Descendants(Dsig + "KeyValue").Single().ReplaceWith(der);
            Assert.That(DCCXmlSignature.Verify(doc.ToString(SaveOptions.DisableFormatting)).AllValid, Is.True);
            der.Value = Convert.ToBase64String([.. spki, 0]);
            Assert.That(DCCXmlSignature.Verify(doc.ToString(SaveOptions.DisableFormatting)).AllValid, Is.False);
        }

        [TestCase(DCCEdDsaAlgorithm.Ed25519, "ed25519", SignedXml.XmlDsigSHA256Url, 64)]
        [TestCase(DCCEdDsaAlgorithm.Ed448,   "ed448",   SignedXml.XmlDsigSHA512Url, 114)]
        public void EdDsaXmlSignature_SupportsTrustedAndEmbeddedKeys(DCCEdDsaAlgorithm algorithm, String method,
                                                                   String digest, Int32 signatureSize)
        {
            using var key = DCCPortableEdDsa.GenerateKey(algorithm);
            using var other = DCCPortableEdDsa.GenerateKey(algorithm);
            using var trusted = DCCPortableEdDsa.ImportSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo());
            var xml = CreateSampleCalibratedDcc().SignToXmlString(key, signatureId: "classical");
            var uri = "http://www.w3.org/2021/04/xmldsig-more#eddsa-" + method;
            CheckClassicalXml(xml, DCCXmlSignature.Verify(xml, trusted), uri, digest, signatureSize);
            Assert.That(DCCPortableEdDsa.VerifyEmbedded(xml).AllValid, Is.True);
            Assert.That(DCCXmlSignature.Verify(xml, other).AllValid, Is.False);
            var replaced = xml.Replace(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
                                       Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()));
            Assert.That(DCCPortableEdDsa.VerifyEmbedded(replaced).AllValid, Is.False);
            Assert.That(DCCXmlSignature.Verify(replaced, trusted).AllValid, Is.True);
        }

        [TestCase(DCCEdDsaAlgorithm.Ed25519)]
        [TestCase(DCCEdDsaAlgorithm.Ed448)]
        public void EdDsaXmlSignature_CarriesX509PublicKey(DCCEdDsaAlgorithm algorithm)
        {
            using var ed = DCCPortableEdDsa.GenerateKey(algorithm);
            using var issuer = RSA.Create(2048);
            var publicKey = PublicKey.CreateFromSubjectPublicKeyInfo(ed.ExportSubjectPublicKeyInfo(), out _);
            var request = new CertificateRequest(new X500DistinguishedName("CN=DCC signer"), publicKey, HashAlgorithmName.SHA256);
            var now = DateTimeOffset.UtcNow;
            using var certificate = request.Create(new X500DistinguishedName("CN=DCC test issuer"),
                                                   X509SignatureGenerator.CreateForRSA(issuer, RSASignaturePadding.Pkcs1),
                                                   now.AddDays(-1), now.AddDays(1), new Byte[] { 1 });
            var xml = CreateSampleCalibratedDcc().SignToXmlString(ed, certificate);
            var result = DCCPortableEdDsa.VerifyEmbedded(xml);
            Assert.That(result.AllValid, Is.True, String.Join(Environment.NewLine, result.Errors));
            Assert.That(result.Signatures.Single().SignerSubject, Is.EqualTo(certificate.Subject));
            Assert.That(DCCXmlSignature.Verify(xml, certificate).AllValid, Is.True);
        }

        [TestCase(DCCEdDsaAlgorithm.Ed25519)]
        [TestCase(DCCEdDsaAlgorithm.Ed448)]
        public void EdDsaXmlSignature_CoSignsWithMLDsa(DCCEdDsaAlgorithm algorithm)
        {
            if (!MLDsa.IsSupported)
                Assert.Ignore("ML-DSA is unavailable on this platform.");

            using var ed = DCCPortableEdDsa.GenerateKey(algorithm);
            using var ml = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
            using var classical = DCCSigningCredential.FromEdDsa(ed);
            using var pq = DCCSigningCredential.FromMLDsa(ml);
            var xml = CreateSampleCalibratedDcc().SignHybridDualToXmlString(classical, pq);
            using var trustedEd = DCCVerificationKey.FromEdDsa(ed);
            using var trustedMl = DCCVerificationKey.FromMLDsa(ml);
            const DCCSignaturePolicy policy = DCCSignaturePolicy.RequireHybrid;
            Assert.That(DCCXmlSignature.Verify(xml, trustedKeys: [trustedMl, trustedEd], policy: policy).AllValid, Is.True);
            Assert.That(DCCPortableEdDsa.VerifyEmbedded(xml, policy: policy).AllValid, Is.True);
            Assert.That(DCCXmlSignature.Verify(xml, ed, policy: policy).AllValid, Is.False);
        }
    }

}
