#pragma warning disable SYSLIB5006 // SlhDsa is experimental in .NET 11.

using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    public sealed partial class DCCSignaturePqcAndHybridTests
    {
        private const String TestPassword = "DCC-Übertragung-µ";
        private static readonly PbeParameters TestPbe = new(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000);

        [TestCaseSource(nameof(AllSlhDsaAlgorithms))]
        public void SlhDsaPrivateKey_RoundTrips(SlhDsaAlgorithm algorithm)
        {
            const SlhDsaSignatureProvider portable = SlhDsaSignatureProvider.Portable;
            using var key = DCCSlhDsaKey.GenerateKey(algorithm, portable);
            var raw = key.ExportSlhDsaPrivateKey();
            var der = key.ExportPkcs8PrivateKey();
            try
            {
                using var fromRaw = DCCSlhDsaKey.ImportSlhDsaPrivateKey(algorithm, raw);
                using var fromDer = DCCSlhDsaKey.ImportPkcs8PrivateKey(der, portable);
                Assert.That(raw.Length, Is.EqualTo(algorithm.PrivateKeySizeInBytes));
                Assert.Throws<CryptographicException>(() => DCCSlhDsaKey.ImportHashPkcs8PrivateKey(der).Dispose());
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(der);
                using var fromPem = DCCSlhDsaKey.ImportFromPem(fromRaw.ExportPkcs8PrivateKeyPem(), portable);
                using var decrypted = DCCSlhDsaKey.ImportEncryptedPkcs8PrivateKey(TestPassword,
                    fromDer.ExportEncryptedPkcs8PrivateKey(TestPassword, TestPbe));
                using var final = DCCSlhDsaKey.ImportFromEncryptedPem(
                    decrypted.ExportEncryptedPkcs8PrivateKeyPem(TestPassword, TestPbe), TestPassword, portable);
                Assert.That(fromPem.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                Assert.That(final.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                var message = "DCC"u8.ToArray();
                Assert.That(key.VerifyData(message, final.SignData(message)), Is.True);
                using var publicKey = DCCSlhDsaKey.ImportSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), portable);
                Assert.Throws<CryptographicException>(() => publicKey.ExportSlhDsaPrivateKey());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(der);
            }
        }

        [TestCaseSource(nameof(AllSlhDsaAlgorithms))]
        public void HashSlhDsaPrivateKey_RoundTrips(SlhDsaAlgorithm algorithm)
        {
            const SlhDsaSignatureProvider portable = SlhDsaSignatureProvider.Portable;
            using var key = DCCSlhDsaKey.GenerateHashKey(algorithm, portable);
            var raw = key.ExportRawPrivateKey();
            var der = key.ExportPkcs8PrivateKey();
            try
            {
                using var fromRaw = DCCSlhDsaKey.ImportHashSlhDsaPrivateKey(algorithm, raw);
                using var fromDer = DCCSlhDsaKey.ImportHashPkcs8PrivateKey(der, portable);
                Assert.That(raw.Length, Is.EqualTo(algorithm.PrivateKeySizeInBytes));
                Assert.Throws<CryptographicException>(() => DCCSlhDsaKey.ImportPkcs8PrivateKey(der).Dispose());
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(der);
                using var fromPem = DCCSlhDsaKey.ImportHashFromPem(fromRaw.ExportPkcs8PrivateKeyPem(), portable);
                using var decrypted = DCCSlhDsaKey.ImportHashEncryptedPkcs8PrivateKey(TestPassword,
                    fromDer.ExportEncryptedPkcs8PrivateKey(TestPassword, TestPbe));
                using var final = DCCSlhDsaKey.ImportHashFromEncryptedPem(
                    decrypted.ExportEncryptedPkcs8PrivateKeyPem(TestPassword, TestPbe), TestPassword, portable);
                Assert.That(fromPem.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                Assert.That(final.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                Assert.That(key.VerifyData("DCC"u8, final.SignData("DCC"u8)), Is.True);
                if (SlhDsa.IsSupported)
                {
                    using var platform = DCCHashSlhDsaKey.ImportFromEncryptedPem(
                        key.ExportEncryptedPkcs8PrivateKeyPem("test"u8, TestPbe), "test"u8);
                    Assert.That(platform.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                }
                using var publicKey = DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), portable);
                Assert.Throws<CryptographicException>(() => publicKey.ExportPkcs8PrivateKey());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(der);
            }
        }

        [TestCaseSource(nameof(AllMLDsaAlgorithms))]
        public void HashMLDsaPrivateKey_RoundTrips(MLDsaAlgorithm algorithm)
        {
            const MLDsaSignatureProvider portable = MLDsaSignatureProvider.Portable;
            using var key = DCCMLDsaKey.GenerateHashKey(algorithm, portable);
            var raw = key.ExportRawPrivateKey();
            var der = key.ExportPkcs8PrivateKey();
            try
            {
                using var fromRaw = DCCMLDsaKey.ImportHashMLDsaPrivateSeed(algorithm, raw);
                using var fromDer = DCCMLDsaKey.ImportHashPkcs8PrivateKey(der, portable);
                Assert.That(raw.Length, Is.EqualTo(32));
                Assert.Throws<CryptographicException>(() => DCCSlhDsaKey.ImportHashPkcs8PrivateKey(der).Dispose());
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(der);
                using var fromPem = DCCMLDsaKey.ImportHashFromPem(fromRaw.ExportPkcs8PrivateKeyPem(), portable);
                using var decrypted = DCCMLDsaKey.ImportHashEncryptedPkcs8PrivateKey("password"u8,
                    fromDer.ExportEncryptedPkcs8PrivateKey("password"u8, TestPbe));
                using var final = DCCMLDsaKey.ImportHashFromEncryptedPem(
                    decrypted.ExportEncryptedPkcs8PrivateKeyPem(TestPassword, TestPbe), TestPassword, portable);
                Assert.That(fromPem.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                Assert.That(final.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                Assert.That(key.VerifyData("DCC"u8, final.SignData("DCC"u8)), Is.True);
                if (MLDsa.IsSupported)
                {
                    using var platform = DCCHashMLDsaKey.ImportFromEncryptedPem(
                        key.ExportEncryptedPkcs8PrivateKeyPem("test"u8, TestPbe), "test"u8);
                    Assert.That(platform.ExportSubjectPublicKeyInfo(), Is.EqualTo(key.ExportSubjectPublicKeyInfo()));
                }
                using var publicKey = DCCMLDsaKey.ImportHashSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), portable);
                Assert.Throws<CryptographicException>(() => publicKey.ExportRawPrivateKey());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(der);
            }
        }

        [Test]
        public void PreHashPrivateKey_RejectsExplicitNullParameters()
        {
            Byte[] seedChoice = [0x80, 32, .. new Byte[32]];
            var invalid = new Pkcs8PrivateKeyInfo(new Oid("2.16.840.1.101.3.4.3.32"),
                                                  new Byte[] { 0x05, 0x00 }, seedChoice);
            Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashPkcs8PrivateKey(invalid.Encode()).Dispose());
        }

        [Test]
        public void PreHashPrivateKey_RejectsInvalidInputs()
        {
            using var key = DCCMLDsaKey.GenerateHashKey(MLDsaAlgorithm.MLDsa44);
            var pem = key.ExportPkcs8PrivateKeyPem();
            var encrypted = key.ExportEncryptedPkcs8PrivateKey(TestPassword, TestPbe);
            var der = key.ExportPkcs8PrivateKey();
            var trailing = new Byte[der.Length + 1];
            try
            {
                der.CopyTo(trailing, 0);
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashPkcs8PrivateKey(trailing).Dispose());
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashPkcs8PrivateKey(der.AsMemory(..^1)).Dispose());
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashFromPem(pem + Environment.NewLine + pem).Dispose());
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashFromEncryptedPem(pem, TestPassword).Dispose());
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashEncryptedPkcs8PrivateKey("wrong", encrypted).Dispose());
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashMLDsaPrivateSeed(key.Algorithm, new Byte[31]).Dispose());
                Assert.Throws<CryptographicException>(() => DCCSlhDsaKey.ImportSlhDsaPrivateKey(SlhDsaAlgorithm.SlhDsaSha2_128f, new Byte[63]).Dispose());
                Assert.Throws<CryptographicException>(() => DCCSlhDsaKey.ImportHashSlhDsaPrivateKey(SlhDsaAlgorithm.SlhDsaSha2_128f, new Byte[65]).Dispose());
                der[^34] = 4;
                Assert.Throws<CryptographicException>(() => DCCMLDsaKey.ImportHashPkcs8PrivateKey(der).Dispose());
                key.Dispose();
                Assert.Throws<ObjectDisposedException>(() => key.ExportRawPrivateKey());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(der);
                CryptographicOperations.ZeroMemory(trailing);
            }
        }
    }

}
