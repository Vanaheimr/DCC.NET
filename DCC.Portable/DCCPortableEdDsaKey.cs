using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Math.EC.Rfc8032;
using Org.BouncyCastle.Security;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Portable RFC 8032 / RFC 8410 Edwards-curve (<c>Ed25519</c> and <c>Ed448</c>, COSE <c>alg = -8</c>) key factory
    /// and XMLDSig / <c>mCBOR-DCC</c> embedded-key verifier backed by BouncyCastle.
    /// </summary>
    public static class DCCPortableEdDsa
    {
        static DCCPortableEdDsa()
        {
            EmbeddedKeyProviders.EnsureRegistered();
        }

        /// <summary>Generates a new RFC 8032 <c>Ed25519</c> or <c>Ed448</c> signing key.</summary>
        public static DCCEdDsaKey GenerateKey(DCCEdDsaAlgorithm algorithm = DCCEdDsaAlgorithm.Ed25519)
        {
            var random = new SecureRandom();
            return algorithm switch
            {
                DCCEdDsaAlgorithm.Ed25519 => PortableEdDsaKey.FromEd25519Private(new Ed25519PrivateKeyParameters(random)),
                DCCEdDsaAlgorithm.Ed448   => PortableEdDsaKey.FromEd448Private(new Ed448PrivateKeyParameters(random)),
                _                         => throw new ArgumentOutOfRangeException(nameof(algorithm))
            };
        }

        /// <summary>Imports an RFC 8410 DER <c>SubjectPublicKeyInfo</c> (<c>Ed25519</c> or <c>Ed448</c> with absent parameters).</summary>
        public static DCCEdDsaKey ImportSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source)
        {
            var (alg, raw) = DCCEdDsaKey.ParseSubjectPublicKeyInfo(source);
            return ImportPublicKey(alg, raw);
        }

        /// <summary>Imports a raw RFC 8032 public key (<c>32</c> bytes for <c>Ed25519</c>, <c>57</c> bytes for <c>Ed448</c>).</summary>
        public static DCCEdDsaKey ImportPublicKey(DCCEdDsaAlgorithm algorithm, ReadOnlySpan<Byte> rawPublicKey)
        {
            return algorithm switch
            {
                DCCEdDsaAlgorithm.Ed25519 when rawPublicKey.Length == 32 && Ed25519.ValidatePublicKeyFull(rawPublicKey)
                    => PortableEdDsaKey.FromEd25519Public(new Ed25519PublicKeyParameters(rawPublicKey)),

                DCCEdDsaAlgorithm.Ed448 when rawPublicKey.Length == 57 && Ed448.ValidatePublicKeyFull(rawPublicKey)
                    => PortableEdDsaKey.FromEd448Public(new Ed448PublicKeyParameters(rawPublicKey)),

                _ => throw new CryptographicException($"Invalid RFC 8032 {algorithm} public key.")
            };
        }

        /// <summary>Imports a raw RFC 8032 private seed (<c>32</c> bytes for <c>Ed25519</c>, <c>57</c> bytes for <c>Ed448</c>).</summary>
        public static DCCEdDsaKey ImportPrivateKey(DCCEdDsaAlgorithm algorithm, ReadOnlySpan<Byte> rawPrivateSeed)
        {
            return algorithm switch
            {
                DCCEdDsaAlgorithm.Ed25519 when rawPrivateSeed.Length == Ed25519PrivateKeyParameters.KeySize
                    => PortableEdDsaKey.FromEd25519Private(new Ed25519PrivateKeyParameters(rawPrivateSeed)),

                DCCEdDsaAlgorithm.Ed448 when rawPrivateSeed.Length == Ed448PrivateKeyParameters.KeySize
                    => PortableEdDsaKey.FromEd448Private(new Ed448PrivateKeyParameters(rawPrivateSeed)),

                _ => throw new CryptographicException($"Invalid RFC 8032 {algorithm} private key seed length.")
            };
        }

        /// <summary>Imports an RFC 8410 unencrypted PKCS#8 <c>OneAsymmetricKey</c> DER private key.</summary>
        public static DCCEdDsaKey ImportPkcs8PrivateKey(ReadOnlyMemory<Byte> source)
        {
            try
            {
                var info = Pkcs8PrivateKeyInfo.Decode(source, out var read, skipCopy: true);
                if (read != source.Length || info.AlgorithmParameters.HasValue || info.AlgorithmId.Value is not { } oid)
                    throw new CryptographicException("Expected one RFC 8410 EdDSA PKCS#8 key with absent parameters.");

                var alg = oid switch
                {
                    DCCEdDsaKey.Ed25519Oid => DCCEdDsaAlgorithm.Ed25519,
                    DCCEdDsaKey.Ed448Oid   => DCCEdDsaAlgorithm.Ed448,
                    _                      => throw new CryptographicException($"OID '{oid}' is not an RFC 8410 Ed25519 or Ed448 key.")
                };

                var innerReader = new AsnReader(info.PrivateKeyBytes, AsnEncodingRules.DER);
                var seed        = innerReader.ReadOctetString();
                innerReader.ThrowIfNotEmpty();
                try
                {
                    return ImportPrivateKey(alg, seed);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(seed);
                }
            }
            catch (AsnContentException ex)
            {
                throw new CryptographicException("Invalid RFC 8410 EdDSA PKCS#8 private key.", ex);
            }
        }

        /// <summary>Checks XMLDSig integrity with embedded keys. Use a trusted key to authenticate the signer.</summary>
        public static DCCSignatureVerificationResult VerifyEmbedded(String signedXmlText,
                                                                    Boolean validateSchema = true,
                                                                    DCCSignaturePolicy policy = DCCSignaturePolicy.RequireAllPresentValid)
            => DCCXmlSignature.VerifyCore(signedXmlText, null, validateSchema, policy, EmbeddedKeyProviders.Create());

        /// <summary>
        /// Verifies a signed <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) envelope using embedded <c>"spki"</c> / <c>x5chain</c>
        /// public keys with portable <c>Ed25519</c>, <c>Ed448</c>, <c>SLH-DSA</c>, and RFC 10073 <c>CompositeMLDsa</c> support.
        /// </summary>
        public static DCCMcborSignatureVerificationResult VerifyEmbeddedMcbor(
            ReadOnlySpan<Byte> signedMcborBytes,
            DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireAllPresentValid,
            ReadOnlySpan<Byte> externalAad = default)
            => DCCMcborSignature.VerifyCore(
                   signedMcborBytes,
                   trustedKeys: null,
                   policy:      policy,
                   externalAad: externalAad,
                   importers:   EmbeddedKeyProviders.CreateMcbor());
    }

    internal sealed class PortableEdDsaKey : DCCEdDsaKey
    {
        private readonly AsymmetricKeyParameter publicKey;
        private AsymmetricKeyParameter?         privateKey;

        private PortableEdDsaKey(DCCEdDsaAlgorithm algorithm, AsymmetricKeyParameter publicKey, AsymmetricKeyParameter? privateKey)
            : base(algorithm)
        {
            this.publicKey  = publicKey;
            this.privateKey = privateKey;
        }

        internal static PortableEdDsaKey FromEd25519Private(Ed25519PrivateKeyParameters sk)
            => new(DCCEdDsaAlgorithm.Ed25519, sk.GeneratePublicKey(), sk);

        internal static PortableEdDsaKey FromEd25519Public(Ed25519PublicKeyParameters pk)
            => new(DCCEdDsaAlgorithm.Ed25519, pk, null);

        internal static PortableEdDsaKey FromEd448Private(Ed448PrivateKeyParameters sk)
            => new(DCCEdDsaAlgorithm.Ed448, sk.GeneratePublicKey(), sk);

        internal static PortableEdDsaKey FromEd448Public(Ed448PublicKeyParameters pk)
            => new(DCCEdDsaAlgorithm.Ed448, pk, null);

        protected override Byte[] ExportPublicKeyCore()
            => publicKey switch
            {
                Ed25519PublicKeyParameters ed25519 => ed25519.GetEncoded(),
                Ed448PublicKeyParameters   ed448   => ed448.GetEncoded(),
                _                                  => throw new InvalidOperationException("Unexpected EdDSA public key type.")
            };

        protected override Byte[] ExportPrivateKeyCore()
            => privateKey switch
            {
                Ed25519PrivateKeyParameters ed25519 => ed25519.GetEncoded(),
                Ed448PrivateKeyParameters   ed448   => ed448.GetEncoded(),
                _                                   => throw new CryptographicException("This EdDSA key instance only holds a public key.")
            };

        protected override Byte[] SignCore(ReadOnlySpan<Byte> data)
        {
            if (privateKey is null)
                throw new CryptographicException("This EdDSA key instance only holds a public key.");

            ISigner signer = Algorithm == DCCEdDsaAlgorithm.Ed25519
                                 ? new Ed25519Signer()
                                 : new Ed448Signer([]);
            signer.Init(forSigning: true, privateKey);
            signer.BlockUpdate(data);
            return signer.GenerateSignature();
        }

        protected override Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature)
        {
            ISigner signer = Algorithm == DCCEdDsaAlgorithm.Ed25519
                                 ? new Ed25519Signer()
                                 : new Ed448Signer([]);
            signer.Init(forSigning: false, publicKey);
            signer.BlockUpdate(data);
            return signer.VerifySignature(signature.ToArray());
        }

        protected override void Dispose(Boolean disposing)
        {
            privateKey = null;
        }
    }

}
