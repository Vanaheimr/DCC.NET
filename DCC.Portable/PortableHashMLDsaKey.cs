using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace org.GraphDefined.Vanaheimr.DCC;

internal sealed class PortableHashMLDsaKey : DCCHashMLDsaKey
{
    private readonly MLDsaPublicKeyParameters publicKey;
    private MLDsaPrivateKeyParameters? privateKey;

    private PortableHashMLDsaKey(Profile profile, MLDsaPublicKeyParameters publicKey,
                                  MLDsaPrivateKeyParameters? privateKey = null) : base(profile)
    {
        this.publicKey  = publicKey;
        this.privateKey = privateKey;
    }

    private static MLDsaParameters ForProfile(Profile profile) => profile.Oid switch
    {
        "2.16.840.1.101.3.4.3.32" => MLDsaParameters.ml_dsa_44_with_sha512,
        "2.16.840.1.101.3.4.3.33" => MLDsaParameters.ml_dsa_65_with_sha512,
        "2.16.840.1.101.3.4.3.34" => MLDsaParameters.ml_dsa_87_with_sha512,
        _ => throw new CryptographicException("Unsupported HashML-DSA profile.")
    };

    internal static PortableHashMLDsaKey Generate(MLDsaAlgorithm algorithm)
    {
        var profile = Resolve(algorithm);
        var generator = new MLDsaKeyPairGenerator();
        generator.Init(new MLDsaKeyGenerationParameters(new SecureRandom(), ForProfile(profile)));
        var pair = generator.GenerateKeyPair();
        return new(profile, (MLDsaPublicKeyParameters) pair.Public, (MLDsaPrivateKeyParameters) pair.Private);
    }

    internal static PortableHashMLDsaKey Import(ReadOnlyMemory<Byte> source)
    {
        var (profile, raw) = Decode(source);
        return new(profile, MLDsaPublicKeyParameters.FromEncoding(ForProfile(profile), raw));
    }

    private static HashMLDsaSigner CreateSigner(MLDsaKeyParameters key, ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
    {
        // HashMLDsaSigner consumes the message and performs the profile's prehash internally.
        var signer = new HashMLDsaSigner(key.Parameters, deterministic: false);
        signer.Init(key.IsPrivate, new ParametersWithContext(key, context.ToArray()));
        signer.BlockUpdate(data);
        return signer;
    }

    internal override Byte[] SignCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
        => CreateSigner(privateKey ?? throw new CryptographicException("A private key is required."), data, context).GenerateSignature();

    internal override Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context)
        => CreateSigner(publicKey, data, context).VerifySignature(signature.ToArray());

    internal override Byte[] ExportPublicKeyCore() => publicKey.GetEncoded();

    protected override void Dispose(Boolean disposing)
    {
        if (disposing)
            privateKey = null;
    }
}
