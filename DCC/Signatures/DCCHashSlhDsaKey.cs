#pragma warning disable SYSLIB5006 // SlhDsa is experimental in .NET 11.

using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>A HashSLH-DSA key bound to a single RFC 9909 algorithm and its prescribed prehash.</summary>
    /// <remarks>SignData and VerifyData take the original message. The provider performs the prehash exactly once.</remarks>
    public abstract class DCCHashSlhDsaKey : DCCPreHashKey
    {
        internal sealed record Profile(SlhDsaAlgorithm Algorithm, String Oid, String DigestOid)
        {
            internal String Uri { get; } = "urn:oid:" + Oid;
        }

        private const String Sha256Oid   = "2.16.840.1.101.3.4.2.1";
        private const String Sha512Oid   = "2.16.840.1.101.3.4.2.3";
        private const String Shake128Oid = "2.16.840.1.101.3.4.2.11";
        private const String Shake256Oid = "2.16.840.1.101.3.4.2.12";

        private static readonly Profile[] Profiles =
        [
            new(SlhDsaAlgorithm.SlhDsaSha2_128s, "2.16.840.1.101.3.4.3.35", Sha256Oid),
            new(SlhDsaAlgorithm.SlhDsaSha2_128f, "2.16.840.1.101.3.4.3.36", Sha256Oid),
            new(SlhDsaAlgorithm.SlhDsaSha2_192s, "2.16.840.1.101.3.4.3.37", Sha512Oid),
            new(SlhDsaAlgorithm.SlhDsaSha2_192f, "2.16.840.1.101.3.4.3.38", Sha512Oid),
            new(SlhDsaAlgorithm.SlhDsaSha2_256s, "2.16.840.1.101.3.4.3.39", Sha512Oid),
            new(SlhDsaAlgorithm.SlhDsaSha2_256f, "2.16.840.1.101.3.4.3.40", Sha512Oid),
            new(SlhDsaAlgorithm.SlhDsaShake128s, "2.16.840.1.101.3.4.3.41", Shake128Oid),
            new(SlhDsaAlgorithm.SlhDsaShake128f, "2.16.840.1.101.3.4.3.42", Shake128Oid),
            new(SlhDsaAlgorithm.SlhDsaShake192s, "2.16.840.1.101.3.4.3.43", Shake256Oid),
            new(SlhDsaAlgorithm.SlhDsaShake192f, "2.16.840.1.101.3.4.3.44", Shake256Oid),
            new(SlhDsaAlgorithm.SlhDsaShake256s, "2.16.840.1.101.3.4.3.45", Shake256Oid),
            new(SlhDsaAlgorithm.SlhDsaShake256f, "2.16.840.1.101.3.4.3.46", Shake256Oid),
        ];

        internal Profile Parameters { get; }

        internal DCCHashSlhDsaKey(Profile profile) : base(profile.Oid, profile.Algorithm.SignatureSizeInBytes)
            => Parameters = profile;

        /// <summary>The underlying SLH-DSA parameter set.</summary>
        public SlhDsaAlgorithm Algorithm => Parameters.Algorithm;

        internal static Boolean IsSignatureUri(String uri) => Array.Exists(Profiles, p => p.Uri == uri);

        internal static Profile Resolve(SlhDsaAlgorithm algorithm)
        {
            ArgumentNullException.ThrowIfNull(algorithm);
            return Array.Find(Profiles, p => p.Algorithm == algorithm) ?? throw new NotSupportedException(algorithm.Name);
        }

        /// <summary>Generates a HashSLH-DSA signing key using the platform implementation.</summary>
        public static DCCHashSlhDsaKey GenerateKey(SlhDsaAlgorithm algorithm)
            => new PlatformKey(Resolve(algorithm), SlhDsa.GenerateKey(algorithm));

        internal static Profile ForOid(String oid)
            => Array.Find(Profiles, p => p.Oid == oid)
               ?? throw new CryptographicException("Expected a HashSLH-DSA algorithm identifier.");

        /// <summary>Imports the raw private key for the specified HashSLH-DSA parameter set.</summary>
        public static DCCHashSlhDsaKey ImportRawPrivateKey(SlhDsaAlgorithm algorithm, ReadOnlySpan<Byte> source)
        {
            var profile = Resolve(algorithm);
            if (source.Length != algorithm.PrivateKeySizeInBytes)
                throw new CryptographicException("Invalid HashSLH-DSA private key size.");
            return new PlatformKey(profile, SlhDsa.ImportSlhDsaPrivateKey(algorithm, source));
        }

        private static DCCHashSlhDsaKey ImportPayload(String oid, ReadOnlySpan<Byte> payload)
            => ImportRawPrivateKey(ForOid(oid).Algorithm, payload);

        /// <summary>Imports one HashSLH-DSA PKCS#8 private key.</summary>
        public static DCCHashSlhDsaKey ImportPkcs8PrivateKey(ReadOnlyMemory<Byte> source)
            => PrivateKeyEncoding.Import<DCCHashSlhDsaKey>(source, ImportPayload);

        /// <summary>Imports one PRIVATE KEY PEM block.</summary>
        public static DCCHashSlhDsaKey ImportFromPem(ReadOnlySpan<Char> pem)
            => PrivateKeyEncoding.ImportPem<DCCHashSlhDsaKey>(pem, ImportPayload);

        /// <summary>Decrypts and imports one PKCS#8 private key using a character password.</summary>
        public static DCCHashSlhDsaKey ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password, ReadOnlyMemory<Byte> source)
            => PrivateKeyEncoding.Decrypt<DCCHashSlhDsaKey>(password, source, ImportPayload);

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public static DCCHashSlhDsaKey ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Char> password)
            => ImportEncryptedPkcs8PrivateKey(password, PrivateKeyEncoding.EncryptedPem(pem));

        /// <summary>Decrypts and imports one PKCS#8 private key using a byte password.</summary>
        public static DCCHashSlhDsaKey ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes, ReadOnlyMemory<Byte> source)
            => PrivateKeyEncoding.Decrypt<DCCHashSlhDsaKey>(passwordBytes, source, ImportPayload);

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public static DCCHashSlhDsaKey ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Byte> passwordBytes)
            => ImportEncryptedPkcs8PrivateKey(passwordBytes, PrivateKeyEncoding.EncryptedPem(pem));

        internal static (Profile Profile, Byte[] PublicKey) Decode(ReadOnlyMemory<Byte> source)
        {
            var (oid, raw) = ReadSpki(source);
            var profile = ForOid(oid);
            if (raw.Length != profile.Algorithm.PublicKeySizeInBytes)
                throw new CryptographicException("Invalid HashSLH-DSA public key size.");
            return (profile, raw);
        }

        /// <summary>Imports a DER HashSLH-DSA SubjectPublicKeyInfo using the platform implementation.</summary>
        public static DCCHashSlhDsaKey ImportSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source)
        {
            var (profile, raw) = Decode(source);
            return new PlatformKey(profile, SlhDsa.ImportSlhDsaPublicKey(profile.Algorithm, raw));
        }

        private sealed class PlatformKey(Profile profile, SlhDsa key) : DCCHashSlhDsaKey(profile)
        {
            private Byte[] Prehash(ReadOnlySpan<Byte> data) => Parameters.DigestOid switch
            {
                Sha256Oid   => SHA256.HashData(data),
                Sha512Oid   => SHA512.HashData(data),
                Shake128Oid => Shake128.HashData(data, 32),
                Shake256Oid => Shake256.HashData(data, 64),
                _ => throw new CryptographicException("Unsupported prehash.")
            };

            internal override Byte[] SignCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
            {
                var signature = new Byte[Algorithm.SignatureSizeInBytes];
                key.SignPreHash(Prehash(data), signature, Parameters.DigestOid, context);
                return signature;
            }

            internal override Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context)
                => key.VerifyPreHash(Prehash(data), signature, Parameters.DigestOid, context);

            internal override Byte[] ExportPrivateKeyCore() => key.ExportSlhDsaPrivateKey();

            internal override Byte[] ExportPublicKeyCore() => key.ExportSlhDsaPublicKey();

            protected override void Dispose(Boolean disposing)
            {
                if (disposing)
                    key.Dispose();
            }
        }
    }

}
