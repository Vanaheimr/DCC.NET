#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are experimental in .NET 11.

using System.Formats.Asn1;
using System.Security.Cryptography;
using Org.BouncyCastle.Asn1.Nist;
using Org.BouncyCastle.Crypto.Parameters;
using Alg = System.Security.Cryptography.SlhDsaAlgorithm;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Chooses the provider for SLH-DSA and HashSLH-DSA keys.</summary>
    public enum SlhDsaSignatureProvider
    {
        /// <summary>Use .NET when available and Bouncy Castle otherwise.</summary>
        Auto,
        /// <summary>Require the built-in .NET implementation.</summary>
        DotNet,
        /// <summary>Require Bouncy Castle.</summary>
        Portable
    }

    /// <summary>Creates SLH-DSA keys for the standard DCC signing and verification APIs.</summary>
    public static partial class DCCSlhDsaKey
    {
        static DCCSlhDsaKey()
        {
            EmbeddedKeyProviders.EnsureRegistered();
        }

        // Keep pure SLH-DSA and HashSLH-DSA key identifiers separate.
        private sealed record Profile(Alg Algorithm, SlhDsaParameters Parameters, String Oid);

        private static readonly Profile[] Profiles =
        [
            new(Alg.SlhDsaSha2_128s, SlhDsaParameters.slh_dsa_sha2_128s, NistObjectIdentifiers.id_slh_dsa_sha2_128s.Id),
            new(Alg.SlhDsaSha2_128f, SlhDsaParameters.slh_dsa_sha2_128f, NistObjectIdentifiers.id_slh_dsa_sha2_128f.Id),
            new(Alg.SlhDsaSha2_192s, SlhDsaParameters.slh_dsa_sha2_192s, NistObjectIdentifiers.id_slh_dsa_sha2_192s.Id),
            new(Alg.SlhDsaSha2_192f, SlhDsaParameters.slh_dsa_sha2_192f, NistObjectIdentifiers.id_slh_dsa_sha2_192f.Id),
            new(Alg.SlhDsaSha2_256s, SlhDsaParameters.slh_dsa_sha2_256s, NistObjectIdentifiers.id_slh_dsa_sha2_256s.Id),
            new(Alg.SlhDsaSha2_256f, SlhDsaParameters.slh_dsa_sha2_256f, NistObjectIdentifiers.id_slh_dsa_sha2_256f.Id),
            new(Alg.SlhDsaShake128s, SlhDsaParameters.slh_dsa_shake_128s, NistObjectIdentifiers.id_slh_dsa_shake_128s.Id),
            new(Alg.SlhDsaShake128f, SlhDsaParameters.slh_dsa_shake_128f, NistObjectIdentifiers.id_slh_dsa_shake_128f.Id),
            new(Alg.SlhDsaShake192s, SlhDsaParameters.slh_dsa_shake_192s, NistObjectIdentifiers.id_slh_dsa_shake_192s.Id),
            new(Alg.SlhDsaShake192f, SlhDsaParameters.slh_dsa_shake_192f, NistObjectIdentifiers.id_slh_dsa_shake_192f.Id),
            new(Alg.SlhDsaShake256s, SlhDsaParameters.slh_dsa_shake_256s, NistObjectIdentifiers.id_slh_dsa_shake_256s.Id),
            new(Alg.SlhDsaShake256f, SlhDsaParameters.slh_dsa_shake_256f, NistObjectIdentifiers.id_slh_dsa_shake_256f.Id),
        ];

        /// <summary>Selects a provider before key generation or import. Operation failures are never retried.</summary>
        public static SlhDsaSignatureProvider ResolveProvider(SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => provider switch
            {
                SlhDsaSignatureProvider.Portable => SlhDsaSignatureProvider.Portable,
                SlhDsaSignatureProvider.Auto or SlhDsaSignatureProvider.DotNet
                    when SlhDsa.IsSupported => SlhDsaSignatureProvider.DotNet,
                SlhDsaSignatureProvider.Auto => SlhDsaSignatureProvider.Portable,
                SlhDsaSignatureProvider.DotNet => throw new PlatformNotSupportedException("SLH-DSA is unavailable in this .NET runtime."),
                _ => throw new ArgumentOutOfRangeException(nameof(provider))
            };

        /// <summary>Returns the provider of a key created by this factory.</summary>
        public static SlhDsaSignatureProvider GetProvider(SlhDsa key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return key is PortableSlhDsaKey ? SlhDsaSignatureProvider.Portable : SlhDsaSignatureProvider.DotNet;
        }

        /// <summary>Returns the provider of a HashSLH-DSA key.</summary>
        public static SlhDsaSignatureProvider GetProvider(DCCHashSlhDsaKey key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return key is PortableHashSlhDsaKey ? SlhDsaSignatureProvider.Portable : SlhDsaSignatureProvider.DotNet;
        }

        /// <summary>Generates a HashSLH-DSA key with the RFC 9909 prehash for this parameter set.</summary>
        public static DCCHashSlhDsaKey GenerateHashKey(SlhDsaAlgorithm algorithm, SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => ResolveProvider(provider) == SlhDsaSignatureProvider.DotNet
                   ? DCCHashSlhDsaKey.GenerateKey(algorithm)
                   : PortableHashSlhDsaKey.Generate(algorithm);

        /// <summary>Imports a DER HashSLH-DSA public key. Pure SLH-DSA identifiers are rejected.</summary>
        public static DCCHashSlhDsaKey ImportHashSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source,
                                                                    SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
            => ResolveProvider(provider) == SlhDsaSignatureProvider.DotNet
                   ? DCCHashSlhDsaKey.ImportSubjectPublicKeyInfo(source)
                   : PortableHashSlhDsaKey.Import(source);

        /// <summary>Generates a new key for one of the twelve pure SLH-DSA parameter sets.</summary>
        public static SlhDsa GenerateKey(SlhDsaAlgorithm algorithm, SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
        {
            ArgumentNullException.ThrowIfNull(algorithm);
            var profile = Array.Find(Profiles, p => p.Algorithm == algorithm)
                          ?? throw new NotSupportedException(algorithm.Name);
            return ResolveProvider(provider) == SlhDsaSignatureProvider.DotNet
                       ? SlhDsa.GenerateKey(algorithm)
                       : PortableSlhDsaKey.Generate(algorithm, profile.Parameters);
        }

        /// <summary>Imports exactly one DER SubjectPublicKeyInfo with absent algorithm parameters.</summary>
        public static SlhDsa ImportSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source,
                                                       SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto)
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
                              ?? throw new CryptographicException("Unknown SLH-DSA algorithm identifier.");
                var raw = sequence.ReadBitString(out var unused);
                sequence.ThrowIfNotEmpty();
                if (unused != 0 || raw.Length != profile.Algorithm.PublicKeySizeInBytes)
                    throw new CryptographicException("Invalid SLH-DSA public key size.");

                return ResolveProvider(provider) == SlhDsaSignatureProvider.DotNet
                           ? SlhDsa.ImportSlhDsaPublicKey(profile.Algorithm, raw)
                           : new PortableSlhDsaKey(profile.Algorithm, SlhDsaPublicKeyParameters.FromEncoding(profile.Parameters, raw));
            }
            catch (AsnContentException ex)
            {
                throw new CryptographicException("Invalid SLH-DSA SubjectPublicKeyInfo.", ex);
            }
        }

        /// <summary>
        /// Checks integrity with embedded DER public keys. Use DCCXmlSignature.Verify with a trusted key to authenticate the signer.
        /// </summary>
        public static DCCSignatureVerificationResult VerifyEmbedded(String signedXmlText,
                                                                    SlhDsaSignatureProvider provider = SlhDsaSignatureProvider.Auto,
                                                                    Boolean validateSchema = true,
                                                                    DCCSignaturePolicy policy = DCCSignaturePolicy.RequireAllPresentValid)
            => DCCXmlSignature.VerifyCore(signedXmlText, null, validateSchema, policy,
                                          EmbeddedKeyProviders.Create(slh: provider));

        /// <summary>
        /// Checks <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) integrity with embedded DER public keys.
        /// Use <see cref="DCCMcborSignature.Verify(ReadOnlySpan{Byte}, SlhDsa, DCCSignaturePolicy, ReadOnlySpan{Byte})"/> with a trusted key to authenticate the signer.
        /// </summary>
        public static DCCMcborSignatureVerificationResult VerifyEmbeddedMcbor(
            ReadOnlySpan<Byte>      signedMcborBytes,
            SlhDsaSignatureProvider provider    = SlhDsaSignatureProvider.Auto,
            DCCSignaturePolicy      policy      = DCCSignaturePolicy.RequireAllPresentValid,
            ReadOnlySpan<Byte>      externalAad = default)
            => DCCMcborSignature.VerifyCore(signedMcborBytes, null, policy, externalAad,
                                            EmbeddedKeyProviders.CreateMcbor(slh: provider));
    }

}
