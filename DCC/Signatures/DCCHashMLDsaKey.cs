#pragma warning disable SYSLIB5006 // MLDsa.SignPreHash and VerifyPreHash are experimental in .NET 11.

using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>A HashML-DSA key bound to a single NIST algorithm and its prescribed prehash.</summary>
    /// <remarks>SignData and VerifyData take the original message. The provider performs the prehash exactly once.</remarks>
    public abstract class DCCHashMLDsaKey : DCCPreHashKey
    {
        internal sealed record Profile(MLDsaAlgorithm Algorithm, String Oid)
        {
            internal String Uri { get; } = "urn:oid:" + Oid;
        }

        private const String Sha512Oid = "2.16.840.1.101.3.4.2.3";

        private static readonly Profile[] Profiles =
        [
            new(MLDsaAlgorithm.MLDsa44, "2.16.840.1.101.3.4.3.32"),
            new(MLDsaAlgorithm.MLDsa65, "2.16.840.1.101.3.4.3.33"),
            new(MLDsaAlgorithm.MLDsa87, "2.16.840.1.101.3.4.3.34"),
        ];

        internal Profile Parameters { get; }

        internal DCCHashMLDsaKey(Profile profile) : base(profile.Oid, profile.Algorithm.SignatureSizeInBytes)
            => Parameters = profile;

        /// <summary>The underlying ML-DSA parameter set.</summary>
        public MLDsaAlgorithm Algorithm => Parameters.Algorithm;

        internal static Boolean IsSignatureUri(String uri) => Array.Exists(Profiles, p => p.Uri == uri);

        internal static Profile Resolve(MLDsaAlgorithm algorithm)
        {
            ArgumentNullException.ThrowIfNull(algorithm);
            return Array.Find(Profiles, p => p.Algorithm == algorithm) ?? throw new NotSupportedException(algorithm.Name);
        }

        /// <summary>Generates a HashML-DSA signing key using the platform implementation.</summary>
        public static DCCHashMLDsaKey GenerateKey(MLDsaAlgorithm algorithm)
            => new PlatformKey(Resolve(algorithm), MLDsa.GenerateKey(algorithm));

        internal static Profile ForOid(String oid)
            => Array.Find(Profiles, p => p.Oid == oid)
               ?? throw new CryptographicException("Expected a HashML-DSA algorithm identifier.");

        /// <summary>Imports the 32-byte private seed for the specified HashML-DSA parameter set.</summary>
        public static DCCHashMLDsaKey ImportRawPrivateKey(MLDsaAlgorithm algorithm, ReadOnlySpan<Byte> source)
        {
            var profile = Resolve(algorithm);
            if (source.Length != algorithm.PrivateSeedSizeInBytes)
                throw new CryptographicException("Invalid HashML-DSA private key size.");
            return new PlatformKey(profile, MLDsa.ImportMLDsaPrivateSeed(algorithm, source));
        }

        // The DCC.TS seed-only encoding uses the IMPLICIT [0] choice, 80 20 || seed.
        internal static ReadOnlySpan<Byte> ReadSeed(ReadOnlySpan<Byte> payload)
        {
            if (payload.Length != 34 || payload[0] != 0x80 || payload[1] != 32)
                throw new CryptographicException("Expected a 32-byte HashML-DSA seed tagged [0].");
            return payload[2..];
        }

        internal override Byte[] ExportPrivatePayload()
        {
            var seed = ExportRawPrivateKey();
            try { return [0x80, 32, .. seed]; }
            finally { CryptographicOperations.ZeroMemory(seed); }
        }

        private static DCCHashMLDsaKey ImportPayload(String oid, ReadOnlySpan<Byte> payload)
            => ImportRawPrivateKey(ForOid(oid).Algorithm, ReadSeed(payload));

        /// <summary>Imports one HashML-DSA PKCS#8 private key.</summary>
        public static DCCHashMLDsaKey ImportPkcs8PrivateKey(ReadOnlyMemory<Byte> source)
            => PrivateKeyEncoding.Import<DCCHashMLDsaKey>(source, ImportPayload);

        /// <summary>Imports one PRIVATE KEY PEM block.</summary>
        public static DCCHashMLDsaKey ImportFromPem(ReadOnlySpan<Char> pem)
            => PrivateKeyEncoding.ImportPem<DCCHashMLDsaKey>(pem, ImportPayload);

        /// <summary>Decrypts and imports one PKCS#8 private key using a character password.</summary>
        public static DCCHashMLDsaKey ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password, ReadOnlyMemory<Byte> source)
            => PrivateKeyEncoding.Decrypt<DCCHashMLDsaKey>(password, source, ImportPayload);

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public static DCCHashMLDsaKey ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Char> password)
            => ImportEncryptedPkcs8PrivateKey(password, PrivateKeyEncoding.EncryptedPem(pem));

        /// <summary>Decrypts and imports one PKCS#8 private key using a byte password.</summary>
        public static DCCHashMLDsaKey ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes, ReadOnlyMemory<Byte> source)
            => PrivateKeyEncoding.Decrypt<DCCHashMLDsaKey>(passwordBytes, source, ImportPayload);

        /// <summary>Imports one ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public static DCCHashMLDsaKey ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Byte> passwordBytes)
            => ImportEncryptedPkcs8PrivateKey(passwordBytes, PrivateKeyEncoding.EncryptedPem(pem));

        internal static (Profile Profile, Byte[] PublicKey) Decode(ReadOnlyMemory<Byte> source)
        {
            var (oid, raw) = ReadSpki(source);
            var profile = ForOid(oid);
            if (raw.Length != profile.Algorithm.PublicKeySizeInBytes)
                throw new CryptographicException("Invalid HashML-DSA public key size.");
            return (profile, raw);
        }

        /// <summary>Imports a DER HashML-DSA SubjectPublicKeyInfo using the platform implementation.</summary>
        public static DCCHashMLDsaKey ImportSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source)
        {
            var (profile, raw) = Decode(source);
            return new PlatformKey(profile, MLDsa.ImportMLDsaPublicKey(profile.Algorithm, raw));
        }

        private sealed class PlatformKey(Profile profile, MLDsa key) : DCCHashMLDsaKey(profile)
        {
            internal override Byte[] SignCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
            {
                var signature = new Byte[Algorithm.SignatureSizeInBytes];
                key.SignPreHash(SHA512.HashData(data), signature, Sha512Oid, context);
                return signature;
            }

            internal override Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context)
                => key.VerifyPreHash(SHA512.HashData(data), signature, Sha512Oid, context);

            internal override Byte[] ExportPrivateKeyCore() => key.ExportMLDsaPrivateSeed();

            internal override Byte[] ExportPublicKeyCore() => key.ExportMLDsaPublicKey();

            protected override void Dispose(Boolean disposing)
            {
                if (disposing)
                    key.Dispose();
            }
        }
    }

}
