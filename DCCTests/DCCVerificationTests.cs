using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCVerificationTests
    {
        private static String Minimal
            => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml"));

        [TestCase(false)]
        [TestCase(true)]
        public void SeparatesTrustPolicyAndDomainChecks(Boolean cose)
        {
            var cert = DigitalCalibrationCertificate.Parse(Minimal.Replace(">1.0.0<", ">v1.0.0<", StringComparison.Ordinal));
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var vk = DCCVerificationKey.FromECDsa(key);
            using var wrong = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var other = DCCVerificationKey.FromECDsa(wrong);
            var xml = cert.SignToXmlString(key);
            var bytes = cert.SignToMcborBytes(key);

            DCCVerificationResult Check(DCCVerificationKey[]? keys, Boolean profile = true,
                                        DCCSignaturePolicy policy = DCCSignaturePolicy.RequireAllPresentValid)
                => cose ? DCCMcborSignature.Verify(bytes, keys, true, profile, policy)
                        : DCCXmlSignature.Verify(xml, keys, true, profile, policy);

            var trusted = Check([other, vk]);
            Assert.That(trusted.Accepted, Is.True);
            Assert.That(trusted.DomainValidity, Is.EqualTo(DCCCheckStatus.Valid));
            Assert.That(trusted.Authenticated, Is.True);
            Assert.That(trusted.KeyTrust, Is.EqualTo(DCCKeyTrust.Trusted));
            Assert.That(trusted is DCCSignatureVerificationResult x ? x.Signatures.Single().TrustedKeyIndex :
                        ((DCCMcborSignatureVerificationResult) trusted).Signatures.Single().TrustedKeyIndex, Is.EqualTo(1));

            var embedded = Check(null);
            Assert.That(embedded.AllValid, Is.True);
            Assert.That(embedded.Authenticated || embedded.Accepted, Is.False);
            Assert.That(embedded.KeyTrust, Is.EqualTo(DCCKeyTrust.Untrusted));
            var empty = Check([]);
            Assert.That(empty.Integrity, Is.EqualTo(DCCIntegrity.NotChecked));
            Assert.That(empty.KeyTrust, Is.EqualTo(DCCKeyTrust.NotEstablished));
            Assert.That(empty.AllValid || empty.Accepted, Is.False);
            var mismatch = Check([other]);
            Assert.That(mismatch.Integrity, Is.EqualTo(DCCIntegrity.Invalid));
            Assert.That(mismatch.PolicyStatus, Is.EqualTo(DCCCheckStatus.NotChecked));
            Assert.That(mismatch.DomainValidity, Is.EqualTo(DCCCheckStatus.Valid));

            var partial = Check([vk], false);
            Assert.That(partial.AllValid, Is.True);
            Assert.That(partial.DomainValidity, Is.EqualTo(DCCCheckStatus.NotChecked));
            Assert.That(partial.Accepted, Is.False);
            var policy = Check([vk], policy: DCCSignaturePolicy.RequireHybrid);
            Assert.That(policy.Authenticated, Is.True);
            Assert.That(policy.PolicyStatus, Is.EqualTo(DCCCheckStatus.Invalid));
            Assert.That(policy.AllValid || policy.Accepted, Is.False);

            var bad = DigitalCalibrationCertificate.Parse(Minimal);
            DCCVerificationResult invalid = cose
                ? DCCMcborSignature.Verify(bad.SignToMcborBytes(key), [vk], false, true)
                : DCCXmlSignature.Verify(bad.SignToXmlString(key), [vk], false, true);
            Assert.That(invalid.Authenticated, Is.True);
            Assert.That(invalid.PolicyStatus, Is.EqualTo(DCCCheckStatus.Valid));
            Assert.That(invalid.Schema, Is.EqualTo(DCCCheckStatus.Valid));
            Assert.That(invalid.DomainValidity, Is.EqualTo(DCCCheckStatus.Invalid));
            Assert.That(invalid.Profile!.Findings.Any(f => f.Id == "RELEASE"), Is.True);
            Assert.That(invalid.AllValid || invalid.Accepted, Is.False);
        }

        [Test]
        public void DistinguishesMalformedAndUnsignedDocuments()
        {
            var cert = DigitalCalibrationCertificate.Parse(Minimal);
            Assert.That(DCCXmlSignature.Verify(Minimal).Integrity, Is.EqualTo(DCCIntegrity.Unsigned));
            Assert.That(DCCMcborSignature.Verify(cert.ToMcborBytes()).Integrity, Is.EqualTo(DCCIntegrity.Unsigned));
            Assert.That(DCCXmlSignature.Verify("<").Integrity, Is.EqualTo(DCCIntegrity.NotChecked));
            Assert.That(DCCMcborSignature.Verify(new Byte[] { 0xff }).Integrity, Is.EqualTo(DCCIntegrity.NotChecked));
        }
    }

}
