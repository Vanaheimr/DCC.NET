using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal sealed class PortableHashMLDsaKey : DCCHashMLDsaKey
    {
        private readonly MLDsaPublicKeyParameters publicKey;
        private MLDsaPrivateKeyParameters? privateKey;
        private Byte[]? privateSeed;

        private PortableHashMLDsaKey(Profile profile, MLDsaPublicKeyParameters publicKey,
                                      MLDsaPrivateKeyParameters? privateKey = null, Byte[]? seed = null) : base(profile)
        {
            this.publicKey  = publicKey;
            this.privateKey = privateKey;
            privateSeed = seed;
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
            return FromSeed(profile, RandomNumberGenerator.GetBytes(algorithm.PrivateSeedSizeInBytes));
        }

        // Bouncy Castle may retain the supplied seed. Keep an owned copy until disposal.
        internal static PortableHashMLDsaKey FromSeed(Profile profile, Byte[] owned)
        {
            try
            {
                var key = MLDsaPrivateKeyParameters.FromSeed(ForProfile(profile), owned);
                return new(profile, key.GetPublicKey(), key, owned);
            }
            catch
            {
                CryptographicOperations.ZeroMemory(owned);
                throw;
            }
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

        internal override Byte[] ExportPrivateKeyCore()
            => privateSeed?.ToArray() ?? throw new CryptographicException("A private key is required.");

        protected override void Dispose(Boolean disposing)
        {
            if (disposing)
            {
                privateKey = null;
                if (privateSeed is not null)
                    CryptographicOperations.ZeroMemory(privateSeed);
                privateSeed = null;
            }
        }
    }

}
