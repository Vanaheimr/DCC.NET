using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC
{

    public static partial class DCCMLDsaKey
    {
        /// <summary>Imports the 32-byte private seed for the specified HashML-DSA parameter set.</summary>
        public static DCCHashMLDsaKey ImportHashMLDsaPrivateSeed(MLDsaAlgorithm algorithm, ReadOnlySpan<Byte> source,
                                                                 MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
        {
            var profile = DCCHashMLDsaKey.Resolve(algorithm);
            if (source.Length != algorithm.PrivateSeedSizeInBytes)
                throw new CryptographicException("Invalid HashML-DSA private key size.");
            return ResolveProvider(provider) == MLDsaSignatureProvider.DotNet
                       ? DCCHashMLDsaKey.ImportRawPrivateKey(algorithm, source)
                       : PortableHashMLDsaKey.FromSeed(profile, source.ToArray());
        }

        private static DCCHashMLDsaKey ImportHashPayload(String oid, ReadOnlySpan<Byte> payload, MLDsaSignatureProvider provider)
            => ImportHashMLDsaPrivateSeed(DCCHashMLDsaKey.ForOid(oid).Algorithm, DCCHashMLDsaKey.ReadSeed(payload), provider);

        /// <summary>Imports one HashML-DSA PKCS#8 private key.</summary>
        public static DCCHashMLDsaKey ImportHashPkcs8PrivateKey(ReadOnlyMemory<Byte> source,
                                                                MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Import<DCCHashMLDsaKey>(source, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Imports one PRIVATE KEY PEM block.</summary>
        public static DCCHashMLDsaKey ImportHashFromPem(ReadOnlySpan<Char> pem,
                                                        MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.ImportPem<DCCHashMLDsaKey>(pem, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Decrypts and imports one PKCS#8 private key using a character password.</summary>
        public static DCCHashMLDsaKey ImportHashEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password, ReadOnlyMemory<Byte> source,
                                                                         MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Decrypt<DCCHashMLDsaKey>(password, source, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public static DCCHashMLDsaKey ImportHashFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Char> password,
                                                                 MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => ImportHashEncryptedPkcs8PrivateKey(password, PrivateKeyEncoding.EncryptedPem(pem), provider);

        /// <summary>Decrypts and imports one PKCS#8 private key using a byte password.</summary>
        public static DCCHashMLDsaKey ImportHashEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes, ReadOnlyMemory<Byte> source,
                                                                         MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Decrypt<DCCHashMLDsaKey>(passwordBytes, source, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public static DCCHashMLDsaKey ImportHashFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Byte> passwordBytes,
                                                                 MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => ImportHashEncryptedPkcs8PrivateKey(passwordBytes, PrivateKeyEncoding.EncryptedPem(pem), provider);
    }

}
