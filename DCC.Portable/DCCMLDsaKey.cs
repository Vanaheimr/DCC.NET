#pragma warning disable SYSLIB5006 // CompositeMLDsa and SlhDsa are experimental in .NET 11.

using System.Security.Cryptography;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Chooses the provider for HashML-DSA keys.</summary>
    public enum MLDsaSignatureProvider
    {
        /// <summary>Use .NET when available and Bouncy Castle otherwise.</summary>
        Auto,
        /// <summary>Require the built-in .NET implementation.</summary>
        DotNet,
        /// <summary>Require Bouncy Castle.</summary>
        Portable
    }


    /// <summary>Creates HashML-DSA keys for the standard DCC signing and verification APIs.</summary>
    public static partial class DCCMLDsaKey
    {
        /// <summary>Selects a provider before key generation or import. Operation failures are never retried.</summary>
        public static MLDsaSignatureProvider ResolveProvider(MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => provider switch
            {
                MLDsaSignatureProvider.Portable => MLDsaSignatureProvider.Portable,
                MLDsaSignatureProvider.Auto or MLDsaSignatureProvider.DotNet
                    when MLDsa.IsSupported => MLDsaSignatureProvider.DotNet,
                MLDsaSignatureProvider.Auto => MLDsaSignatureProvider.Portable,
                MLDsaSignatureProvider.DotNet => throw new PlatformNotSupportedException("ML-DSA is unavailable in this .NET runtime."),
                _ => throw new ArgumentOutOfRangeException(nameof(provider))
            };

        /// <summary>Returns the provider of a HashML-DSA key.</summary>
        public static MLDsaSignatureProvider GetProvider(DCCHashMLDsaKey key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return key is PortableHashMLDsaKey ? MLDsaSignatureProvider.Portable : MLDsaSignatureProvider.DotNet;
        }

        /// <summary>Generates a HashML-DSA key with the NIST SHA-512 prehash for this parameter set.</summary>
        public static DCCHashMLDsaKey GenerateHashKey(MLDsaAlgorithm algorithm, MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => ResolveProvider(provider) == MLDsaSignatureProvider.DotNet
                   ? DCCHashMLDsaKey.GenerateKey(algorithm)
                   : PortableHashMLDsaKey.Generate(algorithm);

        /// <summary>Imports a DER HashML-DSA public key. Pure ML-DSA identifiers are rejected.</summary>
        public static DCCHashMLDsaKey ImportHashSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source,
                                                                    MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto)
            => ResolveProvider(provider) == MLDsaSignatureProvider.DotNet
                   ? DCCHashMLDsaKey.ImportSubjectPublicKeyInfo(source)
                   : PortableHashMLDsaKey.Import(source);

        /// <summary>
        /// Checks integrity with embedded DER public keys. Use DCCXmlSignature.Verify with a trusted key to authenticate the signer.
        /// </summary>
        public static DCCSignatureVerificationResult VerifyEmbedded(String signedXmlText,
                                                                    MLDsaSignatureProvider provider = MLDsaSignatureProvider.Auto,
                                                                    Boolean validateSchema = true,
                                                                    DCCSignaturePolicy policy = DCCSignaturePolicy.RequireAllPresentValid)
            => DCCXmlSignature.VerifyCore(signedXmlText, null, validateSchema, policy,
                                          EmbeddedKeyProviders.Create(ml: provider));

        /// <summary>
        /// Checks <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) integrity with embedded DER public keys.
        /// Use <see cref="DCCMcborSignature.Verify(ReadOnlySpan{Byte}, DCCHashMLDsaKey, DCCSignaturePolicy, ReadOnlySpan{Byte})"/> with a trusted key to authenticate the signer.
        /// </summary>
        public static DCCMcborSignatureVerificationResult VerifyEmbeddedMcbor(
            ReadOnlySpan<Byte>     signedMcborBytes,
            MLDsaSignatureProvider provider    = MLDsaSignatureProvider.Auto,
            DCCSignaturePolicy     policy      = DCCSignaturePolicy.RequireAllPresentValid,
            ReadOnlySpan<Byte>     externalAad = default)
            => DCCMcborSignature.VerifyCore(signedMcborBytes, null, policy, externalAad,
                                            EmbeddedKeyProviders.CreateMcbor(ml: provider));
    }

    internal static class EmbeddedKeyProviders
    {
        static EmbeddedKeyProviders()
        {
            DCCXmlSignature.EdDsaImporter = DCCPortableEdDsa.ImportSubjectPublicKeyInfo;
            DCCMcborSignature.RegisterDefaultPortableImporters(CreateMcbor());
        }

        internal static void EnsureRegistered() { }

        internal static DCCXmlSignature.EmbeddedKeyImporters Create(
            CompositeSignatureProvider composite = CompositeSignatureProvider.Auto,
            SlhDsaSignatureProvider slh = SlhDsaSignatureProvider.Auto,
            MLDsaSignatureProvider ml = MLDsaSignatureProvider.Auto)
            => new(bytes => DCCCompositeKey.ImportSubjectPublicKeyInfo(bytes, composite),
                   bytes => DCCSlhDsaKey.ImportSubjectPublicKeyInfo(bytes, slh),
                   bytes => DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo(bytes, slh),
                   bytes => DCCMLDsaKey.ImportHashSubjectPublicKeyInfo(bytes, ml),
                   DCCPortableEdDsa.ImportSubjectPublicKeyInfo);

        internal static DCCMcborSignature.EmbeddedMcborKeyImporters CreateMcbor(
            CompositeSignatureProvider composite = CompositeSignatureProvider.Auto,
            SlhDsaSignatureProvider    slh       = SlhDsaSignatureProvider.Auto,
            MLDsaSignatureProvider     ml        = MLDsaSignatureProvider.Auto)
            => new(bytes => DCCCompositeKey.ImportSubjectPublicKeyInfo(bytes, composite),
                   bytes => DCCSlhDsaKey.ImportSubjectPublicKeyInfo(bytes, slh),
                   bytes => DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo(bytes, slh),
                   bytes => DCCMLDsaKey.ImportHashSubjectPublicKeyInfo(bytes, ml),
                   DCCPortableEdDsa.ImportSubjectPublicKeyInfo);
    }

}
