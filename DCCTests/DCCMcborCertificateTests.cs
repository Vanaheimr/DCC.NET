using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    /// <summary>
    /// RFC 9360 X.509 signer binding. The fixture is shared with DCC.TS: a fixed Ed25519 test CA issued two
    /// different certificates to the same key (seed byte 42) and one to another key. No OS trust store is involved.
    /// </summary>
    [TestFixture]
    public sealed class DCCMcborCertificateTests
    {
        private const Int64 Alg       = 1;
        private const Int64 X5Chain   = 33;
        private const Int64 X5T       = 34;
        private const Int64 AlgSha256 = -16;
        private const Int64 AlgSha384 = -43;
        private const Int64 AlgSha512 = -44;

        private static readonly DCCCertificatePolicy[] AllPolicies = Enum.GetValues<DCCCertificatePolicy>();

        private DigitalCalibrationCertificate document = null!;
        private Byte[]                        payload  = null!;
        private Byte[]                        issuer   = null!;
        private Byte[]                        leaf     = null!;
        private Byte[]                        reissued = null!;
        private Byte[]                        other    = null!;
        private DCCEdDsaKey                   key      = null!;
        private DCCVerificationKey            trusted  = null!;

        [OneTimeSetUp]
        public void SetUp()
        {
            static String Asset(String name)
                => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", name), Encoding.UTF8);

            var fixture = JsonSerializer.Deserialize<Dictionary<String, String>>(Asset("cose-x509.json"))!;
            issuer      = Convert.FromBase64String(fixture["issuer"]);
            leaf        = Convert.FromBase64String(fixture["leaf"]);
            reissued    = Convert.FromBase64String(fixture["reissued"]);
            other       = Convert.FromBase64String(fixture["other"]);
            document    = DigitalCalibrationCertificate.Parse(Asset("minimal_v3.4.0.xml"), validateSchema: true);
            payload     = document.ToMcborBytes();
            key         = DCCPortableEdDsa.ImportPrivateKey(DCCEdDsaAlgorithm.Ed25519, [.. Enumerable.Repeat((Byte) 42, 32)]);
            trusted     = DCCVerificationKey.FromEdDsa(key);
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            trusted.Dispose();
            key.Dispose();
        }

        #region Helpers

        private static KeyValuePair<CBORValue, CBORValue> Header(Int64 label, CBORValue value)
            => new(CBORValue.FromInt64(label), value);

        private static KeyValuePair<CBORValue, CBORValue> Chain(params Byte[][] certificates)
            => Header(X5Chain, certificates.Length == 1
                                   ? CBORValue.FromBytes(certificates[0])
                                   : CBORValue.FromArray([.. certificates.Select(CBORValue.FromBytes)]));

        private static KeyValuePair<CBORValue, CBORValue> Thumbprint(Int64 algorithm, Byte[] hash)
            => Header(X5T, CBORValue.FromArray([CBORValue.FromInt64(algorithm), CBORValue.FromBytes(hash)]));

        private static KeyValuePair<CBORValue, CBORValue> Thumbprint(Byte[] certificate)
            => Thumbprint(AlgSha256, SHA256.HashData(certificate));

        private static Byte[] Encode(IEnumerable<KeyValuePair<CBORValue, CBORValue>> headers)
            => CBORValue.FromMap([.. headers]).ToByteArray(CBORWriterOptions.Canonical);

        private static CBORValue[] Parts(Byte[] envelope)
            => [.. CBORValue.Parse(envelope, CBORReaderOptions.Canonical).UntaggedValue.AsArray()];

        private static CBORValue[] Signer(Byte[] envelope, Int32 index = 0)
            => [.. Parts(envelope)[3].AsArray()[index].AsArray()];

        private static CBORValue? Find(CBORValue map, Int64 label)
            => map.AsMap().Where(e => e.Key.TryGetInt64(out var i) && i == label).Select(e => (CBORValue?) e.Value).FirstOrDefault();

        private static Byte[] Assemble(Byte[] body, IEnumerable<KeyValuePair<CBORValue, CBORValue>> bodyExtra, Byte[] content, CBORValue signer)
            => CBORValue.Tagged(CBORTag.COSESign, CBORValue.FromArray([
                   CBORValue.FromBytes(body), CBORValue.FromMap([.. bodyExtra]), CBORValue.FromBytes(content), CBORValue.FromArray([signer])
               ])).ToByteArray(CBORWriterOptions.Canonical);

        /// <summary>Builds independently signed envelopes, including combinations the DCC writer never emits.</summary>
        private Byte[] Envelope(KeyValuePair<CBORValue, CBORValue>[]  protectedHeaders,
                                KeyValuePair<CBORValue, CBORValue>[]  unprotectedHeaders,
                                Byte[]?                               signature     = null,
                                KeyValuePair<CBORValue, CBORValue>[]? bodyProtected = null,
                                KeyValuePair<CBORValue, CBORValue>[]? bodyExtra     = null)
        {
            var body   = Encode([Header(3, CBORValue.FromText(DCCMcborSignature.ContentType)), .. bodyProtected ?? []]);
            var header = Encode([Header(Alg, CBORValue.FromInt64(DCCMcborSignature.AlgEdDsa)), .. protectedHeaders]);
            var input  = CBORValue.FromArray([
                             CBORValue.FromText("Signature"), CBORValue.FromBytes(body), CBORValue.FromBytes(header),
                             CBORValue.FromBytes([]), CBORValue.FromBytes(payload)
                         ]).ToByteArray(CBORWriterOptions.Canonical);
            return Assemble(body, bodyExtra ?? [], payload, CBORValue.FromArray([
                       CBORValue.FromBytes(header), CBORValue.FromMap(unprotectedHeaders), CBORValue.FromBytes(signature ?? key.SignData(input))
                   ]));
        }

        private Byte[] Sign(DCCCertificateBinding binding, Byte[]? certificate = null)
        {
            using var x509       = X509CertificateLoader.LoadCertificate(certificate ?? leaf);
            using var credential = DCCSigningCredential.FromEdDsa(key, x509, "lab");
            credential.CertificateBinding = binding;
            return DCCMcborSignature.Sign(document, credential);
        }

        private void AssertRejected(Byte[] envelope, String because, params DCCCertificatePolicy[] policies)
        {
            foreach (var policy in policies)
            {
                var result = DCCMcborSignature.Verify(envelope, [trusted], policy);
                Assert.That(result.AllValid,       Is.False, $"{because} ({policy})");
                Assert.That(result.SignerSubjects, Is.Empty, $"{because} ({policy})");
                Assert.That(result.Certificate,    Is.Null,  $"{because} ({policy})");
            }
        }

        #endregion

        // SHA-256 of the envelopes written by the published @vanaheimr/dcc 0.5.0 for the same input.
        // Ed25519 is deterministic, so both implementations must produce identical bytes.
        [TestCase(DCCCertificateBinding.X5Chain, "cb81cbead103326999eb08105f157167fe0ceada29983bc839b46f7f9b0624ee")]
        [TestCase(DCCCertificateBinding.X5T,     "46b9a40ff3e87e53cc383bbe47c76e991a336604512e00a115d3085f6c8c1cdd")]
        public void BothBindings_AreByteIdenticalWithDccTs_AndIdentifyTheSigner(DCCCertificateBinding binding, String expected)
        {
            var signed = Sign(binding);
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(signed)), Is.EqualTo(expected));

            foreach (var policy in AllPolicies)
            {
                var result = DCCMcborSignature.Verify(signed, [trusted], policy);
                Assert.That(result.AllValid,                         Is.True, String.Join("; ", result.Errors));
                Assert.That(result.Authenticated,                    Is.True);
                Assert.That(result.Signatures[0].CertificateBinding, Is.EqualTo(binding));
                Assert.That(result.SignerSubjects.Single(),          Is.EqualTo("CN=Laboratory A"));
            }

            var embedded = DCCPortableEdDsa.VerifyEmbeddedMcbor(signed);
            Assert.That(embedded.AllValid,                         Is.True);
            Assert.That(embedded.KeyTrust,                         Is.EqualTo(DCCKeyTrust.Untrusted));
            Assert.That(embedded.Signatures[0].CertificateBinding, Is.EqualTo(binding));
        }

        [Test]
        public void X5Chain_IsTheDefault_AndEveryChangeOfTheChainIsDetected()
        {
            using var x509 = X509CertificateLoader.LoadCertificate(leaf);
            var signer     = Signer(document.SignToMcborBytes(key, x509));
            Assert.That(Find(CBORValue.Parse(signer[0].AsBytes()), X5Chain)?.AsBytes(), Is.EqualTo(leaf));
            Assert.That(Find(signer[1], X5Chain), Is.Null);

            var original  = Envelope([Chain(leaf, issuer)], []);
            var signature = Signer(original)[2].AsBytes();
            Assert.That(DCCMcborSignature.Verify(original, [trusted], DCCCertificatePolicy.RequireBoundCertificate).AllValid, Is.True);
            foreach (var replaced in new[] { [reissued, issuer], [leaf, other], new[] { leaf } })
                AssertRejected(Envelope([Chain(replaced)], [], signature), "replaced chain", AllPolicies);
        }

        [Test]
        public void SignWithCertificateChain_SupportsBothBindingsAndOptionalSpki()
        {
            using var leafCert   = X509CertificateLoader.LoadCertificate(leaf);
            using var issuerCert = X509CertificateLoader.LoadCertificate(issuer);
            using var credential = DCCSigningCredential.FromEdDsa(key, leafCert, "lab");

            foreach (var binding in Enum.GetValues<DCCCertificateBinding>())
            {
                credential.CertificateBinding = binding;
                var signed = DCCMcborSignature.SignWithCertificateChain(document, credential, [issuerCert], includeSpki: false);
                var signer = Signer(signed);
                var prot   = CBORValue.Parse(signer[0].AsBytes(), CBORReaderOptions.Canonical);

                if (binding == DCCCertificateBinding.X5Chain)
                {
                    var chainArr = Find(prot, X5Chain)!.Value.AsArray();
                    Assert.That(chainArr.Count,        Is.EqualTo(2));
                    Assert.That(chainArr[0].AsBytes(), Is.EqualTo(leaf));
                    Assert.That(chainArr[1].AsBytes(), Is.EqualTo(issuer));
                    Assert.That(signer[1].AsMap(),     Is.Empty);
                }
                else
                {
                    Assert.That(Find(prot, X5T), Is.Not.Null);
                    var chainArr = Find(signer[1], X5Chain)!.Value.AsArray();
                    Assert.That(chainArr.Count,        Is.EqualTo(2));
                    Assert.That(chainArr[0].AsBytes(), Is.EqualTo(leaf));
                    Assert.That(chainArr[1].AsBytes(), Is.EqualTo(issuer));
                }

                var result = DCCMcborSignature.Verify(signed, [trusted],
                    validateSchema: true, validateSchematron: false,
                    certificatePolicy: DCCCertificatePolicy.RequireBoundCertificate);
                Assert.That(result.AllValid,                         Is.True, String.Join("; ", result.Errors));
                Assert.That(result.Authenticated,                    Is.True);
                Assert.That(result.Schema,                           Is.EqualTo(DCCCheckStatus.Valid));
                Assert.That(result.Signatures[0].CertificateBinding, Is.EqualTo(binding));
                Assert.That(result.SignerSubjects.Single(),          Is.EqualTo("CN=Laboratory A"));
            }
        }

        [Test]
        public void X5T_RejectsAnotherCertificateForTheSameKey()
        {
            var signature = Signer(Envelope([Thumbprint(leaf)], [Chain(leaf)]))[2].AsBytes();
            AssertRejected(Envelope([Thumbprint(leaf)], [Chain(reissued)], signature), "same key, other certificate", AllPolicies);
            AssertRejected(Envelope([Thumbprint(leaf)], [],                signature), "removed certificate",         AllPolicies);

            // The thumbprint covers the leaf only. Intermediate certificates may change.
            Assert.That(DCCMcborSignature.Verify(Envelope([Thumbprint(leaf)], [Chain(leaf, issuer)], signature), trusted).AllValid, Is.True);

            foreach (var thumbprint in new[] { Thumbprint(AlgSha384, SHA384.HashData(leaf)), Thumbprint(AlgSha512, SHA512.HashData(leaf)) })
                Assert.That(DCCMcborSignature.Verify(Envelope([thumbprint], [Chain(leaf)]), trusted).AllValid, Is.True);
        }

        [Test]
        public void UnboundCertificate_RequiresOptIn_AndNeverNamesTheSigner()
        {
            var legacy = Envelope([], [Chain(leaf)]);
            AssertRejected(legacy, "unbound", DCCCertificatePolicy.RequireBindingWhenPresent, DCCCertificatePolicy.RequireBoundCertificate);
            Assert.That(DCCMcborSignature.Verify(legacy, trusted).Errors, Has.Some.Contains("not bound by the signature"));

            var accepted = DCCMcborSignature.Verify(legacy, [trusted], DCCCertificatePolicy.AllowUnboundCertificate);
            Assert.That(accepted.AllValid,                         Is.True);
            Assert.That(accepted.Authenticated,                    Is.True);
            Assert.That(accepted.Signatures[0].CertificateBinding, Is.Null);
            Assert.That(accepted.Signatures[0].SignerSubject,      Is.Null);
            Assert.That(accepted.SignerSubjects,                   Is.Empty);

            using var credential = DCCSigningCredential.FromEdDsa(key);
            Assert.Throws<FormatException>(() => DCCMcborSignature.AppendSignature(legacy, credential));
            Assert.Throws<ArgumentOutOfRangeException>(() => DCCMcborSignature.Verify(legacy, [trusted], (DCCCertificatePolicy) 9));
        }

        [Test]
        public void RequiredCertificate_AppliesToEverySigner_AndCoSigningPreservesTheFirstOne()
        {
            var bound            = Sign(DCCCertificateBinding.X5Chain);
            using var credential = DCCSigningCredential.FromEdDsa(key);
            var mixed            = DCCMcborSignature.AppendSignature(bound, credential);

            Assert.That(CBORValue.FromArray(Signer(mixed)).ToByteArray(CBORWriterOptions.Canonical),
                        Is.EqualTo(CBORValue.FromArray(Signer(bound)).ToByteArray(CBORWriterOptions.Canonical)));
            Assert.That(DCCMcborSignature.Verify(mixed, trusted).AllValid, Is.True);

            var required = DCCMcborSignature.Verify(mixed, [trusted], DCCCertificatePolicy.RequireBoundCertificate);
            Assert.That(required.AllValid,              Is.False);
            Assert.That(required.Integrity,             Is.EqualTo(DCCIntegrity.Invalid));
            Assert.That(required.Signatures[0].IsValid, Is.True);
            Assert.That(required.Signatures[1].IsValid, Is.False);
        }

        [Test]
        public void AmbiguousOrMalformedCertificateHeaders_AreRejectedDespiteACorrectSignature()
        {
            var hash = SHA256.HashData(leaf);
            var pem  = Encoding.ASCII.GetBytes(PemEncoding.WriteString("CERTIFICATE", leaf));

            (String Name, KeyValuePair<CBORValue, CBORValue>[] Protected, KeyValuePair<CBORValue, CBORValue>[] Extra)[] cases =
            [
                ("chain in both headers",         [Chain(leaf)],                                             [Chain(reissued)]),
                ("unprotected thumbprint",        [Chain(leaf)],                                             [Thumbprint(leaf)]),
                ("only unprotected headers",      [],                                                        [Chain(leaf), Thumbprint(leaf)]),
                ("conflicting bindings",          [Chain(leaf), Thumbprint(reissued)],                       []),
                ("thumbprint without chain",      [Thumbprint(leaf)],                                        []),
                ("thumbprint not an array",       [Header(X5T, CBORValue.FromBytes(hash))],                  [Chain(leaf)]),
                ("truncated thumbprint",          [Thumbprint(AlgSha256, hash[..31])],                       [Chain(leaf)]),
                ("SHA-1 thumbprint",              [Thumbprint(-14, new Byte[20])],                           [Chain(leaf)]),
                ("empty chain",                   [Header(X5Chain, CBORValue.FromArray(Array.Empty<CBORValue>()))], []),
                ("text as certificate",           [Header(X5Chain, CBORValue.FromText("leaf"))],             []),
                ("PEM instead of DER",            [Chain(pem)],                                              []),
                ("trailing data",                 [Chain([.. leaf, 0])],                                     []),
                ("malformed issuer",              [Chain(leaf, [1])],                                        []),
                ("certificate of another key",    [Chain(other)],                                            [])
            ];

            foreach (var (name, protectedHeaders, extra) in cases)
                AssertRejected(Envelope(protectedHeaders, extra), name, AllPolicies);

            AssertRejected(Envelope([], [], bodyProtected: [Chain(leaf)]),      "chain in shared protected header",        AllPolicies);
            AssertRejected(Envelope([], [], bodyExtra:     [Thumbprint(leaf)]), "thumbprint in shared unprotected header", AllPolicies);
        }

        [Test]
        public void Signing_RejectsACertificateOfAnotherKey()
        {
            foreach (var binding in Enum.GetValues<DCCCertificateBinding>())
                Assert.Throws<ArgumentException>(() => Sign(binding, other));
            Assert.Throws<ArgumentException>(() => Sign((DCCCertificateBinding) 9));
        }

        [Test]
        public void EcdsaAndRsaCertificates_AreBoundInBothModes()
        {
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            using var rsa   = RSA.Create(2048);
            CertificateRequest[] requests =
            [
                new("CN=ECDSA", ecdsa, HashAlgorithmName.SHA384),
                new("CN=RSA",   rsa,   HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            ];

            foreach (var request in requests)
            {
                using var x509       = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
                using var credential = DCCSigningCredential.FromCertificate(x509);
                using var expected   = DCCVerificationKey.FromCertificate(x509);
                foreach (var binding in Enum.GetValues<DCCCertificateBinding>())
                {
                    credential.CertificateBinding = binding;
                    var result = DCCMcborSignature.Verify(DCCMcborSignature.Sign(document, credential), [expected], DCCCertificatePolicy.RequireBoundCertificate);
                    Assert.That(result.AllValid,                         Is.True, String.Join("; ", result.Errors));
                    Assert.That(result.Signatures[0].CertificateBinding, Is.EqualTo(binding));
                    Assert.That(result.SignerSubjects,                   Is.EqualTo(new[] { x509.Subject }));
                }
            }
        }
    }

}
