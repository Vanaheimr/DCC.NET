#pragma warning disable SYSLIB5006 // SlhDsa is experimental in .NET 11.

using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC
{

    public static partial class DCCSlhDsaKey
    {
        /// <summary>Imports the RFC 9909 raw private key for a pure SLH-DSA parameter set.</summary>
        public static SlhDsa ImportSlhDsaPrivateKey(SlhDsaAlgorithm algorithm, ReadOnlySpan<Byte> source,
                                                    SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
        {
            ArgumentNullException.ThrowIfNull(algorithm);
            var profile = Array.Find(Profiles, p => p.Algorithm == algorithm)
                          ?? throw new NotSupportedException(algorithm.Name);
            if (source.Length != algorithm.PrivateKeySizeInBytes)
                throw new CryptographicException("Invalid SLH-DSA private key size.");
            if (ResolveProvider(provider) == SlhDsaSignatureProvider.DotNet)
                return SlhDsa.ImportSlhDsaPrivateKey(algorithm, source);
            var key = PortableSlhDsaKey.DecodePrivate(profile.Parameters, source);
            return new PortableSlhDsaKey(algorithm, key.GetPublicKey(), key);
        }

        private static SlhDsa ImportPayload(String oid, ReadOnlySpan<Byte> payload, SlhDsaSignatureProvider provider)
        {
            var profile = Array.Find(Profiles, p => p.Oid == oid)
                          ?? throw new CryptographicException("Expected a pure SLH-DSA algorithm identifier.");
            return ImportSlhDsaPrivateKey(profile.Algorithm, payload, provider);
        }

        /// <summary>Imports one pure SLH-DSA PKCS#8 private key.</summary>
        public static SlhDsa ImportPkcs8PrivateKey(ReadOnlyMemory<Byte> source,
                                                   SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Import<SlhDsa>(source, (oid, payload) => ImportPayload(oid, payload, provider));

        /// <summary>Imports one PRIVATE KEY PEM block.</summary>
        public static SlhDsa ImportFromPem(ReadOnlySpan<Char> pem,
                                           SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.ImportPem<SlhDsa>(pem, (oid, payload) => ImportPayload(oid, payload, provider));

        /// <summary>Decrypts and imports one PKCS#8 private key using a character password.</summary>
        public static SlhDsa ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password, ReadOnlyMemory<Byte> source,
                                                            SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Decrypt<SlhDsa>(password, source, (oid, payload) => ImportPayload(oid, payload, provider));

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public static SlhDsa ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Char> password,
                                                    SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => ImportEncryptedPkcs8PrivateKey(password, PrivateKeyEncoding.EncryptedPem(pem), provider);

        /// <summary>Decrypts and imports one PKCS#8 private key using a byte password.</summary>
        public static SlhDsa ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes, ReadOnlyMemory<Byte> source,
                                                            SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Decrypt<SlhDsa>(passwordBytes, source, (oid, payload) => ImportPayload(oid, payload, provider));

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public static SlhDsa ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Byte> passwordBytes,
                                                    SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => ImportEncryptedPkcs8PrivateKey(passwordBytes, PrivateKeyEncoding.EncryptedPem(pem), provider);

        /// <summary>Imports the raw private key for the specified HashSLH-DSA parameter set.</summary>
        public static DCCHashSlhDsaKey ImportHashSlhDsaPrivateKey(SlhDsaAlgorithm algorithm, ReadOnlySpan<Byte> source,
                                                                  SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
        {
            var profile = DCCHashSlhDsaKey.Resolve(algorithm);
            if (source.Length != algorithm.PrivateKeySizeInBytes)
                throw new CryptographicException("Invalid HashSLH-DSA private key size.");
            return ResolveProvider(provider) == SlhDsaSignatureProvider.DotNet
                       ? DCCHashSlhDsaKey.ImportRawPrivateKey(algorithm, source)
                       : PortableHashSlhDsaKey.ImportPrivate(profile, source);
        }

        private static DCCHashSlhDsaKey ImportHashPayload(String oid, ReadOnlySpan<Byte> payload, SlhDsaSignatureProvider provider)
            => ImportHashSlhDsaPrivateKey(DCCHashSlhDsaKey.ForOid(oid).Algorithm, payload, provider);

        /// <summary>Imports one HashSLH-DSA PKCS#8 private key.</summary>
        public static DCCHashSlhDsaKey ImportHashPkcs8PrivateKey(ReadOnlyMemory<Byte> source,
                                                                 SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Import<DCCHashSlhDsaKey>(source, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Imports one PRIVATE KEY PEM block.</summary>
        public static DCCHashSlhDsaKey ImportHashFromPem(ReadOnlySpan<Char> pem,
                                                         SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.ImportPem<DCCHashSlhDsaKey>(pem, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Decrypts and imports one PKCS#8 private key using a character password.</summary>
        public static DCCHashSlhDsaKey ImportHashEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password, ReadOnlyMemory<Byte> source,
                                                                          SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Decrypt<DCCHashSlhDsaKey>(password, source, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public static DCCHashSlhDsaKey ImportHashFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Char> password,
                                                                  SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => ImportHashEncryptedPkcs8PrivateKey(password, PrivateKeyEncoding.EncryptedPem(pem), provider);

        /// <summary>Decrypts and imports one PKCS#8 private key using a byte password.</summary>
        public static DCCHashSlhDsaKey ImportHashEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes, ReadOnlyMemory<Byte> source,
                                                                          SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => PrivateKeyEncoding.Decrypt<DCCHashSlhDsaKey>(passwordBytes, source, (oid, payload) => ImportHashPayload(oid, payload, provider));

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public static DCCHashSlhDsaKey ImportHashFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Byte> passwordBytes,
                                                                  SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => ImportHashEncryptedPkcs8PrivateKey(passwordBytes, PrivateKeyEncoding.EncryptedPem(pem), provider);
    }

}
