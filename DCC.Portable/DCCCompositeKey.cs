#pragma warning disable SYSLIB5006 // CompositeMLDsa is experimental in .NET 11.

using System.Formats.Asn1;
using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Chooses the implementation when generating or importing a composite key.</summary>
    public enum CompositeSignatureProvider
    {
        /// <summary>Prefer the platform implementation when it supports the requested profile.</summary>
        Auto,
        /// <summary>Require the built-in .NET implementation.</summary>
        DotNet,
        /// <summary>Use the portable RFC 10073 implementation.</summary>
        Portable
    }

    /// <summary>Creates composite keys for the existing DCC signing and verification APIs.</summary>
    public static partial class DCCCompositeKey
    {
        static DCCCompositeKey()
        {
            EmbeddedKeyProviders.EnsureRegistered();
        }

        /// <summary>Resolves provider availability before any key operation. Operation failures are never retried.</summary>
        public static CompositeSignatureProvider ResolveProvider(CompositeMLDsaAlgorithm algorithm,
                                                                  CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
        {
            ArgumentNullException.ThrowIfNull(algorithm);
            return provider switch
            {
                CompositeSignatureProvider.Portable => CompositeSignatureProvider.Portable,
                CompositeSignatureProvider.Auto or CompositeSignatureProvider.DotNet
                    when CompositeMLDsa.IsAlgorithmSupported(algorithm) => CompositeSignatureProvider.DotNet,
                CompositeSignatureProvider.Auto => CompositeSignatureProvider.Portable,
                CompositeSignatureProvider.DotNet => throw new PlatformNotSupportedException(algorithm.Name),
                _ => throw new ArgumentOutOfRangeException(nameof(provider))
            };
        }

        /// <summary>Returns the provider of a key created by this factory.</summary>
        public static CompositeSignatureProvider GetProvider(CompositeMLDsa key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return key is PortableCompositeKey ? CompositeSignatureProvider.Portable : CompositeSignatureProvider.DotNet;
        }

        /// <summary>Generates a new signing key. Use encrypted PKCS#8 when persisting private keys.</summary>
        public static CompositeMLDsa GenerateKey(CompositeMLDsaAlgorithm algorithm,
                                                 CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
            => ResolveProvider(algorithm, provider) == CompositeSignatureProvider.DotNet
                   ? CompositeMLDsa.GenerateKey(algorithm)
                   : PortableCompositeKey.Generate(CompositeProfile.ForAlgorithm(algorithm));

        /// <summary>Imports one DER SubjectPublicKeyInfo with an RFC 10073 algorithm identifier and absent parameters.</summary>
        public static CompositeMLDsa ImportSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source,
                                                               CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
        {
            try
            {
                var reader = new AsnReader(source, AsnEncodingRules.DER);
                var sequence = reader.ReadSequence();
                reader.ThrowIfNotEmpty();
                var identifier = sequence.ReadSequence();
                var profile = CompositeProfile.ForOid(identifier.ReadObjectIdentifier());
                identifier.ThrowIfNotEmpty();
                var raw = sequence.ReadBitString(out var unused);
                sequence.ThrowIfNotEmpty();
                if (unused != 0)
                    throw new CryptographicException("Composite public keys must be octet aligned.");

                return ResolveProvider(profile.Algorithm, provider) == CompositeSignatureProvider.DotNet
                           ? CompositeMLDsa.ImportSubjectPublicKeyInfo(source.Span)
                           : PortableCompositeKey.Import(profile, raw);
            }
            catch (AsnContentException ex)
            {
                throw new CryptographicException("Invalid composite SubjectPublicKeyInfo.", ex);
            }
        }

        /// <summary>
        /// Checks XML integrity using embedded keys, selecting the provider for composite DEREncodedKeyValue elements.
        /// Embedded keys do not establish signer identity. Use DCCXmlSignature.Verify with a trusted key for authentication.
        /// </summary>
        public static DCCSignatureVerificationResult VerifyEmbedded(String signedXmlText,
                                                                    CompositeSignatureProvider provider = CompositeSignatureProvider.Auto,
                                                                    Boolean validateSchema = true,
                                                                    DCCSignaturePolicy policy = DCCSignaturePolicy.RequireAllPresentValid)
            => DCCXmlSignature.VerifyCore(signedXmlText, null, validateSchema, policy,
                                          EmbeddedKeyProviders.Create(composite: provider));

        /// <summary>
        /// Checks <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) integrity using embedded <c>"spki"</c> / <c>x5chain</c> keys,
        /// selecting the provider for RFC 10073 composite public keys (plus portable <c>SLH-DSA</c> and <c>Ed25519</c>/<c>Ed448</c>).
        /// Embedded keys do not establish signer identity. Use <see cref="DCCMcborSignature.Verify(ReadOnlySpan{Byte}, CompositeMLDsa, DCCSignaturePolicy, ReadOnlySpan{Byte})"/> with a trusted key for authentication.
        /// </summary>
        public static DCCMcborSignatureVerificationResult VerifyEmbeddedMcbor(
            ReadOnlySpan<Byte>         signedMcborBytes,
            CompositeSignatureProvider provider    = CompositeSignatureProvider.Auto,
            DCCSignaturePolicy         policy      = DCCSignaturePolicy.RequireAllPresentValid,
            ReadOnlySpan<Byte>         externalAad = default)
            => DCCMcborSignature.VerifyCore(signedMcborBytes, null, policy, externalAad,
                                            EmbeddedKeyProviders.CreateMcbor(composite: provider));
    }

}
