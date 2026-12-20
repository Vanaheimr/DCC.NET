#pragma warning disable SYSLIB5006 // SlhDsa is experimental in .NET 11.

using System.Formats.Asn1;
using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC;

/// <summary>A HashSLH-DSA key bound to a single RFC 9909 algorithm and its prescribed prehash.</summary>
/// <remarks>SignData and VerifyData take the original message. The provider performs the prehash exactly once.</remarks>
public abstract class DCCHashSlhDsaKey : IDisposable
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

    private Boolean disposed;
    internal Profile Parameters { get; }

    internal DCCHashSlhDsaKey(Profile profile) => Parameters = profile;

    /// <summary>The underlying SLH-DSA parameter set.</summary>
    public SlhDsaAlgorithm Algorithm => Parameters.Algorithm;

    /// <summary>The HashSLH-DSA identifier used for the signature and the public key.</summary>
    public String AlgorithmOid => Parameters.Oid;

    internal static Boolean IsSignatureUri(String uri) => Array.Exists(Profiles, p => p.Uri == uri);

    internal static Profile Resolve(SlhDsaAlgorithm algorithm)
    {
        ArgumentNullException.ThrowIfNull(algorithm);
        return Array.Find(Profiles, p => p.Algorithm == algorithm) ?? throw new NotSupportedException(algorithm.Name);
    }

    /// <summary>Generates a HashSLH-DSA signing key using the platform implementation.</summary>
    public static DCCHashSlhDsaKey GenerateKey(SlhDsaAlgorithm algorithm)
        => new PlatformKey(Resolve(algorithm), SlhDsa.GenerateKey(algorithm));

    internal static (Profile Profile, Byte[] PublicKey) Decode(ReadOnlyMemory<Byte> source)
    {
        try
        {
            var reader = new AsnReader(source, AsnEncodingRules.DER);
            var sequence = reader.ReadSequence();
            reader.ThrowIfNotEmpty();
            var identifier = sequence.ReadSequence();
            var oid = identifier.ReadObjectIdentifier();
            identifier.ThrowIfNotEmpty();
            var profile = Array.Find(Profiles, p => p.Oid == oid)
                          ?? throw new CryptographicException("Expected a HashSLH-DSA public key.");
            var raw = sequence.ReadBitString(out var unused);
            sequence.ThrowIfNotEmpty();
            if (unused != 0 || raw.Length != profile.Algorithm.PublicKeySizeInBytes)
                throw new CryptographicException("Invalid HashSLH-DSA public key size.");
            return (profile, raw);
        }
        catch (AsnContentException ex)
        {
            throw new CryptographicException("Invalid HashSLH-DSA SubjectPublicKeyInfo.", ex);
        }
    }

    /// <summary>Imports a DER HashSLH-DSA SubjectPublicKeyInfo using the platform implementation.</summary>
    public static DCCHashSlhDsaKey ImportSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source)
    {
        var (profile, raw) = Decode(source);
        return new PlatformKey(profile, SlhDsa.ImportSlhDsaPublicKey(profile.Algorithm, raw));
    }

    /// <summary>Exports a DER SubjectPublicKeyInfo with absent parameters and a HashSLH-DSA OID.</summary>
    public Byte[] ExportSubjectPublicKeyInfo()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
                writer.WriteObjectIdentifier(AlgorithmOid);
            writer.WriteBitString(ExportPublicKeyCore());
        }
        return writer.Encode();
    }

    /// <summary>Signs the message with an optional FIPS 205 context of at most 255 octets.</summary>
    public Byte[] SignData(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(context.Length, Byte.MaxValue, nameof(context));
        return SignCore(data, context);
    }

    /// <summary>Verifies a signature over the original message with the same context.</summary>
    public Boolean VerifyData(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return context.Length <= Byte.MaxValue && signature.Length == Algorithm.SignatureSizeInBytes &&
               VerifyCore(data, signature, context);
    }

    internal abstract Byte[] ExportPublicKeyCore();
    internal abstract Byte[] SignCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context);
    internal abstract Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context);

    /// <inheritdoc />
    public void Dispose()
    {
        if (!disposed)
        {
            disposed = true;
            Dispose(true);
        }
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases provider-owned key material.</summary>
    protected abstract void Dispose(Boolean disposing);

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

        internal override Byte[] ExportPublicKeyCore() => key.ExportSlhDsaPublicKey();

        protected override void Dispose(Boolean disposing)
        {
            if (disposing)
                key.Dispose();
        }
    }
}
