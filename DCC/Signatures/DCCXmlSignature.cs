#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Cryptographic family of a DCC XML Digital Signature.
    /// </summary>
    public enum DCCSignatureFamily : Byte
    {
        /// <summary>Classical public-key cryptography (RSA, ECDSA or EdDSA).</summary>
        Classical = 0,

        /// <summary>Pure Post-Quantum Cryptography (NIST FIPS 204 ML-DSA or NIST FIPS 205 SLH-DSA).</summary>
        PostQuantum = 1,

        /// <summary>Atomic IETF LAMPS Composite Hybrid signature combining ML-DSA with RSA or ECDSA in a single cryptographic binding.</summary>
        HybridComposite = 2
    }

    /// <summary>
    /// Verification policy controlling quantum-readiness requirements when verifying a signed DCC.
    /// </summary>
    public enum DCCSignaturePolicy : Byte
    {
        /// <summary>Requires at least one signature, and every signature present on the document must be cryptographically valid.</summary>
        RequireAllPresentValid = 0,

        /// <summary>
        /// Requires every present signature to be valid AND at least one post-quantum or composite-hybrid signature
        /// (<see cref="DCCSignatureFamily.PostQuantum"/> or <see cref="DCCSignatureFamily.HybridComposite"/>).
        /// </summary>
        RequirePostQuantum = 1,

        /// <summary>
        /// Requires every present signature to be valid AND hybrid cryptographic protection:
        /// either an atomic <see cref="DCCSignatureFamily.HybridComposite"/> signature (e.g. <c>ML-DSA-65 + ECDSA-P256</c>)
        /// OR a dual co-signature pair combining at least one <see cref="DCCSignatureFamily.Classical"/> signature
        /// and at least one <see cref="DCCSignatureFamily.PostQuantum"/> signature.
        /// </summary>
        RequireHybrid = 2
    }

    /// <summary>
    /// Detailed verification metadata for a single <c>&lt;ds:Signature&gt;</c> element on a DCC.
    /// </summary>
    public sealed record DCCSingleSignatureInfo(
        Int32              Index,
        String?            SignatureId,
        String             AlgorithmUri,
        DCCSignatureFamily Family,
        Boolean            IsValid,
        String?            SignerSubject,
        String?            Error)
    {
        /// <summary>Cryptographic result for this signer, including unavailable keys.</summary>
        public DCCCheckStatus Integrity => IsValid ? DCCCheckStatus.Valid :
                                           Unavailable ? DCCCheckStatus.NotChecked : DCCCheckStatus.Invalid;

        internal Boolean Unavailable { get; init; }

        /// <summary>Zero-based index into the caller's trusted keys on success. Embedded keys have no index.</summary>
        public Int32? TrustedKeyIndex { get; internal init; }
    }

    /// <summary>
    /// Represents the outcome of verifying one or more W3C XML Digital Signatures (<c>&lt;ds:Signature&gt;</c>)
    /// on a PTB Digital Calibration Certificate across Classical (RSA/ECDSA/EdDSA), PQC (ML-DSA/SLH-DSA), and Hybrid algorithms.
    /// </summary>
    public sealed record DCCSignatureVerificationResult : DCCVerificationResult
    {
        /// <summary>Gets a value indicating whether at least one <c>&lt;ds:Signature&gt;</c> element was present.</summary>
        public Boolean IsSigned
            => SignatureCount > 0;

        /// <summary>
        /// Gets a value indicating whether at least one signature was present, every signature verified cleanly,
        /// and the requested <see cref="DCCSignaturePolicy"/> (plus optional XSD schema check) succeeded.
        /// </summary>
        public override Boolean AllValid
            => SignatureCount > 0 && Errors.Count == 0;

        /// <summary>Gets a value indicating whether at least one valid pure PQC or Composite-Hybrid signature was verified.</summary>
        public Boolean IsQuantumResistant
            => Signatures.Any(s => s.IsValid && s.Family is DCCSignatureFamily.PostQuantum or DCCSignatureFamily.HybridComposite);

        /// <summary>
        /// Gets a value indicating whether hybrid protection is active and valid (either an atomic <see cref="DCCSignatureFamily.HybridComposite"/>
        /// signature, or both a valid <see cref="DCCSignatureFamily.Classical"/> and a valid <see cref="DCCSignatureFamily.PostQuantum"/> signature).
        /// </summary>
        public Boolean IsHybridProtected
            => Signatures.Any(s => s.IsValid && s.Family == DCCSignatureFamily.HybridComposite) ||
               (Signatures.Any(s => s.IsValid && s.Family == DCCSignatureFamily.Classical) &&
                Signatures.Any(s => s.IsValid && s.Family == DCCSignatureFamily.PostQuantum));

        /// <summary>Gets the number of <c>&lt;ds:Signature&gt;</c> elements inspected.</summary>
        public Int32 SignatureCount
            => Signatures.Count;

        /// <summary>Gets per-signature verification details (algorithm URI, cryptographic family, signer subject, validity).</summary>
        public IReadOnlyList<DCCSingleSignatureInfo> Signatures { get; }

        /// <summary>Gets the X.509 certificate subjects extracted from embedded <c>&lt;ds:KeyInfo&gt;</c> blocks, if any.</summary>
        public IReadOnlyList<String> SignerSubjects { get; }

        /// <summary>Gets any signature, policy, or schema verification error messages.</summary>
        public IReadOnlyList<String> Errors { get; }

        /// <summary>Creates a <see cref="DCCSignatureVerificationResult"/>.</summary>
        public DCCSignatureVerificationResult(IEnumerable<DCCSingleSignatureInfo> signatures,
                                              IEnumerable<String>                 signerSubjects,
                                              IEnumerable<String>                 errors)
        {
            Signatures     = [.. signatures];
            SignerSubjects = [.. signerSubjects];
            Errors         = [.. errors];
        }
    }

    /// <summary>
    /// Wraps any asymmetric signing or verification key supported by <see cref="DCCXmlSignature"/>:
    /// Classical (<see cref="RSA"/>, <see cref="ECDsa"/>, <see cref="DCCEdDsaKey"/>), Post-Quantum (<see cref="MLDsa"/>, <see cref="SlhDsa"/>),
    /// Atomic Hybrid (<see cref="CompositeMLDsa"/>), or an <see cref="X509Certificate2"/> carrying any of those keys.
    /// </summary>
    public sealed class DCCSigningCredential : IDisposable
    {
        private readonly Boolean ownsKey;

        internal RSA?                 RsaKey           { get; }
        internal HashAlgorithmName    RsaHashAlgorithm { get; private init; } = HashAlgorithmName.SHA256;
        internal RSASignaturePadding  RsaPadding       { get; private init; } = RSASignaturePadding.Pkcs1;
        internal ECDsa?               EcdsaKey         { get; }
        internal DCCEdDsaKey?         EdDsaKey         { get; private init; }
        internal MLDsa?               MLDsaKey         { get; }
        internal SlhDsa?              SlhDsaKey        { get; }
        internal DCCPreHashKey?       PreHashKey       { get; private init; }
        internal CompositeMLDsa?      CompositeKey     { get; }

        /// <summary>Gets the optional X.509 certificate associated with this credential.</summary>
        public X509Certificate2? Certificate { get; }

        /// <summary>Gets the optional XML <c>Id</c> attribute to assign to <c>&lt;ds:Signature&gt;</c> (or UTF-8 COSE <c>kid</c> when <see cref="KeyId"/> is unset).</summary>
        public String? SignatureId { get; }

        /// <summary>Gets an optional raw binary COSE <c>kid</c> (protected header label <c>4</c>) for <see cref="DCCMcborSignature"/>.</summary>
        public Byte[]? KeyId { get; init; }

        /// <summary>
        /// Gets or sets how <see cref="DCCMcborSignature"/> binds <see cref="Certificate"/> to the signature.
        /// XML signatures do not use this setting.
        /// </summary>
        public DCCCertificateBinding CertificateBinding { get; set; } = DCCCertificateBinding.X5Chain;

        private DCCSigningCredential(RSA?              rsa,
                                     ECDsa?            ecdsa,
                                     MLDsa?            mldsa,
                                     SlhDsa?           slhdsa,
                                     CompositeMLDsa?   composite,
                                     X509Certificate2? cert,
                                     String?           signatureId,
                                     Boolean           ownsKey)
        {
            RsaKey       = rsa;
            EcdsaKey     = ecdsa;
            MLDsaKey     = mldsa;
            SlhDsaKey    = slhdsa;
            CompositeKey = composite;
            Certificate  = cert;
            SignatureId  = signatureId;
            this.ownsKey = ownsKey;
        }

        /// <summary>Creates a signing credential from an <see cref="RSA"/> private key (defaults to <c>SHA-256</c> + PKCS#1 v1.5).</summary>
        public static DCCSigningCredential FromRSA(RSA key, X509Certificate2? certificate = null, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            return new(key, null, null, null, null, certificate, signatureId, ownsKey: false);
        }

        /// <summary>
        /// Creates a signing credential from an <see cref="RSA"/> private key with explicit hash algorithm (<c>SHA256/384/512</c>)
        /// and padding (<see cref="RSASignaturePadding.Pkcs1"/> for COSE <c>-257..-259</c> / XMLDSig, or <see cref="RSASignaturePadding.Pss"/> for COSE <c>-37..-39</c> / XMLDSig MGF1).
        /// </summary>
        public static DCCSigningCredential FromRSA(RSA                 key,
                                                   HashAlgorithmName   hashAlgorithm,
                                                   RSASignaturePadding padding,
                                                   X509Certificate2?   certificate = null,
                                                   String?             signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            ArgumentNullException.ThrowIfNull(padding);

            if (hashAlgorithm != HashAlgorithmName.SHA256 &&
                hashAlgorithm != HashAlgorithmName.SHA384 &&
                hashAlgorithm != HashAlgorithmName.SHA512)
            {
                throw new ArgumentException($"Unsupported RSA hash algorithm '{hashAlgorithm.Name}'. Expected SHA256, SHA384, or SHA512.", nameof(hashAlgorithm));
            }

            if (padding != RSASignaturePadding.Pkcs1 && padding != RSASignaturePadding.Pss)
                throw new ArgumentException($"Unsupported RSA signature padding '{padding}'. Expected Pkcs1 or Pss.", nameof(padding));

            return new(key, null, null, null, null, certificate, signatureId, ownsKey: false)
            {
                RsaHashAlgorithm = hashAlgorithm,
                RsaPadding       = padding
            };
        }

        /// <summary>Creates a signing credential from an <see cref="ECDsa"/> private key (NIST or BSI Brainpool curves).</summary>
        public static DCCSigningCredential FromECDsa(ECDsa key, X509Certificate2? certificate = null, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            return new(null, key, null, null, null, certificate, signatureId, ownsKey: false);
        }

        /// <summary>Creates an EdDSA (<c>Ed25519</c> / <c>Ed448</c>, COSE <c>alg = -8</c>) signing credential for XMLDSig and mCBOR-DCC.</summary>
        public static DCCSigningCredential FromEdDsa(DCCEdDsaKey key, X509Certificate2? certificate = null, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            return new(null, null, null, null, null, certificate, signatureId, ownsKey: false)
            {
                EdDsaKey = key
            };
        }

        /// <summary>Creates a Post-Quantum signing credential from a NIST FIPS 204 <see cref="MLDsa"/> private key (<c>ML-DSA-44/65/87</c>).</summary>
        public static DCCSigningCredential FromMLDsa(MLDsa key, X509Certificate2? certificate = null, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            return new(null, null, key, null, null, certificate, signatureId, ownsKey: false);
        }

        /// <summary>Creates a HashML-DSA signing credential.</summary>
        public static DCCSigningCredential FromHashMLDsa(DCCHashMLDsaKey key, String? signatureId = null)
            => FromPreHash(key, signatureId);

        /// <summary>Creates a HashSLH-DSA signing credential.</summary>
        public static DCCSigningCredential FromHashSlhDsa(DCCHashSlhDsaKey key, String? signatureId = null)
            => FromPreHash(key, signatureId);

        private static DCCSigningCredential FromPreHash(DCCPreHashKey key, String? signatureId)
            => new(null, null, null, null, null, null, signatureId, ownsKey: false)
               { PreHashKey = key ?? throw new ArgumentNullException(nameof(key)) };

        /// <summary>Creates a Post-Quantum signing credential from a NIST FIPS 205 <see cref="SlhDsa"/> private key.</summary>
        public static DCCSigningCredential FromSlhDsa(SlhDsa key, X509Certificate2? certificate = null, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            return new(null, null, null, key, null, certificate, signatureId, ownsKey: false);
        }

        /// <summary>Creates an Atomic Hybrid signing credential from an IETF <see cref="CompositeMLDsa"/> private key (e.g. <c>MLDsa65WithECDsaP256</c>).</summary>
        public static DCCSigningCredential FromCompositeMLDsa(CompositeMLDsa key, X509Certificate2? certificate = null, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(key);
            return new(null, null, null, null, key, certificate, signatureId, ownsKey: false);
        }

        /// <summary>
        /// Creates a signing credential by automatically extracting the private key (<see cref="RSA"/>, <see cref="ECDsa"/>,
        /// <see cref="MLDsa"/>, <see cref="SlhDsa"/>, or <see cref="CompositeMLDsa"/>) from an <see cref="X509Certificate2"/>.
        /// </summary>
        public static DCCSigningCredential FromCertificate(X509Certificate2 certificateWithPrivateKey, String? signatureId = null)
        {
            ArgumentNullException.ThrowIfNull(certificateWithPrivateKey);

            if (certificateWithPrivateKey.GetCompositeMLDsaPrivateKey() is { } comp)
                return new(null, null, null, null, comp, certificateWithPrivateKey, signatureId, ownsKey: true);

            if (certificateWithPrivateKey.GetMLDsaPrivateKey() is { } mldsa)
                return new(null, null, mldsa, null, null, certificateWithPrivateKey, signatureId, ownsKey: true);

            if (certificateWithPrivateKey.GetSlhDsaPrivateKey() is { } slhdsa)
                return new(null, null, null, slhdsa, null, certificateWithPrivateKey, signatureId, ownsKey: true);

            if (certificateWithPrivateKey.GetECDsaPrivateKey() is { } ecdsa)
                return new(null, ecdsa, null, null, null, certificateWithPrivateKey, signatureId, ownsKey: true);

            if (certificateWithPrivateKey.GetRSAPrivateKey() is { } rsa)
                return new(rsa, null, null, null, null, certificateWithPrivateKey, signatureId, ownsKey: true);

            throw new ArgumentException("The provided X509Certificate2 does not carry a supported RSA, ECDsa, MLDsa, SlhDsa, or CompositeMLDsa private key.", nameof(certificateWithPrivateKey));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!ownsKey)
                return;

            RsaKey?.Dispose();
            EcdsaKey?.Dispose();
            EdDsaKey?.Dispose();
            MLDsaKey?.Dispose();
            SlhDsaKey?.Dispose();
            PreHashKey?.Dispose();
            CompositeKey?.Dispose();
        }
    }

    /// <summary>
    /// Wraps a trusted verification public key (<see cref="RSA"/>, <see cref="ECDsa"/>, <see cref="DCCEdDsaKey"/>, <see cref="MLDsa"/>,
    /// <see cref="SlhDsa"/>, <see cref="CompositeMLDsa"/>, or <see cref="X509Certificate2"/>).
    /// </summary>
    public sealed class DCCVerificationKey : IDisposable
    {
        private readonly Boolean ownsKey;

        internal RSA?            RsaKey       { get; }
        internal ECDsa?          EcdsaKey     { get; }
        internal DCCEdDsaKey?    EdDsaKey     { get; private init; }
        internal MLDsa?          MLDsaKey     { get; }
        internal SlhDsa?         SlhDsaKey    { get; }
        internal DCCPreHashKey?  PreHashKey   { get; private init; }
        internal CompositeMLDsa? CompositeKey { get; }

        private DCCVerificationKey(RSA? rsa, ECDsa? ecdsa, MLDsa? mldsa, SlhDsa? slhdsa, CompositeMLDsa? composite, Boolean ownsKey)
        {
            RsaKey       = rsa;
            EcdsaKey     = ecdsa;
            MLDsaKey     = mldsa;
            SlhDsaKey    = slhdsa;
            CompositeKey = composite;
            this.ownsKey = ownsKey;
        }

        internal static DCCVerificationKey CreateOwned(RSA? rsa = null, ECDsa? ecdsa = null, MLDsa? mldsa = null, SlhDsa? slhdsa = null, CompositeMLDsa? composite = null)
            => new(rsa, ecdsa, mldsa, slhdsa, composite, ownsKey: true);

        /// <summary>Wraps a trusted <see cref="RSA"/> public key.</summary>
        public static DCCVerificationKey FromRSA(RSA key) => new(key ?? throw new ArgumentNullException(nameof(key)), null, null, null, null, false);

        /// <summary>Wraps a trusted <see cref="ECDsa"/> public key.</summary>
        public static DCCVerificationKey FromECDsa(ECDsa key) => new(null, key ?? throw new ArgumentNullException(nameof(key)), null, null, null, false);

        /// <summary>Wraps a trusted <see cref="DCCEdDsaKey"/> (<c>Ed25519</c> / <c>Ed448</c>) public key.</summary>
        public static DCCVerificationKey FromEdDsa(DCCEdDsaKey key) => WrapEdDsa(key, ownsKey: false);

        internal static DCCVerificationKey WrapEdDsa(DCCEdDsaKey key, Boolean ownsKey)
            => new(null, null, null, null, null, ownsKey)
               { EdDsaKey = key ?? throw new ArgumentNullException(nameof(key)) };

        /// <summary>Wraps a trusted <see cref="MLDsa"/> public key.</summary>
        public static DCCVerificationKey FromMLDsa(MLDsa key) => new(null, null, key ?? throw new ArgumentNullException(nameof(key)), null, null, false);

        /// <summary>Wraps a trusted HashML-DSA public key.</summary>
        public static DCCVerificationKey FromHashMLDsa(DCCHashMLDsaKey key)
            => WrapPreHash(key, false);

        /// <summary>Wraps a trusted HashSLH-DSA public key.</summary>
        public static DCCVerificationKey FromHashSlhDsa(DCCHashSlhDsaKey key)
            => WrapPreHash(key, false);

        internal static DCCVerificationKey WrapPreHash(DCCPreHashKey key, Boolean ownsKey)
            => new(null, null, null, null, null, ownsKey)
               { PreHashKey = key ?? throw new ArgumentNullException(nameof(key)) };

        /// <summary>Wraps a trusted <see cref="SlhDsa"/> public key.</summary>
        public static DCCVerificationKey FromSlhDsa(SlhDsa key) => new(null, null, null, key ?? throw new ArgumentNullException(nameof(key)), null, false);

        /// <summary>Wraps a trusted <see cref="CompositeMLDsa"/> public key.</summary>
        public static DCCVerificationKey FromCompositeMLDsa(CompositeMLDsa key) => new(null, null, null, null, key ?? throw new ArgumentNullException(nameof(key)), false);

        /// <summary>Extracts the verification public key from an <see cref="X509Certificate2"/>.</summary>
        public static DCCVerificationKey FromCertificate(X509Certificate2 certificate)
        {
            ArgumentNullException.ThrowIfNull(certificate);

            if (certificate.PublicKey.Oid.Value is DCCEdDsaKey.Ed25519Oid or DCCEdDsaKey.Ed448Oid)
            {
                var import = DCCXmlSignature.EdDsaImporter ??
                             throw new CryptographicException("EdDSA certificate verification requires DCC.Portable.");
                return WrapEdDsa(import(certificate.PublicKey.ExportSubjectPublicKeyInfo()), ownsKey: true);
            }

            if (certificate.GetCompositeMLDsaPublicKey() is { } comp)
                return new(null, null, null, null, comp, ownsKey: true);

            if (certificate.GetMLDsaPublicKey() is { } mldsa)
                return new(null, null, mldsa, null, null, ownsKey: true);

            if (certificate.GetSlhDsaPublicKey() is { } slhdsa)
                return new(null, null, null, slhdsa, null, ownsKey: true);

            if (certificate.GetECDsaPublicKey() is { } ecdsa)
                return new(null, ecdsa, null, null, null, ownsKey: true);

            if (certificate.GetRSAPublicKey() is { } rsa)
                return new(rsa, null, null, null, null, ownsKey: true);

            throw new ArgumentException("The provided X509Certificate2 does not carry a supported public key.", nameof(certificate));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!ownsKey)
                return;

            RsaKey?.Dispose();
            EcdsaKey?.Dispose();
            EdDsaKey?.Dispose();
            MLDsaKey?.Dispose();
            SlhDsaKey?.Dispose();
            PreHashKey?.Dispose();
            CompositeKey?.Dispose();
        }
    }

    /// <summary>
    /// Official W3C XMLDSig 1.1 and IETF <c>draft-eastlake-rfc9231bis-xmlsec-uris</c> / LAMPS Composite XML Signature URIs.
    /// </summary>
    public static class DCCSignatureAlgorithms
    {
        private const String W3CMore2001 = "http://www.w3.org/2001/04/xmldsig-more#";
        private const String W3CMore2026 = "http://www.w3.org/2026/08/xmldsig-more#";

        // Classical RSA
        /// <summary>RSA-SHA256 (<c>http://www.w3.org/2001/04/xmldsig-more#rsa-sha256</c>).</summary>
        public const String RsaSha256 = W3CMore2001 + "rsa-sha256";
        /// <summary>RSA-SHA384 (<c>http://www.w3.org/2001/04/xmldsig-more#rsa-sha384</c>).</summary>
        public const String RsaSha384 = W3CMore2001 + "rsa-sha384";
        /// <summary>RSA-SHA512 (<c>http://www.w3.org/2001/04/xmldsig-more#rsa-sha512</c>).</summary>
        public const String RsaSha512 = W3CMore2001 + "rsa-sha512";

        private const String W3CMore2007 = "http://www.w3.org/2007/05/xmldsig-more#";
        /// <summary>RSA-PSS with SHA-256, MGF1-SHA256 and a 32-byte salt.</summary>
        public const String RsaPssSha256 = W3CMore2007 + "sha256-rsa-MGF1";
        /// <summary>RSA-PSS with SHA-384, MGF1-SHA384 and a 48-byte salt.</summary>
        public const String RsaPssSha384 = W3CMore2007 + "sha384-rsa-MGF1";
        /// <summary>RSA-PSS with SHA-512, MGF1-SHA512 and a 64-byte salt.</summary>
        public const String RsaPssSha512 = W3CMore2007 + "sha512-rsa-MGF1";

        internal static readonly (String Uri, HashAlgorithmName Hash, RSASignaturePadding Padding, String Digest)[] RsaMappings =
        [
            (RsaSha256,    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1, SignedXml.XmlDsigSHA256Url),
            (RsaSha384,    HashAlgorithmName.SHA384, RSASignaturePadding.Pkcs1, SignedXml.XmlDsigSHA384Url),
            (RsaSha512,    HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1, SignedXml.XmlDsigSHA512Url),
            (RsaPssSha256, HashAlgorithmName.SHA256, RSASignaturePadding.Pss,   SignedXml.XmlDsigSHA256Url),
            (RsaPssSha384, HashAlgorithmName.SHA384, RSASignaturePadding.Pss,   SignedXml.XmlDsigSHA384Url),
            (RsaPssSha512, HashAlgorithmName.SHA512, RSASignaturePadding.Pss,   SignedXml.XmlDsigSHA512Url)
        ];

        internal static Boolean IsRsa(String uri) => RsaMappings.Any(m => m.Uri == uri);

        /// <summary>Pure Ed25519 over canonical SignedInfo, RFC 9231.</summary>
        public const String Ed25519 = "http://www.w3.org/2021/04/xmldsig-more#eddsa-ed25519";
        /// <summary>Pure Ed448 over canonical SignedInfo, RFC 9231.</summary>
        public const String Ed448 = "http://www.w3.org/2021/04/xmldsig-more#eddsa-ed448";

        internal static String GetUri(DCCEdDsaAlgorithm algorithm) => algorithm switch
        {
            DCCEdDsaAlgorithm.Ed25519 => Ed25519,
            DCCEdDsaAlgorithm.Ed448   => Ed448,
            _                         => throw new ArgumentOutOfRangeException(nameof(algorithm))
        };

        // Classical ECDSA (IEEE P1363 r||s per W3C XMLDSig 1.1)
        /// <summary>ECDSA-SHA256 (<c>http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256</c>).</summary>
        public const String EcdsaSha256 = W3CMore2001 + "ecdsa-sha256";
        /// <summary>ECDSA-SHA384 (<c>http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384</c>).</summary>
        public const String EcdsaSha384 = W3CMore2001 + "ecdsa-sha384";
        /// <summary>ECDSA-SHA512 (<c>http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512</c>).</summary>
        public const String EcdsaSha512 = W3CMore2001 + "ecdsa-sha512";

        // Pure Post-Quantum ML-DSA (NIST FIPS 204 / draft-eastlake-rfc9231bis-xmlsec-uris)
        /// <summary>ML-DSA-44 (<c>http://www.w3.org/2026/08/xmldsig-more#ml-dsa-44</c>).</summary>
        public const String MLDsa44 = W3CMore2026 + "ml-dsa-44";
        /// <summary>ML-DSA-65 (<c>http://www.w3.org/2026/08/xmldsig-more#ml-dsa-65</c>).</summary>
        public const String MLDsa65 = W3CMore2026 + "ml-dsa-65";
        /// <summary>ML-DSA-87 (<c>http://www.w3.org/2026/08/xmldsig-more#ml-dsa-87</c>).</summary>
        public const String MLDsa87 = W3CMore2026 + "ml-dsa-87";

        internal static readonly (SlhDsaAlgorithm Alg, String Uri)[] SlhDsaMappings =
        [
            (SlhDsaAlgorithm.SlhDsaSha2_128s,  W3CMore2026 + "slh-dsa-sha2-128s"),
            (SlhDsaAlgorithm.SlhDsaSha2_128f,  W3CMore2026 + "slh-dsa-sha2-128f"),
            (SlhDsaAlgorithm.SlhDsaSha2_192s,  W3CMore2026 + "slh-dsa-sha2-192s"),
            (SlhDsaAlgorithm.SlhDsaSha2_192f,  W3CMore2026 + "slh-dsa-sha2-192f"),
            (SlhDsaAlgorithm.SlhDsaSha2_256s,  W3CMore2026 + "slh-dsa-sha2-256s"),
            (SlhDsaAlgorithm.SlhDsaSha2_256f,  W3CMore2026 + "slh-dsa-sha2-256f"),
            (SlhDsaAlgorithm.SlhDsaShake128s,  W3CMore2026 + "slh-dsa-shake-128s"),
            (SlhDsaAlgorithm.SlhDsaShake128f,  W3CMore2026 + "slh-dsa-shake-128f"),
            (SlhDsaAlgorithm.SlhDsaShake192s,  W3CMore2026 + "slh-dsa-shake-192s"),
            (SlhDsaAlgorithm.SlhDsaShake192f,  W3CMore2026 + "slh-dsa-shake-192f"),
            (SlhDsaAlgorithm.SlhDsaShake256s,  W3CMore2026 + "slh-dsa-shake-256s"),
            (SlhDsaAlgorithm.SlhDsaShake256f,  W3CMore2026 + "slh-dsa-shake-256f")
        ];

        internal static readonly (CompositeMLDsaAlgorithm Alg, String Uri)[] CompositeMappings =
        [
            (CompositeMLDsaAlgorithm.MLDsa44WithRSA2048Pss,           W3CMore2026 + "mldsa44-rsa2048-pss-sha256"),
            (CompositeMLDsaAlgorithm.MLDsa44WithRSA2048Pkcs15,        W3CMore2026 + "mldsa44-rsa2048-pkcs15-sha256"),
            (CompositeMLDsaAlgorithm.MLDsa44WithEd25519,              W3CMore2026 + "mldsa44-ed25519-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa44WithECDsaP256,            W3CMore2026 + "mldsa44-ecdsa-p256-sha256"),
            (CompositeMLDsaAlgorithm.MLDsa65WithRSA3072Pss,           W3CMore2026 + "mldsa65-rsa3072-pss-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithRSA3072Pkcs15,        W3CMore2026 + "mldsa65-rsa3072-pkcs15-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithRSA4096Pss,           W3CMore2026 + "mldsa65-rsa4096-pss-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithRSA4096Pkcs15,        W3CMore2026 + "mldsa65-rsa4096-pkcs15-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithECDsaP256,            W3CMore2026 + "mldsa65-ecdsa-p256-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithECDsaP384,            W3CMore2026 + "mldsa65-ecdsa-p384-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithECDsaBrainpoolP256r1, W3CMore2026 + "mldsa65-ecdsa-brainpoolp256r1-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa65WithEd25519,              W3CMore2026 + "mldsa65-ed25519-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa87WithECDsaP384,            W3CMore2026 + "mldsa87-ecdsa-p384-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa87WithECDsaBrainpoolP384r1, W3CMore2026 + "mldsa87-ecdsa-brainpoolp384r1-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa87WithEd448,                W3CMore2026 + "mldsa87-ed448-shake256"),
            (CompositeMLDsaAlgorithm.MLDsa87WithRSA3072Pss,           W3CMore2026 + "mldsa87-rsa3072-pss-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa87WithRSA4096Pss,           W3CMore2026 + "mldsa87-rsa4096-pss-sha512"),
            (CompositeMLDsaAlgorithm.MLDsa87WithECDsaP521,            W3CMore2026 + "mldsa87-ecdsa-p521-sha512")
        ];

        /// <summary>
        /// Classifies an XMLDSig <c>SignatureMethod</c> URI into its <see cref="DCCSignatureFamily"/>.
        /// </summary>
        public static Boolean TryClassify(String algorithmUri, out DCCSignatureFamily family)
        {
            family = DCCSignatureFamily.Classical;
            if (String.IsNullOrWhiteSpace(algorithmUri))
                return false;

            var u = algorithmUri.Trim();
            if (IsRsa(u) || u is Ed25519 or Ed448 or EcdsaSha256 or EcdsaSha384 or EcdsaSha512)
            {
                family = DCCSignatureFamily.Classical;
                return true;
            }

            if (u is MLDsa44 or MLDsa65 or MLDsa87 || DCCHashMLDsaKey.IsSignatureUri(u) ||
                DCCHashSlhDsaKey.IsSignatureUri(u) || SlhDsaMappings.Any(m => String.Equals(m.Uri, u, StringComparison.Ordinal)))
            {
                family = DCCSignatureFamily.PostQuantum;
                return true;
            }

            if (CompositeMappings.Any(m => String.Equals(m.Uri, u, StringComparison.Ordinal)))
            {
                family = DCCSignatureFamily.HybridComposite;
                return true;
            }

            return false;
        }

        internal static String GetUri(MLDsaAlgorithm alg)
        {
            if (alg == MLDsaAlgorithm.MLDsa44) return MLDsa44;
            if (alg == MLDsaAlgorithm.MLDsa65) return MLDsa65;
            if (alg == MLDsaAlgorithm.MLDsa87) return MLDsa87;
            throw new NotSupportedException($"Unsupported MLDsaAlgorithm '{alg.Name}'.");
        }

        internal static String GetUri(SlhDsaAlgorithm alg)
        {
            foreach (var (a, uri) in SlhDsaMappings)
            {
                if (a == alg) return uri;
            }
            throw new NotSupportedException($"Unsupported SlhDsaAlgorithm '{alg.Name}'.");
        }

        internal static String GetUri(CompositeMLDsaAlgorithm alg)
        {
            foreach (var (a, uri) in CompositeMappings)
            {
                if (a == alg) return uri;
            }
            throw new NotSupportedException($"Unsupported CompositeMLDsaAlgorithm '{alg.Name}'.");
        }
    }

    /// <summary>
    /// Provides W3C Enveloped XML Digital Signature (<c>http://www.w3.org/2000/09/xmldsig#</c>, Exclusive C14N)
    /// creation, multi-signature co-signing, and verification for PTB Digital Calibration Certificates (DCC v3.4.0) across:
    /// <list type="bullet">
    ///   <item><description><b>Classical:</b> RSA (PKCS#1 v1.5 and PSS with SHA-256/384/512), Ed25519, Ed448 and ECDSA (<c>ECDSA-SHA256/384/512</c>, NIST &amp; BSI Brainpool curves)</description></item>
    ///   <item><description><b>Post-Quantum (PQC):</b> NIST FIPS 204 <see cref="MLDsa"/> (<c>ML-DSA-44/65/87</c>) and <see cref="DCCHashMLDsaKey"/>, NIST FIPS 205 <see cref="SlhDsa"/> and <see cref="DCCHashSlhDsaKey"/></description></item>
    ///   <item><description><b>Atomic Hybrid:</b> IETF LAMPS <see cref="CompositeMLDsa"/> (e.g. <c>MLDsa65WithECDsaP256</c>, <c>MLDsa65WithRSA3072Pss</c>)</description></item>
    ///   <item><description><b>Dual Parallel Hybrid / Co-Signing:</b> Combining independent Classical and PQC <c>&lt;ds:Signature&gt;</c> blocks via W3C XPath Filter 2.0</description></item>
    /// </list>
    /// </summary>
    public static class DCCXmlSignature
    {
        private const String XmlDSigNs       = DCCSchema.XmlDSigNamespaceUri;
        private const String XmlDSig11Ns     = "http://www.w3.org/2009/xmldsig11#";
        private const String XPathFilter2Ns  = "http://www.w3.org/2002/06/xmldsig-filter2";
        private const String EnvelopedUri    = SignedXml.XmlDsigEnvelopedSignatureTransformUrl;
        private const String ExcC14NUri      = SignedXml.XmlDsigExcC14NTransformUrl;
        private const String Sha256DigestUri = SignedXml.XmlDsigSHA256Url;
        private const String Sha384DigestUri = SignedXml.XmlDsigSHA384Url;
        private const String Sha512DigestUri = SignedXml.XmlDsigSHA512Url;

        #region Signing Overloads (X509, RSA, ECDsa, MLDsa, SlhDsa, CompositeMLDsa, Hybrid Dual, Co-Signing)

        /// <summary>
        /// Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using any supported <see cref="X509Certificate2"/>
        /// (RSA, ECDSA, ML-DSA, SLH-DSA, or CompositeMLDsa).
        /// </summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             X509Certificate2          certificateWithPrivateKey,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromCertificate(certificateWithPrivateKey, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using an <see cref="RSA"/> private key.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             RSA                       signingKey,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromRSA(signingKey, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC with RSA PKCS#1 v1.5 or fixed-parameter RSA-PSS and SHA-256, SHA-384 or SHA-512.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             RSA                       signingKey,
                                             HashAlgorithmName         hashAlgorithm,
                                             RSASignaturePadding       padding,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromRSA(signingKey, hashAlgorithm, padding, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC with pure Ed25519 or Ed448.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             DCCEdDsaKey               signingKey,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromEdDsa(signingKey, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using an <see cref="ECDsa"/> private key (IEEE P1363 format per W3C XMLDSig 1.1).</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             ECDsa                     signingKey,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromECDsa(signingKey, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using a Post-Quantum NIST FIPS 204 <see cref="MLDsa"/> private key.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             MLDsa                     signingKey,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromMLDsa(signingKey, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using a Post-Quantum NIST FIPS 205 <see cref="SlhDsa"/> private key.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             SlhDsa                    signingKey,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromSlhDsa(signingKey, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC with HashML-DSA using the NIST OID as a URN.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             DCCHashMLDsaKey          signingKey,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromHashMLDsa(signingKey, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC with HashSLH-DSA using the RFC 9909 OID as a URN.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             DCCHashSlhDsaKey          signingKey,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromHashSlhDsa(signingKey, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using an Atomic Hybrid IETF <see cref="CompositeMLDsa"/> private key.</summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             CompositeMLDsa            signingKey,
                                             X509Certificate2?         certificate       = null,
                                             String?                   signatureId       = null,
                                             Boolean                   allowCoSignatures = false)
        {
            using var cred = DCCSigningCredential.FromCompositeMLDsa(signingKey, certificate, signatureId);
            return SignToXmlString(dccDocument, cred, allowCoSignatures);
        }

        /// <summary>
        /// Signs a DCC <see cref="System.Xml.Linq.XDocument"/> using the given <see cref="DCCSigningCredential"/>.
        /// </summary>
        public static String SignToXmlString(System.Xml.Linq.XDocument dccDocument,
                                             DCCSigningCredential      credential,
                                             Boolean                   allowCoSignatures = false)
        {
            ArgumentNullException.ThrowIfNull(dccDocument);
            ArgumentNullException.ThrowIfNull(credential);

            if (dccDocument.Root is null || dccDocument.Root.Name != DCCSchema.RootElementName)
                throw new ArgumentException($"Expected root element '{DCCSchema.RootElementName}'.", nameof(dccDocument));

            var rawXml = dccDocument.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
            return AppendSignatureInternal(rawXml, credential, useMultiSignatureFilter: allowCoSignatures);
        }

        /// <summary>
        /// Appends an additional co-signature (<c>&lt;ds:Signature&gt;</c>) to an already-signed (or unsigned) DCC XML string
        /// using W3C XPath Filter 2.0 (<c>subtract /*/ds:Signature</c>) so co-signatures do not invalidate one another.
        /// </summary>
        /// <remarks>
        /// Any prior signatures on <paramref name="existingDccXml"/> must also have been created with <c>allowCoSignatures: true</c>
        /// (or via <see cref="AppendSignatureToXmlString"/> / <see cref="SignHybridDualToXmlString"/>).
        /// </remarks>
        public static String AppendSignatureToXmlString(String               existingDccXml,
                                                        DCCSigningCredential credential)
        {
            ArgumentNullException.ThrowIfNull(existingDccXml);
            ArgumentNullException.ThrowIfNull(credential);

            return AppendSignatureInternal(existingDccXml, credential, useMultiSignatureFilter: true);
        }

        /// <summary>
        /// Dual-Hybrid signing: attaches both a <b>Classical</b> signature (e.g. ECDSA-P256 or RSA-SHA256) and a
        /// <b>Post-Quantum</b> signature (e.g. ML-DSA-65) as parallel <c>&lt;ds:Signature&gt;</c> elements on the same DCC.
        /// Legacy XMLDSig verifiers can inspect the classical signature while quantum-aware verifiers enforce both via
        /// <see cref="DCCSignaturePolicy.RequireHybrid"/>.
        /// </summary>
        public static String SignHybridDualToXmlString(System.Xml.Linq.XDocument dccDocument,
                                                       DCCSigningCredential      classicalCredential,
                                                       DCCSigningCredential      postQuantumCredential)
        {
            ArgumentNullException.ThrowIfNull(dccDocument);
            ArgumentNullException.ThrowIfNull(classicalCredential);
            ArgumentNullException.ThrowIfNull(postQuantumCredential);

            var step1 = SignToXmlString(dccDocument, classicalCredential, allowCoSignatures: true);
            return AppendSignatureToXmlString(step1, postQuantumCredential);
        }

        #endregion

        #region Verification Overloads

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string against their embedded
        /// <c>&lt;ds:KeyInfo&gt;</c> certificates or public keys, enforcing the given <paramref name="policy"/> and optional offline XSD validation.
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequireAllPresentValid)
            => Verify(signedXmlText, (IEnumerable<DCCVerificationKey>?) null, validateSchema, policy);

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string against an explicit
        /// <paramref name="trustedKey"/> (or embedded keys when <c>null</c>), enforcing the given <paramref name="policy"/> and optional offline XSD validation.
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String              signedXmlText,
                                                            DCCVerificationKey? trustedKey,
                                                            Boolean             validateSchema = true,
                                                            DCCSignaturePolicy  policy         = DCCSignaturePolicy.RequireAllPresentValid)
            => Verify(signedXmlText, trustedKey is not null ? [trustedKey] : null, validateSchema, policy);

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string using a trusted classical <see cref="AsymmetricAlgorithm"/> (<see cref="RSA"/> or <see cref="ECDsa"/>).
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String               signedXmlText,
                                                            AsymmetricAlgorithm? trustedAlgorithm,
                                                            Boolean              validateSchema = true,
                                                            DCCSignaturePolicy   policy         = DCCSignaturePolicy.RequireAllPresentValid)
        {
            using var vk = trustedAlgorithm switch
            {
                RSA rsa     => DCCVerificationKey.FromRSA(rsa),
                ECDsa ecdsa => DCCVerificationKey.FromECDsa(ecdsa),
                null        => null,
                _           => throw new NotSupportedException($"Unsupported AsymmetricAlgorithm '{trustedAlgorithm.GetType().Name}'.")
            };

            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>Verifies a signed DCC using a trusted Ed25519 or Ed448 public key.</summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            DCCEdDsaKey        trustedEdDsaKey,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequireAllPresentValid)
        {
            using var vk = DCCVerificationKey.FromEdDsa(trustedEdDsaKey);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string using a trusted Post-Quantum <see cref="MLDsa"/> public key.
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            MLDsa              trustedMLDsaKey,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequirePostQuantum)
        {
            ArgumentNullException.ThrowIfNull(trustedMLDsaKey);
            using var vk = DCCVerificationKey.FromMLDsa(trustedMLDsaKey);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string using a trusted Post-Quantum <see cref="SlhDsa"/> public key.
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            SlhDsa             trustedSlhDsaKey,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequirePostQuantum)
        {
            ArgumentNullException.ThrowIfNull(trustedSlhDsaKey);
            using var vk = DCCVerificationKey.FromSlhDsa(trustedSlhDsaKey);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>Verifies a DCC with a trusted HashML-DSA public key.</summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            DCCHashMLDsaKey   trustedHashMLDsaKey,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequirePostQuantum)
        {
            using var vk = DCCVerificationKey.FromHashMLDsa(trustedHashMLDsaKey);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>Verifies a DCC with a trusted HashSLH-DSA public key.</summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            DCCHashSlhDsaKey   trustedHashSlhDsaKey,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequirePostQuantum)
        {
            using var vk = DCCVerificationKey.FromHashSlhDsa(trustedHashSlhDsaKey);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string using a trusted Atomic Hybrid <see cref="CompositeMLDsa"/> public key.
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            CompositeMLDsa     trustedCompositeKey,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequireHybrid)
        {
            ArgumentNullException.ThrowIfNull(trustedCompositeKey);
            using var vk = DCCVerificationKey.FromCompositeMLDsa(trustedCompositeKey);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC using a trusted <see cref="X509Certificate2"/>
        /// (supporting RSA, ECDSA, ML-DSA, SLH-DSA, and CompositeMLDsa certificates).
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String             signedXmlText,
                                                            X509Certificate2   trustedCertificate,
                                                            Boolean            validateSchema = true,
                                                            DCCSignaturePolicy policy         = DCCSignaturePolicy.RequireAllPresentValid)
        {
            ArgumentNullException.ThrowIfNull(trustedCertificate);
            using var vk = DCCVerificationKey.FromCertificate(trustedCertificate);
            return Verify(signedXmlText, vk, validateSchema, policy);
        }

        /// <summary>
        /// Verifies all <c>&lt;ds:Signature&gt;</c> elements on a signed DCC XML string against a set of trusted verification keys
        /// (e.g. a Classical + PQC key pair for Dual-Hybrid verification), or against embedded <c>&lt;ds:KeyInfo&gt;</c> keys when <paramref name="trustedKeys"/> is <c>null</c>.
        /// </summary>
        public static DCCSignatureVerificationResult Verify(String                           signedXmlText,
                                                            IEnumerable<DCCVerificationKey>? trustedKeys,
                                                            Boolean                          validateSchema = true,
                                                            DCCSignaturePolicy               policy         = DCCSignaturePolicy.RequireAllPresentValid)
            => Verify(signedXmlText, trustedKeys, validateSchema, false, policy);

        /// <summary>Verify XMLDSig and optionally run the full profile. Schematron implies XSD.
        /// Only a null key list permits embedded-key verification.</summary>
        public static DCCSignatureVerificationResult Verify(String                           signedXmlText,
                                                            IEnumerable<DCCVerificationKey>? trustedKeys,
                                                            Boolean                          validateSchema,
                                                            Boolean                          validateSchematron,
                                                            DCCSignaturePolicy               policy = DCCSignaturePolicy.RequireAllPresentValid,
                                                            DCCResourceLimits? limits = null)
            => VerifyCore(signedXmlText, trustedKeys, validateSchema, policy,
                          new(CompositeMLDsa.ImportSubjectPublicKeyInfo,
                              SlhDsa.ImportSubjectPublicKeyInfo,
                              DCCHashSlhDsaKey.ImportSubjectPublicKeyInfo,
                              DCCHashMLDsaKey.ImportSubjectPublicKeyInfo,
                              EdDsaImporter), validateSchematron, limits);

        // DCC.Portable registers this importer on first use, just as for mCBOR-DCC.
        internal static Func<ReadOnlyMemory<Byte>, DCCEdDsaKey>? EdDsaImporter { get; set; }

        internal readonly record struct EmbeddedKeyImporters(
            Func<Byte[], CompositeMLDsa>                  Composite,
            Func<Byte[], SlhDsa>                          SlhDsa,
            Func<ReadOnlyMemory<Byte>, DCCHashSlhDsaKey> HashSlhDsa,
            Func<ReadOnlyMemory<Byte>, DCCHashMLDsaKey>  HashMLDsa,
            Func<ReadOnlyMemory<Byte>, DCCEdDsaKey>?     EdDsa);

        internal static DCCSignatureVerificationResult VerifyCore(String                           signedXmlText,
                                                                  IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                  Boolean                          validateSchema,
                                                                  DCCSignaturePolicy               policy,
                                                                  EmbeddedKeyImporters             importers,
                                                                  Boolean                          validateSchematron = false,
                                                                  DCCResourceLimits? limits = null)
        {
            try
            {
                return VerifyBounded(signedXmlText, trustedKeys, validateSchema, policy, importers, validateSchematron,
                                     limits ?? DCCResourceLimits.Default);
            }
            catch (DCCLimitException ex)
            {
                return new DCCSignatureVerificationResult([], [], [ex.Message]) { Checks = new(LimitCode: ex.Code) };
            }
        }

        private static DCCSignatureVerificationResult VerifyBounded(String                           signedXmlText,
                                                                    IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                    Boolean                          validateSchema,
                                                                    DCCSignaturePolicy               policy,
                                                                    EmbeddedKeyImporters             importers,
                                                                    Boolean                          validateSchematron,
                                                                    DCCResourceLimits limits)
        {
            ArgumentNullException.ThrowIfNull(signedXmlText);

            var errors      = new List<String>();
            var subjects    = new List<String>();
            var sigInfos    = new List<DCCSingleSignatureInfo>();
            var remaining = limits.KeyBudget();
            var trustedList = trustedKeys?.Take(remaining + 1).ToArray();

            XmlDocument xmlDoc;
            try
            {
                xmlDoc = LoadSecureXmlDocument(signedXmlText, limits);
            }
            catch (XmlException ex)
            {
                return new DCCSignatureVerificationResult([], [], [$"Invalid XML: {ex.Message}"]);
            }

            DCCValidationResult? validation = null;
            if (validateSchema || validateSchematron)
            {
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(signedXmlText));
                validation = DCCSchema.Validate(ms);
            }

            if (xmlDoc.DocumentElement is null)
                return new DCCSignatureVerificationResult([], [], ["The XML document has no root element."]);

            var nsMgr = CreateNamespaceManager(xmlDoc);
            var sigNodes = xmlDoc.DocumentElement.SelectNodes("ds:Signature", nsMgr);
            for (var i = 0; sigNodes is not null && i < sigNodes.Count; i++)
            {
                if (sigNodes[i] is not XmlElement sigEl)
                    continue;

                var info = VerifySingleSignature(signedXmlText, sigEl, i, trustedList, nsMgr, importers, ref remaining);
                sigInfos.Add(info);

                if (!String.IsNullOrWhiteSpace(info.SignerSubject))
                    subjects.Add(info.SignerSubject);

                if (!info.IsValid && info.Error is not null)
                    errors.Add(info.Error);
            }

            var checks = DCCChecks.Evaluate(sigInfos.Select(s => (s.Integrity, s.Family)),
                                            trustedList is not null, policy, errors, validation,
                                            validateSchematron ? () => DCCSchematron.Validate(signedXmlText) : null);
            return new DCCSignatureVerificationResult(sigInfos, subjects, errors) { Checks = checks };
        }

        #endregion

        #region Core W3C Exclusive-C14N XMLDSig Implementation

        private static String AppendSignatureInternal(String               rawXmlText,
                                                      DCCSigningCredential credential,
                                                      Boolean              useMultiSignatureFilter)
        {
            var (sigAlgUri, digestAlgUri) = ResolveSigningAlgorithms(credential);

            // 1. Compute canonical digest of the document with signature node(s) stripped
            var docForDigest = LoadSecureXmlDocument(rawXmlText);
            if (docForDigest.DocumentElement is null)
                throw new ArgumentException("The XML document does not have a root element.", nameof(rawXmlText));

            var current = docForDigest.DocumentElement.SelectNodes("ds:Signature", CreateNamespaceManager(docForDigest));
            DCCResourceLimits.Default.Signatures((current?.Count ?? 0) + 1);
            if (useMultiSignatureFilter)
                RemoveAllRootSignatures(docForDigest);

            var canonicalDocBytes = CanonicalizeDocumentExclusiveC14N(docForDigest);
            var digestBytes       = ComputeHash(digestAlgUri, canonicalDocBytes);
            var digestBase64      = Convert.ToBase64String(digestBytes);

            // 2. Build <ds:Signature> with <ds:SignedInfo>, placeholder <ds:SignatureValue>, and <ds:KeyInfo>
            var targetDoc = LoadSecureXmlDocument(rawXmlText);
            var sigEl     = BuildSignatureElement(targetDoc, credential, sigAlgUri, digestAlgUri, digestBase64, useMultiSignatureFilter);
            targetDoc.DocumentElement!.AppendChild(sigEl);

            // 3. Canonicalize <ds:SignedInfo> in-place using Exclusive C14N and compute signature bytes
            var nsMgr        = CreateNamespaceManager(targetDoc);
            var signedInfoEl = (XmlElement) sigEl.SelectSingleNode("ds:SignedInfo", nsMgr)!;
            var sigValueEl   = (XmlElement) sigEl.SelectSingleNode("ds:SignatureValue", nsMgr)!;

            var canonicalSignedInfo = CanonicalizeElementExclusiveC14N(signedInfoEl);
            var signatureBytes      = ComputeRawSignature(credential, sigAlgUri, canonicalSignedInfo);
            sigValueEl.InnerText    = Convert.ToBase64String(signatureBytes);

            var output = SerializeExactUtf8(targetDoc);
            DCCResourceLimits.Default.CheckXml(output);
            return output;
        }

        private static DCCSingleSignatureInfo VerifySingleSignature(String               fullSignedXmlText,
                                                                    XmlElement           sigEl,
                                                                    Int32                sigIndex,
                                                                    DCCVerificationKey[]? trustedKeys,
                                                                    XmlNamespaceManager  nsMgr,
                                                                    EmbeddedKeyImporters importers, ref Int32 remaining)
        {
            var sigId     = sigEl.GetAttribute("Id");
            if (String.IsNullOrWhiteSpace(sigId)) sigId = null;

            var signedInfoEl = sigEl.SelectSingleNode("ds:SignedInfo", nsMgr) as XmlElement;
            var sigMethodEl  = signedInfoEl?.SelectSingleNode("ds:SignatureMethod", nsMgr) as XmlElement;
            var sigAlgUri    = sigMethodEl?.GetAttribute("Algorithm") ?? String.Empty;
            var c14nMethod   = (signedInfoEl?.SelectSingleNode("ds:CanonicalizationMethod", nsMgr) as XmlElement)?.GetAttribute("Algorithm") ?? String.Empty;
            var sigValText   = (sigEl.SelectSingleNode("ds:SignatureValue", nsMgr) as XmlElement)?.InnerText;

            if (!DCCSignatureAlgorithms.TryClassify(sigAlgUri, out var family))
            {
                return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, DCCSignatureFamily.Classical, false, null,
                    $"Signature #{sigIndex + 1}: unsupported or unrecognized SignatureMethod '{sigAlgUri}'.");
            }

            if (signedInfoEl is null || String.IsNullOrWhiteSpace(sigValText))
            {
                return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, null,
                    $"Signature #{sigIndex + 1}: missing SignedInfo or SignatureValue.");
            }

            if ((DCCSignatureAlgorithms.IsRsa(sigAlgUri) || sigAlgUri is DCCSignatureAlgorithms.Ed25519 or DCCSignatureAlgorithms.Ed448) &&
                (sigMethodEl!.SelectSingleNode("*") is not null || !String.IsNullOrWhiteSpace(sigMethodEl.InnerText)))
            {
                return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, null,
                    $"Signature #{sigIndex + 1}: fixed SignatureMethod '{sigAlgUri}' does not accept parameters.");
            }

            if (c14nMethod is not (SignedXml.XmlDsigExcC14NTransformUrl or SignedXml.XmlDsigExcC14NWithCommentsTransformUrl or SignedXml.XmlDsigC14NTransformUrl or SignedXml.XmlDsigC14NWithCommentsTransformUrl))
            {
                return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, null,
                    $"Signature #{sigIndex + 1}: unsupported CanonicalizationMethod '{c14nMethod}'.");
            }

            // Extract optional embedded X.509 certificate subject for reporting
            var embeddedCert  = TryExtractEmbeddedCertificate(sigEl, nsMgr);
            var signerSubject = embeddedCert?.Subject;

            using (embeddedCert)
            {
                // 1. Verify <ds:Reference> digest over the document
                var refNodes = signedInfoEl.SelectNodes("ds:Reference", nsMgr);
                if (refNodes is null || refNodes.Count != 1 || refNodes[0] is not XmlElement refEl)
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: expected exactly one whole-document <ds:Reference URI=\"\">.");
                }

                var refUri = refEl.GetAttribute("URI");
                if (!String.IsNullOrEmpty(refUri))
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: only whole-document enveloped references (URI=\"\") are allowed, found '{refUri}'.");
                }

                var digestAlgUri    = (refEl.SelectSingleNode("ds:DigestMethod", nsMgr) as XmlElement)?.GetAttribute("Algorithm") ?? String.Empty;
                var expectedDigText = (refEl.SelectSingleNode("ds:DigestValue", nsMgr) as XmlElement)?.InnerText;
                if (String.IsNullOrWhiteSpace(expectedDigText))
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: missing DigestValue.");
                }

                Byte[] expectedDigest;
                Byte[] signatureBytes;
                try
                {
                    expectedDigest = Convert.FromBase64String(expectedDigText.Trim());
                    signatureBytes = Convert.FromBase64String(sigValText.Trim());
                }
                catch (FormatException)
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: invalid Base64 in DigestValue or SignatureValue.");
                }

                if (!TryComputeTransformedDocumentDigest(fullSignedXmlText, sigIndex, refEl, digestAlgUri, nsMgr, out var actualDigest, out var transformErr))
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: {transformErr}");
                }

                if (!CryptographicOperations.FixedTimeEquals(expectedDigest, actualDigest))
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: document digest mismatch (the signed DCC content was modified).");
                }

                // 2. Canonicalize <ds:SignedInfo> and verify cryptographic signature
                var canonicalSignedInfo = CanonicalizeElement(signedInfoEl, c14nMethod);

                Boolean sigOk;
                Int32? trustedKeyIndex = null;
                try
                {
                    if (trustedKeys is not null)
                    {
                        var attempted = false;
                        for (var i = 0; i < trustedKeys.Length; i++)
                        {
                            DCCResourceLimits.Attempt(ref remaining);
                            var valid = VerifyRawSignatureWithKey(trustedKeys[i], sigAlgUri, canonicalSignedInfo, signatureBytes);
                            attempted |= valid.HasValue;
                            if (valid != true) continue;
                            trustedKeyIndex = i;
                            break;
                        }
                        if (!attempted)
                            return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                                $"Signature #{sigIndex + 1}: no compatible trusted key.") { Unavailable = true };
                        sigOk = trustedKeyIndex.HasValue;
                    }
                    else if (embeddedCert is not null)
                    {
                        DCCResourceLimits.Attempt(ref remaining);
                        using var certVk = DCCVerificationKey.FromCertificate(embeddedCert);
                        sigOk = VerifyRawSignatureWithKey(certVk, sigAlgUri, canonicalSignedInfo, signatureBytes) == true;
                    }
                    else if (TryExtractEmbeddedRawPublicKey(sigEl, sigAlgUri, nsMgr, importers, out var embeddedVk))
                    {
                        using (embeddedVk)
                        {
                            DCCResourceLimits.Attempt(ref remaining);
                            sigOk = VerifyRawSignatureWithKey(embeddedVk, sigAlgUri, canonicalSignedInfo, signatureBytes) == true;
                        }
                    }
                    else
                    {
                        return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                            $"Signature #{sigIndex + 1}: no trusted verification key was supplied and no usable public key was found in <ds:KeyInfo>.") { Unavailable = true };
                    }
                }
                catch (CryptographicException ex)
                {
                    return new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: cryptographic error: {ex.Message}");
                }

                return sigOk
                    ? new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, true, signerSubject, null) { TrustedKeyIndex = trustedKeyIndex }
                    : new DCCSingleSignatureInfo(sigIndex, sigId, sigAlgUri, family, false, signerSubject,
                        $"Signature #{sigIndex + 1}: cryptographic signature verification failed.");
            }
        }

        private static Boolean TryComputeTransformedDocumentDigest(String                      fullSignedXmlText,
                                                                   Int32                       currentSigIndex,
                                                                   XmlElement                  refEl,
                                                                   String                      digestAlgUri,
                                                                   XmlNamespaceManager         nsMgr,
                                                                   out Byte[]                  digest,
                                                                   out String?                 error)
        {
            digest = [];
            error  = null;

            var copyDoc   = LoadSecureXmlDocument(fullSignedXmlText);
            var copyNsMgr = CreateNamespaceManager(copyDoc);
            var rootSigs  = copyDoc.DocumentElement?.SelectNodes("ds:Signature", copyNsMgr);

            var transformsEl = refEl.SelectSingleNode("ds:Transforms", nsMgr) as XmlElement;
            var transformEls = transformsEl?.SelectNodes("ds:Transform", nsMgr);
            if (transformEls is null || transformEls.Count == 0)
            {
                error = "Missing <ds:Transforms> on enveloped signature reference.";
                return false;
            }

            var c14nUri          = ExcC14NUri;
            var strippedTarget   = false;

            foreach (XmlNode tNode in transformEls)
            {
                if (tNode is not XmlElement tEl)
                    continue;

                var alg = tEl.GetAttribute("Algorithm");
                if (alg == EnvelopedUri)
                {
                    if (!strippedTarget && rootSigs is not null && currentSigIndex < rootSigs.Count && rootSigs[currentSigIndex] is { } thisSig)
                    {
                        thisSig.ParentNode?.RemoveChild(thisSig);
                        strippedTarget = true;
                    }
                }
                else if (alg == XPathFilter2Ns)
                {
                    // Standard W3C XPath Filter 2.0 subtract /*/ds:Signature for multi-signature / dual-hybrid exclusion
                    var xpathEl = tEl.SelectSingleNode("xf2:XPath", nsMgr) as XmlElement;
                    var filter  = xpathEl?.GetAttribute("Filter");
                    var expr    = xpathEl?.InnerText.Trim();
                    if (filter == "subtract" && expr is "/*/ds:Signature" or "/dcc:digitalCalibrationCertificate/ds:Signature")
                    {
                        RemoveAllRootSignatures(copyDoc);
                        strippedTarget = true;
                    }
                    else
                    {
                        error = $"Unsupported XPath Filter 2.0 expression '{filter}: {expr}'.";
                        return false;
                    }
                }
                else if (alg is SignedXml.XmlDsigExcC14NTransformUrl or SignedXml.XmlDsigExcC14NWithCommentsTransformUrl or SignedXml.XmlDsigC14NTransformUrl or SignedXml.XmlDsigC14NWithCommentsTransformUrl)
                {
                    c14nUri = alg;
                }
                else
                {
                    error = $"Unsupported Reference Transform '{alg}'.";
                    return false;
                }
            }

            if (!strippedTarget)
            {
                error = "Enveloped signature reference did not exclude the signature element.";
                return false;
            }

            var canonicalBytes = CanonicalizeDocument(copyDoc, c14nUri);
            try
            {
                digest = ComputeHash(digestAlgUri, canonicalBytes);
                return true;
            }
            catch (NotSupportedException ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static XmlElement BuildSignatureElement(XmlDocument          doc,
                                                        DCCSigningCredential credential,
                                                        String               sigAlgUri,
                                                        String               digestAlgUri,
                                                        String               digestBase64,
                                                        Boolean              useMultiSignatureFilter)
        {
            var sigEl = doc.CreateElement("Signature", XmlDSigNs);
            if (!String.IsNullOrWhiteSpace(credential.SignatureId))
                sigEl.SetAttribute("Id", credential.SignatureId.Trim());

            var signedInfoEl = doc.CreateElement("SignedInfo", XmlDSigNs);

            var c14nEl = doc.CreateElement("CanonicalizationMethod", XmlDSigNs);
            c14nEl.SetAttribute("Algorithm", ExcC14NUri);
            signedInfoEl.AppendChild(c14nEl);

            var sigMethodEl = doc.CreateElement("SignatureMethod", XmlDSigNs);
            sigMethodEl.SetAttribute("Algorithm", sigAlgUri);
            signedInfoEl.AppendChild(sigMethodEl);

            var refEl = doc.CreateElement("Reference", XmlDSigNs);
            refEl.SetAttribute("URI", "");

            var transformsEl = doc.CreateElement("Transforms", XmlDSigNs);

            if (useMultiSignatureFilter)
            {
                var xfEl = doc.CreateElement("Transform", XmlDSigNs);
                xfEl.SetAttribute("Algorithm", XPathFilter2Ns);
                var xpEl      = doc.CreateElement("dsig-xpath", "XPath", XPathFilter2Ns);
                var xmlnsAttr = doc.CreateAttribute("xmlns", "ds", "http://www.w3.org/2000/xmlns/");
                xmlnsAttr.Value = XmlDSigNs;
                xpEl.SetAttributeNode(xmlnsAttr);
                xpEl.SetAttribute("Filter", "subtract");
                xpEl.InnerText = "/*/ds:Signature";
                xfEl.AppendChild(xpEl);
                transformsEl.AppendChild(xfEl);
            }
            else
            {
                var envEl = doc.CreateElement("Transform", XmlDSigNs);
                envEl.SetAttribute("Algorithm", EnvelopedUri);
                transformsEl.AppendChild(envEl);
            }

            var excEl = doc.CreateElement("Transform", XmlDSigNs);
            excEl.SetAttribute("Algorithm", ExcC14NUri);
            transformsEl.AppendChild(excEl);

            refEl.AppendChild(transformsEl);

            var digestMethodEl = doc.CreateElement("DigestMethod", XmlDSigNs);
            digestMethodEl.SetAttribute("Algorithm", digestAlgUri);
            refEl.AppendChild(digestMethodEl);

            var digestValEl = doc.CreateElement("DigestValue", XmlDSigNs);
            digestValEl.InnerText = digestBase64;
            refEl.AppendChild(digestValEl);

            signedInfoEl.AppendChild(refEl);
            sigEl.AppendChild(signedInfoEl);

            var sigValEl = doc.CreateElement("SignatureValue", XmlDSigNs);
            sigEl.AppendChild(sigValEl);

            var keyInfoEl = BuildKeyInfoElement(doc, credential);
            sigEl.AppendChild(keyInfoEl);

            return sigEl;
        }

        private static XmlElement BuildKeyInfoElement(XmlDocument doc, DCCSigningCredential credential)
        {
            var keyInfoEl = doc.CreateElement("KeyInfo", XmlDSigNs);

            if (credential.Certificate is not null)
            {
                var x509DataEl = doc.CreateElement("X509Data", XmlDSigNs);
                var x509CertEl = doc.CreateElement("X509Certificate", XmlDSigNs);
                x509CertEl.InnerText = Convert.ToBase64String(credential.Certificate.RawData);
                x509DataEl.AppendChild(x509CertEl);
                keyInfoEl.AppendChild(x509DataEl);
                return keyInfoEl;
            }

            if (credential.RsaKey is not null)
            {
                // RSAKeyValue.GetXml() already returns <KeyValue xmlns="http://www.w3.org/2000/09/xmldsig#"><RSAKeyValue>...</RSAKeyValue></KeyValue>
                var rsaKeyVal = new RSAKeyValue(credential.RsaKey);
                var imported  = doc.ImportNode(rsaKeyVal.GetXml(), deep: true);
                keyInfoEl.AppendChild(imported);
                return keyInfoEl;
            }

            // W3C XMLDSig 1.1 <dsig11:DEREncodedKeyValue> carrying RFC 5280 / RFC 9881 SubjectPublicKeyInfo (SPKI) DER
            Byte[] spkiBytes = credential switch
            {
                { EdDsaKey:     not null } => credential.EdDsaKey.ExportSubjectPublicKeyInfo(),
                { EcdsaKey:     not null } => credential.EcdsaKey.ExportSubjectPublicKeyInfo(),
                { MLDsaKey:     not null } => credential.MLDsaKey.ExportSubjectPublicKeyInfo(),
                { PreHashKey:   not null } => credential.PreHashKey.ExportSubjectPublicKeyInfo(),
                { SlhDsaKey:    not null } => credential.SlhDsaKey.ExportSubjectPublicKeyInfo(),
                { CompositeKey: not null } => credential.CompositeKey.ExportSubjectPublicKeyInfo(),
                _                          => throw new InvalidOperationException("Unsupported signing credential.")
            };

            var derKeyEl = doc.CreateElement("dsig11", "DEREncodedKeyValue", XmlDSig11Ns);
            derKeyEl.InnerText = Convert.ToBase64String(spkiBytes);
            keyInfoEl.AppendChild(derKeyEl);
            return keyInfoEl;
        }

        private static (String SigAlgUri, String DigestAlgUri) ResolveSigningAlgorithms(DCCSigningCredential credential)
        {
            if (credential.RsaKey is not null)
            {
                var method = DCCSignatureAlgorithms.RsaMappings.Single(m =>
                    m.Hash == credential.RsaHashAlgorithm && m.Padding == credential.RsaPadding);
                return (method.Uri, method.Digest);
            }

            if (credential.EdDsaKey is { } ed)
                return (DCCSignatureAlgorithms.GetUri(ed.Algorithm),
                        ed.Algorithm == DCCEdDsaAlgorithm.Ed25519 ? Sha256DigestUri : Sha512DigestUri);

            if (credential.EcdsaKey is { } ec)
            {
                return ec.KeySize switch
                {
                    <= 256 => (DCCSignatureAlgorithms.EcdsaSha256, Sha256DigestUri),
                    <= 384 => (DCCSignatureAlgorithms.EcdsaSha384, Sha384DigestUri),
                    _      => (DCCSignatureAlgorithms.EcdsaSha512, Sha512DigestUri)
                };
            }

            if (credential.MLDsaKey is { } mldsa)
            {
                var digest = mldsa.Algorithm == MLDsaAlgorithm.MLDsa44 ? Sha256DigestUri : Sha512DigestUri;
                return (DCCSignatureAlgorithms.GetUri(mldsa.Algorithm), digest);
            }

            if (credential.PreHashKey is { } preHash)
                return (preHash.SignatureUri, Sha512DigestUri);

            if (credential.SlhDsaKey is { } slh)
                return (DCCSignatureAlgorithms.GetUri(slh.Algorithm), Sha512DigestUri);

            if (credential.CompositeKey is { } comp)
                return (DCCSignatureAlgorithms.GetUri(comp.Algorithm), Sha512DigestUri);

            throw new InvalidOperationException("No private key present in DCCSigningCredential.");
        }

        private static Byte[] ComputeRawSignature(DCCSigningCredential credential, String sigAlgUri, Byte[] canonicalSignedInfo)
        {
            if (credential.RsaKey is { } rsa)
                return rsa.SignData(canonicalSignedInfo, credential.RsaHashAlgorithm, credential.RsaPadding);

            if (credential.EdDsaKey is { } ed)
                return ed.SignData(canonicalSignedInfo);

            if (credential.EcdsaKey is { } ec)
            {
                var hashAlg = GetEcdsaHashAlgorithm(sigAlgUri);
                return ec.SignData(canonicalSignedInfo, hashAlg, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }

            if (credential.MLDsaKey is { } mldsa)
                return mldsa.SignData(canonicalSignedInfo);

            if (credential.PreHashKey is { } preHash)
                return preHash.SignData(canonicalSignedInfo);

            if (credential.SlhDsaKey is { } slh)
                return slh.SignData(canonicalSignedInfo);

            if (credential.CompositeKey is { } comp)
                return comp.SignData(canonicalSignedInfo);

            throw new InvalidOperationException("No private key present in DCCSigningCredential.");
        }

        private static Boolean? VerifyRawSignatureWithKey(DCCVerificationKey key,
                                                         String             sigAlgUri,
                                                         Byte[]             canonicalSignedInfo,
                                                         Byte[]             signatureBytes)
        {
            if (key.RsaKey is { } rsa)
            {
                var method = DCCSignatureAlgorithms.RsaMappings.FirstOrDefault(m => m.Uri == sigAlgUri);
                return method.Uri is null ? null : rsa.VerifyData(canonicalSignedInfo, signatureBytes, method.Hash, method.Padding);
            }

            if (key.EdDsaKey is { } ed)
                return DCCSignatureAlgorithms.GetUri(ed.Algorithm) != sigAlgUri ? null :
                       ed.VerifyData(canonicalSignedInfo, signatureBytes);

            if (sigAlgUri is DCCSignatureAlgorithms.EcdsaSha256 or DCCSignatureAlgorithms.EcdsaSha384 or DCCSignatureAlgorithms.EcdsaSha512)
            {
                if (key.EcdsaKey is null) return null;
                return key.EcdsaKey.VerifyData(canonicalSignedInfo, signatureBytes, GetEcdsaHashAlgorithm(sigAlgUri), DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }

            if (sigAlgUri is DCCSignatureAlgorithms.MLDsa44 or DCCSignatureAlgorithms.MLDsa65 or DCCSignatureAlgorithms.MLDsa87)
            {
                if (key.MLDsaKey is null || DCCSignatureAlgorithms.GetUri(key.MLDsaKey.Algorithm) != sigAlgUri)
                    return null;
                return key.MLDsaKey.VerifyData(canonicalSignedInfo, signatureBytes);
            }

            if (DCCHashMLDsaKey.IsSignatureUri(sigAlgUri) || DCCHashSlhDsaKey.IsSignatureUri(sigAlgUri))
                return key.PreHashKey is not { } preHash || preHash.SignatureUri != sigAlgUri ? null :
                       preHash.VerifyData(canonicalSignedInfo, signatureBytes);

            if (DCCSignatureAlgorithms.SlhDsaMappings.Any(m => m.Uri == sigAlgUri))
            {
                if (key.SlhDsaKey is null || DCCSignatureAlgorithms.GetUri(key.SlhDsaKey.Algorithm) != sigAlgUri)
                    return null;
                return key.SlhDsaKey.VerifyData(canonicalSignedInfo, signatureBytes);
            }

            if (DCCSignatureAlgorithms.CompositeMappings.Any(m => m.Uri == sigAlgUri))
            {
                if (key.CompositeKey is null || DCCSignatureAlgorithms.GetUri(key.CompositeKey.Algorithm) != sigAlgUri)
                    return null;
                return key.CompositeKey.VerifyData(canonicalSignedInfo, signatureBytes);
            }

            return null;
        }

        private static X509Certificate2? TryExtractEmbeddedCertificate(XmlElement sigEl, XmlNamespaceManager nsMgr)
        {
            var certNode = sigEl.SelectSingleNode("ds:KeyInfo/ds:X509Data/ds:X509Certificate", nsMgr) as XmlElement;
            if (certNode is null || String.IsNullOrWhiteSpace(certNode.InnerText))
                return null;

            try
            {
                var rawBytes = Convert.FromBase64String(certNode.InnerText.Trim());
                return X509CertificateLoader.LoadCertificate(rawBytes);
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException)
            {
                return null;
            }
        }

        private static Boolean TryExtractEmbeddedRawPublicKey(XmlElement                                    sigEl,
                                                              String                                        sigAlgUri,
                                                              XmlNamespaceManager                           nsMgr,
                                                              EmbeddedKeyImporters importers,
                                                              [NotNullWhen(true)] out DCCVerificationKey?   verificationKey)
        {
            verificationKey = null;

            // 1. Check <ds:KeyValue><ds:RSAKeyValue>
            if (DCCSignatureAlgorithms.IsRsa(sigAlgUri) &&
                sigEl.SelectSingleNode("ds:KeyInfo/ds:KeyValue", nsMgr) is XmlElement kvEl &&
                kvEl.SelectSingleNode("ds:RSAKeyValue", nsMgr) is not null)
            {
                var rsaKv = new RSAKeyValue();
                try
                {
                    rsaKv.LoadXml(kvEl);
                    verificationKey = DCCVerificationKey.CreateOwned(rsa: rsaKv.Key);
                    return true;
                }
                catch (Exception ex) when (ex is FormatException or ArgumentException or CryptographicException)
                {
                    rsaKv.Key?.Dispose();
                    return false;
                }
            }

            // 2. Check W3C XMLDSig 1.1 <dsig11:DEREncodedKeyValue>
            if (sigEl.SelectSingleNode("ds:KeyInfo/dsig11:DEREncodedKeyValue", nsMgr) is XmlElement derEl &&
                !String.IsNullOrWhiteSpace(derEl.InnerText))
            {
                Byte[] spki;
                try
                {
                    spki = Convert.FromBase64String(derEl.InnerText.Trim());
                }
                catch (FormatException)
                {
                    return false;
                }

                try
                {
                    if (sigAlgUri is DCCSignatureAlgorithms.EcdsaSha256 or DCCSignatureAlgorithms.EcdsaSha384 or DCCSignatureAlgorithms.EcdsaSha512)
                    {
                        var ecdsa = ECDsa.Create();
                        ecdsa.ImportSubjectPublicKeyInfo(spki, out _);
                        verificationKey = DCCVerificationKey.CreateOwned(ecdsa: ecdsa);
                        return true;
                    }

                    if (sigAlgUri is DCCSignatureAlgorithms.MLDsa44 or DCCSignatureAlgorithms.MLDsa65 or DCCSignatureAlgorithms.MLDsa87)
                    {
                        verificationKey = DCCVerificationKey.CreateOwned(mldsa: MLDsa.ImportSubjectPublicKeyInfo(spki));
                        return true;
                    }

                    if (DCCHashMLDsaKey.IsSignatureUri(sigAlgUri))
                    {
                        verificationKey = DCCVerificationKey.WrapPreHash(importers.HashMLDsa(spki), true);
                        return true;
                    }

                    if (DCCHashSlhDsaKey.IsSignatureUri(sigAlgUri))
                    {
                        verificationKey = DCCVerificationKey.WrapPreHash(importers.HashSlhDsa(spki), true);
                        return true;
                    }

                    if (DCCSignatureAlgorithms.SlhDsaMappings.Any(m => m.Uri == sigAlgUri))
                    {
                        verificationKey = DCCVerificationKey.CreateOwned(slhdsa: importers.SlhDsa(spki));
                        return true;
                    }

                    if (DCCSignatureAlgorithms.CompositeMappings.Any(m => m.Uri == sigAlgUri))
                    {
                        verificationKey = DCCVerificationKey.CreateOwned(composite: importers.Composite(spki));
                        return true;
                    }

                    if (sigAlgUri is DCCSignatureAlgorithms.Ed25519 or DCCSignatureAlgorithms.Ed448 && importers.EdDsa is { } import)
                    {
                        verificationKey = DCCVerificationKey.WrapEdDsa(import(spki), ownsKey: true);
                        return true;
                    }

                    if (DCCSignatureAlgorithms.IsRsa(sigAlgUri))
                    {
                        var rsa = RSA.Create();
                        try
                        {
                            rsa.ImportSubjectPublicKeyInfo(spki, out var read);
                            if (read != spki.Length)
                                throw new CryptographicException("Trailing data in RSA SubjectPublicKeyInfo.");
                            verificationKey = DCCVerificationKey.CreateOwned(rsa: rsa);
                            return true;
                        }
                        catch
                        {
                            rsa.Dispose();
                            throw;
                        }
                    }
                }
                catch (CryptographicException)
                {
                    return false;
                }
            }

            return false;
        }

        internal static Byte[] ComputeUnsignedExclusiveC14NBytes(System.Xml.Linq.XDocument document)
            => ComputeUnsignedExclusiveC14NBytes(document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));

        internal static Byte[] ComputeUnsignedExclusiveC14NBytes(String xmlText)
        {
            var doc = LoadSecureXmlDocument(xmlText);
            RemoveAllRootSignatures(doc);
            return CanonicalizeDocumentExclusiveC14N(doc);
        }

        private static Byte[] CanonicalizeDocumentExclusiveC14N(XmlDocument doc)
            => CanonicalizeDocument(doc, ExcC14NUri);

        private static Byte[] CanonicalizeDocument(XmlDocument doc, String c14nUri)
        {
            Transform transform = c14nUri switch
            {
                SignedXml.XmlDsigExcC14NWithCommentsTransformUrl => new XmlDsigExcC14NWithCommentsTransform(),
                SignedXml.XmlDsigC14NTransformUrl                => new XmlDsigC14NTransform(),
                SignedXml.XmlDsigC14NWithCommentsTransformUrl    => new XmlDsigC14NWithCommentsTransform(),
                _                                                => new XmlDsigExcC14NTransform()
            };

            transform.LoadInput(doc);
            using var stream = (Stream) transform.GetOutput(typeof(Stream));
            using var ms     = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }

        private static Byte[] CanonicalizeElementExclusiveC14N(XmlElement element)
            => CanonicalizeElement(element, ExcC14NUri);

        private static Byte[] CanonicalizeElement(XmlElement element, String c14nUri)
        {
            // Load the subtree as an isolated XmlDocument so Exclusive C14N renders exact canonical bytes of <ds:SignedInfo>
            var subDoc = LoadSecureXmlDocument(element.OuterXml);
            return CanonicalizeDocument(subDoc, c14nUri);
        }

        private static void RemoveAllRootSignatures(XmlDocument doc)
        {
            if (doc.DocumentElement is null)
                return;

            var nsMgr = CreateNamespaceManager(doc);
            var sigs  = doc.DocumentElement.SelectNodes("ds:Signature", nsMgr);
            if (sigs is null)
                return;

            foreach (XmlNode sig in sigs)
                sig.ParentNode?.RemoveChild(sig);
        }

        private static Byte[] ComputeHash(String digestAlgUri, Byte[] data) => digestAlgUri switch
        {
            Sha256DigestUri => SHA256.HashData(data),
            Sha384DigestUri => SHA384.HashData(data),
            Sha512DigestUri => SHA512.HashData(data),
            _               => throw new NotSupportedException($"Unsupported XMLDSig DigestMethod '{digestAlgUri}'.")
        };

        private static HashAlgorithmName GetEcdsaHashAlgorithm(String sigAlgUri) => sigAlgUri switch
        {
            DCCSignatureAlgorithms.EcdsaSha256 => HashAlgorithmName.SHA256,
            DCCSignatureAlgorithms.EcdsaSha384 => HashAlgorithmName.SHA384,
            DCCSignatureAlgorithms.EcdsaSha512 => HashAlgorithmName.SHA512,
            _ => throw new NotSupportedException($"No classical hash mapping for '{sigAlgUri}'.")
        };

        private static XmlNamespaceManager CreateNamespaceManager(XmlDocument doc)
        {
            var nsMgr = new XmlNamespaceManager(doc.NameTable);
            nsMgr.AddNamespace("ds",     XmlDSigNs);
            nsMgr.AddNamespace("dsig11", XmlDSig11Ns);
            nsMgr.AddNamespace("xf2",    XPathFilter2Ns);
            nsMgr.AddNamespace("dcc",    DCCSchema.NamespaceUri);
            return nsMgr;
        }

        private static XmlDocument LoadSecureXmlDocument(String xmlText, DCCResourceLimits? limits = null)
        {
            (limits ?? DCCResourceLimits.Default).CheckXml(xmlText);
            var xmlDoc = new XmlDocument
            {
                PreserveWhitespace = true,
                XmlResolver        = null
            };

            using var sr = new StringReader(xmlText);
            using var xr = XmlReader.Create(sr, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver   = null
            });

            xmlDoc.Load(xr);
            return xmlDoc;
        }

        private static String SerializeExactUtf8(XmlDocument xmlDoc)
        {
            using var ms = new MemoryStream();
            using (var writer = XmlWriter.Create(ms, new XmlWriterSettings
            {
                Encoding           = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                Indent             = false,
                OmitXmlDeclaration = false
            }))
            {
                xmlDoc.Save(writer);
            }

            return Encoding.UTF8.GetString(ms.ToArray());
        }

        #endregion
    }

}
