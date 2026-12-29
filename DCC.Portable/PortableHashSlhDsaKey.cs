#pragma warning disable SYSLIB5006 // SlhDsa is experimental in .NET 11.

using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal sealed class PortableHashSlhDsaKey : DCCHashSlhDsaKey
    {
        private readonly SlhDsaPublicKeyParameters publicKey;
        private SlhDsaPrivateKeyParameters? privateKey;

        private PortableHashSlhDsaKey(Profile profile, SlhDsaPublicKeyParameters publicKey,
                                      SlhDsaPrivateKeyParameters? privateKey = null) : base(profile)
        {
            this.publicKey  = publicKey;
            this.privateKey = privateKey;
        }

        private static SlhDsaParameters ForProfile(Profile profile) => profile.Oid switch
        {
            "2.16.840.1.101.3.4.3.35" => SlhDsaParameters.slh_dsa_sha2_128s_with_sha256,
            "2.16.840.1.101.3.4.3.36" => SlhDsaParameters.slh_dsa_sha2_128f_with_sha256,
            "2.16.840.1.101.3.4.3.37" => SlhDsaParameters.slh_dsa_sha2_192s_with_sha512,
            "2.16.840.1.101.3.4.3.38" => SlhDsaParameters.slh_dsa_sha2_192f_with_sha512,
            "2.16.840.1.101.3.4.3.39" => SlhDsaParameters.slh_dsa_sha2_256s_with_sha512,
            "2.16.840.1.101.3.4.3.40" => SlhDsaParameters.slh_dsa_sha2_256f_with_sha512,
            "2.16.840.1.101.3.4.3.41" => SlhDsaParameters.slh_dsa_shake_128s_with_shake128,
            "2.16.840.1.101.3.4.3.42" => SlhDsaParameters.slh_dsa_shake_128f_with_shake128,
            "2.16.840.1.101.3.4.3.43" => SlhDsaParameters.slh_dsa_shake_192s_with_shake256,
            "2.16.840.1.101.3.4.3.44" => SlhDsaParameters.slh_dsa_shake_192f_with_shake256,
            "2.16.840.1.101.3.4.3.45" => SlhDsaParameters.slh_dsa_shake_256s_with_shake256,
            "2.16.840.1.101.3.4.3.46" => SlhDsaParameters.slh_dsa_shake_256f_with_shake256,
            _ => throw new CryptographicException("Unsupported HashSLH-DSA profile.")
        };

        internal static PortableHashSlhDsaKey Generate(SlhDsaAlgorithm algorithm)
        {
            var profile = Resolve(algorithm);
            var generator = new SlhDsaKeyPairGenerator();
            generator.Init(new SlhDsaKeyGenerationParameters(new SecureRandom(), ForProfile(profile)));
            var pair = generator.GenerateKeyPair();
            return new(profile, (SlhDsaPublicKeyParameters) pair.Public, (SlhDsaPrivateKeyParameters) pair.Private);
        }

        internal static PortableHashSlhDsaKey ImportPrivate(Profile profile, ReadOnlySpan<Byte> source)
        {
            var key = PortableSlhDsaKey.DecodePrivate(ForProfile(profile), source);
            return new(profile, key.GetPublicKey(), key);
        }

        internal static PortableHashSlhDsaKey Import(ReadOnlyMemory<Byte> source)
        {
            var (profile, raw) = Decode(source);
            return new(profile, SlhDsaPublicKeyParameters.FromEncoding(ForProfile(profile), raw));
        }

        private static HashSlhDsaSigner CreateSigner(SlhDsaKeyParameters key, ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
        {
            // HashSlhDsaSigner consumes the message and performs the profile's prehash internally.
            var signer = new HashSlhDsaSigner(key.Parameters, deterministic: false);
            signer.Init(key.IsPrivate, new ParametersWithContext(key, context.ToArray()));
            signer.BlockUpdate(data);
            return signer;
        }

        internal override Byte[] SignCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
            => CreateSigner(privateKey ?? throw new CryptographicException("A private key is required."), data, context).GenerateSignature();

        internal override Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context)
            => CreateSigner(publicKey, data, context).VerifySignature(signature.ToArray());

        internal override Byte[] ExportPublicKeyCore() => publicKey.GetEncoded();

        internal override Byte[] ExportPrivateKeyCore()
            => privateKey?.GetEncoded() ?? throw new CryptographicException("A private key is required.");

        protected override void Dispose(Boolean disposing)
        {
            if (disposing)
                privateKey = null;
        }
    }

}
