#pragma warning disable SYSLIB5006 // SlhDsa is experimental in .NET 11.

using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal sealed class PortableSlhDsaKey : SlhDsa
    {
        private readonly SlhDsaPublicKeyParameters publicKey;
        private SlhDsaPrivateKeyParameters? privateKey;

        internal PortableSlhDsaKey(SlhDsaAlgorithm algorithm, SlhDsaPublicKeyParameters publicKey,
                                    SlhDsaPrivateKeyParameters? privateKey = null)
            : base(algorithm)
        {
            this.publicKey  = publicKey;
            this.privateKey = privateKey;
        }

        internal static PortableSlhDsaKey Generate(SlhDsaAlgorithm algorithm, SlhDsaParameters parameters)
        {
            var generator = new SlhDsaKeyPairGenerator();
            generator.Init(new SlhDsaKeyGenerationParameters(new SecureRandom(), parameters));
            var pair = generator.GenerateKeyPair();
            return new(algorithm, (SlhDsaPublicKeyParameters) pair.Public, (SlhDsaPrivateKeyParameters) pair.Private);
        }

        internal static SlhDsaPrivateKeyParameters DecodePrivate(SlhDsaParameters parameters, ReadOnlySpan<Byte> source)
        {
            var raw = source.ToArray();
            try { return SlhDsaPrivateKeyParameters.FromEncoding(parameters, raw); }
            finally { CryptographicOperations.ZeroMemory(raw); }
        }

        private SlhDsaPrivateKeyParameters SigningKey
            => privateKey ?? throw new CryptographicException("An SLH-DSA private key is required.");

        private static SlhDsaSigner CreateSigner(SlhDsaKeyParameters key, ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
        {
            var signer = new SlhDsaSigner(key.Parameters, deterministic: false);
            signer.Init(key.IsPrivate, new ParametersWithContext(key, context.ToArray()));
            signer.BlockUpdate(data);
            return signer;
        }

        protected override void SignDataCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context, Span<Byte> destination)
            => CreateSigner(SigningKey, data, context).GenerateSignature().CopyTo(destination);

        protected override Boolean VerifyDataCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context, ReadOnlySpan<Byte> signature)
            => signature.Length == Algorithm.SignatureSizeInBytes &&
               CreateSigner(publicKey, data, context).VerifySignature(signature.ToArray());

        // HashSLH-DSA keys carry distinct identifiers and process the prehash internally.
        protected override void SignPreHashCore(ReadOnlySpan<Byte> hash, ReadOnlySpan<Byte> context,
                                                String hashAlgorithmOid, Span<Byte> destination)
            => throw new NotSupportedException("Use DCCSlhDsaKey.GenerateHashKey for HashSLH-DSA signing.");

        protected override Boolean VerifyPreHashCore(ReadOnlySpan<Byte> hash, ReadOnlySpan<Byte> context,
                                                    String hashAlgorithmOid, ReadOnlySpan<Byte> signature)
            => throw new NotSupportedException("Use DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo for HashSLH-DSA verification.");

        protected override void ExportSlhDsaPublicKeyCore(Span<Byte> destination)
            => publicKey.GetEncoded().CopyTo(destination);

        protected override void ExportSlhDsaPrivateKeyCore(Span<Byte> destination)
        {
            var raw = SigningKey.GetEncoded();
            try
            {
                raw.CopyTo(destination);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
            }
        }

        protected override void Dispose(Boolean disposing)
        {
            if (disposing)
                privateKey = null;
            base.Dispose(disposing);
        }
    }

}
