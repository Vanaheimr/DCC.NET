#pragma warning disable SYSLIB5006 // SlhDsa and CompositeMLDsa are marked Experimental(SYSLIB5006) in .NET 11

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Detailed verification metadata for a single RFC 9052 <c>COSE_Signature</c> entry on a signed <c>mCBOR-DCC</c> document.
    /// </summary>
    public sealed record DCCMcborSingleSignatureInfo(
        Int32              Index,
        String?            KeyId,
        String             AlgorithmId,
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

        /// <summary>Gets the optional raw binary COSE <c>kid</c> (header label <c>4</c>) bytes, when present.</summary>
        public Byte[]? KeyIdBytes { get; init; }

        /// <summary>Gets how a valid signature binds its X.509 certificate, or <c>null</c> without a bound certificate.</summary>
        public DCCCertificateBinding? CertificateBinding { get; init; }
    }

    /// <summary>
    /// Represents the outcome of verifying an RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) multi-signature envelope
    /// over a deterministic <c>mCBOR-DCC</c> payload across Classical (ECDSA, Ed25519/Ed448, RSA),
    /// Post-Quantum (ML-DSA, SLH-DSA), and Atomic/Dual Hybrid (<see cref="CompositeMLDsa"/>) algorithms.
    /// </summary>
    public sealed record DCCMcborSignatureVerificationResult : DCCVerificationResult
    {
        /// <summary>Gets a value indicating whether at least one <c>COSE_Signature</c> entry was present.</summary>
        public Boolean IsSigned
            => SignatureCount > 0;

        /// <summary>
        /// Gets a value indicating whether at least one signature was present, every signature verified cleanly,
        /// deterministic CBOR invariants held, the requested <see cref="DCCSignaturePolicy"/> succeeded,
        /// and the inner <see cref="Certificate"/> decoded cleanly.
        /// </summary>
        public override Boolean AllValid
            => SignatureCount > 0 && Errors.Count == 0 && Certificate is not null;

        /// <summary>Gets a value indicating whether at least one valid pure PQC or Composite-Hybrid signature was verified.</summary>
        public Boolean IsQuantumResistant
            => Signatures.Any(s => s.IsValid && s.Family is DCCSignatureFamily.PostQuantum or DCCSignatureFamily.HybridComposite);

        /// <summary>
        /// Gets a value indicating whether hybrid cryptographic protection is active and valid
        /// (either an atomic <see cref="DCCSignatureFamily.HybridComposite"/> signature, or both a valid
        /// <see cref="DCCSignatureFamily.Classical"/> and a valid <see cref="DCCSignatureFamily.PostQuantum"/> co-signature).
        /// </summary>
        public Boolean IsHybridProtected
            => Signatures.Any(s => s.IsValid && s.Family == DCCSignatureFamily.HybridComposite) ||
               (Signatures.Any(s => s.IsValid && s.Family == DCCSignatureFamily.Classical) &&
                Signatures.Any(s => s.IsValid && s.Family == DCCSignatureFamily.PostQuantum));

        /// <summary>Gets the number of <c>COSE_Signature</c> entries inspected.</summary>
        public Int32 SignatureCount
            => Signatures.Count;

        /// <summary>Gets per-signature verification details (COSE algorithm identifier, family, key ID, signer subject, validity).</summary>
        public IReadOnlyList<DCCMcborSingleSignatureInfo> Signatures { get; }

        /// <summary>Gets the subjects of the X.509 leaf certificates that valid signatures bind (RFC 9360), if any.</summary>
        public IReadOnlyList<String> SignerSubjects { get; }

        /// <summary>Gets any deterministic CBOR, header, cryptographic signature, or policy error messages.</summary>
        public IReadOnlyList<String> Errors { get; }

        /// <summary>Gets the verified and decoded inner <see cref="DigitalCalibrationCertificate"/> when payload decoding succeeded.</summary>
        public DigitalCalibrationCertificate? Certificate { get; }

        /// <summary>Creates a <see cref="DCCMcborSignatureVerificationResult"/>.</summary>
        public DCCMcborSignatureVerificationResult(IEnumerable<DCCMcborSingleSignatureInfo> signatures,
                                                   IEnumerable<String>                      signerSubjects,
                                                   IEnumerable<String>                      errors,
                                                   DigitalCalibrationCertificate?           certificate = null)
        {
            Signatures     = [.. signatures];
            SignerSubjects = [.. signerSubjects];
            Errors         = [.. errors];
            Certificate    = certificate;
        }
    }

    /// <summary>
    /// Provides RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) multi-signature creation, co-signing, and verification
    /// for deterministic <c>mCBOR-DCC</c> Digital Calibration Certificates across Classical (ECDSA P-256/384/521,
    /// Ed25519/Ed448, RSA PKCS#1 v1.5 &amp; RSASSA-PSS), Post-Quantum (NIST FIPS 204 ML-DSA, NIST FIPS 205 SLH-DSA),
    /// and Hybrid (RFC 10073 <see cref="CompositeMLDsa"/> and parallel Classical + PQC co-signatures) algorithms.
    /// </summary>
    public static class DCCMcborSignature
    {
        /// <summary>COSE <c>content_type</c> (protected header label <c>3</c>) for <c>mCBOR-DCC</c> payloads.</summary>
        public const String ContentType = "application/vnd.ptb.dcc+cbor";

        // COSE Header Parameter Labels (RFC 9052 / RFC 9360)
        private const Int64 HeaderLabelAlg         = 1;
        private const Int64 HeaderLabelContentType = 3;
        private const Int64 HeaderLabelKid         = 4;
        private const String HeaderLabelSpki       = "spki";

        // COSE Algorithm Identifiers (IANA COSE Algorithms / RFC 9053 / RFC 8230 / RFC 8812 / RFC 9964)
        /// <summary>COSE <c>ES256</c> (ECDSA w/ SHA-256 on NIST P-256, IEEE P1363 64-byte signature).</summary>
        public const Int64 AlgEs256 = -7;
        /// <summary>COSE <c>EdDSA</c> (RFC 8032 pure Ed25519 or Ed448).</summary>
        public const Int64 AlgEdDsa = -8;
        /// <summary>COSE <c>ES384</c> (ECDSA w/ SHA-384 on NIST P-384, IEEE P1363 96-byte signature).</summary>
        public const Int64 AlgEs384 = -35;
        /// <summary>COSE <c>ES512</c> (ECDSA w/ SHA-512 on NIST P-521, IEEE P1363 132-byte signature).</summary>
        public const Int64 AlgEs512 = -36;
        /// <summary>COSE <c>PS256</c> (RSASSA-PSS w/ SHA-256 and MGF1-SHA-256, 32-byte salt).</summary>
        public const Int64 AlgPs256 = -37;
        /// <summary>COSE <c>PS384</c> (RSASSA-PSS w/ SHA-384 and MGF1-SHA-384, 48-byte salt).</summary>
        public const Int64 AlgPs384 = -38;
        /// <summary>COSE <c>PS512</c> (RSASSA-PSS w/ SHA-512 and MGF1-SHA-512, 64-byte salt).</summary>
        public const Int64 AlgPs512 = -39;
        /// <summary>COSE <c>ML-DSA-44</c> (RFC 9964 / NIST FIPS 204).</summary>
        public const Int64 AlgMlDsa44 = -48;
        /// <summary>COSE <c>ML-DSA-65</c> (RFC 9964 / NIST FIPS 204).</summary>
        public const Int64 AlgMlDsa65 = -49;
        /// <summary>COSE <c>ML-DSA-87</c> (RFC 9964 / NIST FIPS 204).</summary>
        public const Int64 AlgMlDsa87 = -50;
        /// <summary>Provisional COSE integer alias accepted during verification for <c>mldsa44-ed25519-sha512</c>.</summary>
        public const Int64 AlgMlDsa44Ed25519Alias = -58;
        /// <summary>COSE <c>RS256</c> (RSASSA-PKCS1-v1_5 w/ SHA-256).</summary>
        public const Int64 AlgRs256 = -257;
        /// <summary>COSE <c>RS384</c> (RSASSA-PKCS1-v1_5 w/ SHA-384).</summary>
        public const Int64 AlgRs384 = -258;
        /// <summary>COSE <c>RS512</c> (RSASSA-PKCS1-v1_5 w/ SHA-512).</summary>
        public const Int64 AlgRs512 = -259;

        private const String NistP256Oid = "1.2.840.10045.3.1.7";
        private const String NistP384Oid = "1.3.132.0.34";
        private const String NistP521Oid = "1.3.132.0.35";

        private static readonly Byte[] CanonicalBodyProtectedBytes =
            CBORValue.FromMap([
                new KeyValuePair<CBORValue, CBORValue>(
                    CBORValue.FromInt64(HeaderLabelContentType),
                    CBORValue.FromText(ContentType))
            ]).ToByteArray(CBORWriterOptions.Canonical);

        private static EmbeddedMcborKeyImporters? defaultPortableImporters;

        internal readonly record struct EmbeddedMcborKeyImporters(
            Func<Byte[], CompositeMLDsa>                 Composite,
            Func<Byte[], SlhDsa>                         SlhDsa,
            Func<ReadOnlyMemory<Byte>, DCCHashSlhDsaKey> HashSlhDsa,
            Func<ReadOnlyMemory<Byte>, DCCHashMLDsaKey>  HashMLDsa,
            Func<ReadOnlyMemory<Byte>, DCCEdDsaKey>?     EdDsa);

        internal static void RegisterDefaultPortableImporters(EmbeddedMcborKeyImporters importers)
        {
            defaultPortableImporters = importers;
        }

        private static EmbeddedMcborKeyImporters GetDefaultImporters()
            => defaultPortableImporters ?? new EmbeddedMcborKeyImporters(
                   CompositeMLDsa.ImportSubjectPublicKeyInfo,
                   SlhDsa.ImportSubjectPublicKeyInfo,
                   DCCHashSlhDsaKey.ImportSubjectPublicKeyInfo,
                   DCCHashMLDsaKey.ImportSubjectPublicKeyInfo,
                   EdDsa: null);

        private static readonly (String ProfileId, String Oid, Boolean IsHashMlDsa)[] PreHashProfileMappings =
        [
            ("hash-ml-dsa-44-with-sha512",            "2.16.840.1.101.3.4.3.32", true),
            ("hash-ml-dsa-65-with-sha512",            "2.16.840.1.101.3.4.3.33", true),
            ("hash-ml-dsa-87-with-sha512",            "2.16.840.1.101.3.4.3.34", true),
            ("hash-slh-dsa-sha2-128s-with-sha256",    "2.16.840.1.101.3.4.3.35", false),
            ("hash-slh-dsa-sha2-128f-with-sha256",    "2.16.840.1.101.3.4.3.36", false),
            ("hash-slh-dsa-sha2-192s-with-sha512",    "2.16.840.1.101.3.4.3.37", false),
            ("hash-slh-dsa-sha2-192f-with-sha512",    "2.16.840.1.101.3.4.3.38", false),
            ("hash-slh-dsa-sha2-256s-with-sha512",    "2.16.840.1.101.3.4.3.39", false),
            ("hash-slh-dsa-sha2-256f-with-sha512",    "2.16.840.1.101.3.4.3.40", false),
            ("hash-slh-dsa-shake-128s-with-shake128", "2.16.840.1.101.3.4.3.41", false),
            ("hash-slh-dsa-shake-128f-with-shake128", "2.16.840.1.101.3.4.3.42", false),
            ("hash-slh-dsa-shake-192s-with-shake256", "2.16.840.1.101.3.4.3.43", false),
            ("hash-slh-dsa-shake-192f-with-shake256", "2.16.840.1.101.3.4.3.44", false),
            ("hash-slh-dsa-shake-256s-with-shake256", "2.16.840.1.101.3.4.3.45", false),
            ("hash-slh-dsa-shake-256f-with-shake256", "2.16.840.1.101.3.4.3.46", false),
        ];

        #region Signing & Co-Signing

        /// <summary>
        /// Deterministically encodes <paramref name="certificate"/> as an unsigned <c>mCBOR-DCC</c> payload (CBOR Tag <c>55799</c>)
        /// and signs it into an RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) envelope.
        /// </summary>
        public static Byte[] Sign(DigitalCalibrationCertificate certificate,
                                  DCCSigningCredential          credential,
                                  ReadOnlySpan<Byte>            externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(certificate);
            ArgumentNullException.ThrowIfNull(credential);

            var payloadBytes = certificate.ToMcborBytes();
            return SignValidatedPayload(payloadBytes, [credential], externalAad);
        }

        /// <summary>
        /// Signs a DCC with a protected RFC 9360 x5chain. The credential supplies the leaf.
        /// Pass its issuers in order, or an empty list for the leaf alone.
        /// The caller retains ownership of all certificates. No chain trust is inferred.
        /// </summary>
        public static Byte[] SignWithCertificateChain(DigitalCalibrationCertificate certificate,
                                                      DCCSigningCredential          credential,
                                                      IEnumerable<X509Certificate2> issuerCertificates,
                                                      Boolean                       includeSpki = true,
                                                      ReadOnlySpan<Byte>            externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(certificate);
            ArgumentNullException.ThrowIfNull(credential);
            ArgumentNullException.ThrowIfNull(issuerCertificates);
            if (credential.Certificate is null)
                throw new ArgumentException("The signing credential must include the leaf certificate.", nameof(credential));

            var payload = certificate.ToMcborBytes();
            var entry   = BuildCoseSignatureEntry(credential, CanonicalBodyProtectedBytes, payload, externalAad.ToArray(),
                                                 issuerCertificates, includeSpki);
            return EncodeEnvelope(payload, [entry]);
        }

        /// <summary>
        /// Signs an existing deterministic unsigned <c>mCBOR-DCC</c> byte buffer (CBOR Tag <c>55799</c>)
        /// into an RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) envelope without altering the payload bytes.
        /// </summary>
        public static Byte[] Sign(ReadOnlySpan<Byte>   unsignedMcborBytes,
                                  DCCSigningCredential credential,
                                  ReadOnlySpan<Byte>   externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(credential);

            // Validate that unsignedMcborBytes is canonical Tag 55799 mCBOR-DCC
            _ = DCCMcborCodec.DecodeFromBytes(unsignedMcborBytes);

            return SignValidatedPayload(unsignedMcborBytes.ToArray(), [credential], externalAad);
        }

        /// <summary>
        /// Appends an additional <c>COSE_Signature</c> co-signature entry to an existing signed <c>COSE_Sign</c> (CBOR Tag <c>98</c>)
        /// <c>mCBOR-DCC</c> envelope without re-encoding or mutating the inner <c>payload</c> or <c>body_protected</c> bytes.
        /// </summary>
        public static Byte[] AppendSignature(ReadOnlySpan<Byte>   existingMcborBytes,
                                             DCCSigningCredential credential,
                                             ReadOnlySpan<Byte>   externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(credential);

            CBORValue outer;
            try
            {
                outer = DCCResourceLimits.Default.ParseCbor(existingMcborBytes);
            }
            catch (CBORException ex)
            {
                throw new FormatException($"Existing mCBOR envelope violates deterministic CBOR encoding rules: {ex.Message}", ex);
            }

            if (outer.HasTag(CBORTag.SelfDescribedCBOR))
                outer = outer.UntaggedValue;

            if (!outer.HasTag(CBORTag.COSESign) || outer.UntaggedValue.Kind != CBORValueKind.Array)
                throw new FormatException("Expected a COSE_Sign (CBOR Tag 98) mCBOR-DCC envelope to append a co-signature.");

            var coseArr = outer.UntaggedValue.AsArray();
            if (coseArr.Count != 4)
                throw new FormatException($"Invalid COSE_Sign array length {coseArr.Count}; expected 4.");

            var bodyProtVal   = coseArr[0];
            var bodyUnprotVal = coseArr[1];
            var payloadVal    = coseArr[2];
            var sigsVal       = coseArr[3];

            String? bodyProtErr = null;
            if (bodyProtVal.Kind != CBORValueKind.ByteString || !TryValidateBodyProtected(bodyProtVal.AsBytes(), out bodyProtErr))
                throw new FormatException(bodyProtErr ?? "Invalid COSE_Sign body_protected header.");

            if (bodyUnprotVal.Kind != CBORValueKind.Map || MapContainsAlgHeader(bodyUnprotVal.AsMap()) ||
                DCCMcborCertificateHeaders.ArePresent(bodyUnprotVal.AsMap()))
                throw new FormatException("Invalid COSE_Sign body_unprotected header.");

            if (payloadVal.Kind != CBORValueKind.ByteString)
                throw new FormatException("Invalid COSE_Sign payload: detached null payloads are not permitted in mCBOR-DCC.");

            var payloadBytes = payloadVal.AsBytes();
            _ = DCCMcborCodec.DecodeFromBytes(payloadBytes);

            if (sigsVal.Kind != CBORValueKind.Array || sigsVal.AsArray().Count == 0)
                throw new FormatException("Existing COSE_Sign envelope must contain at least one COSE_Signature entry.");

            DCCResourceLimits.Default.Signatures(sigsVal.AsArray().Count + 1);
            foreach (var existing in sigsVal.AsArray())
                CheckExistingCertificateHeaders(existing);

            var existingBodyProtected = bodyProtVal.AsBytes();
            var newSigEntry           = BuildCoseSignatureEntry(credential, existingBodyProtected, payloadBytes, externalAad.ToArray());

            var combinedSignatures = new List<CBORValue>(sigsVal.AsArray().Count + 1);
            combinedSignatures.AddRange(sigsVal.AsArray());
            combinedSignatures.Add(newSigEntry);

            var updatedEnvelope = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([
                    bodyProtVal,
                    bodyUnprotVal,
                    payloadVal,
                    CBORValue.FromArray(combinedSignatures)
                ]));

            var encoded = updatedEnvelope.ToByteArray(CBORWriterOptions.Canonical);
            DCCResourceLimits.Default.CheckCbor(encoded);
            return encoded;
        }

        /// <summary>
        /// Dual-Hybrid mCBOR signing: attaches two parallel <c>COSE_Signature</c> entries (for example, Classical ECDSA/EdDSA/RSA
        /// plus Post-Quantum ML-DSA/SLH-DSA) inside a single RFC 9052 <c>COSE_Sign</c> (CBOR Tag <c>98</c>) envelope over one shared payload.
        /// </summary>
        public static Byte[] SignHybridDual(DigitalCalibrationCertificate certificate,
                                            DCCSigningCredential          first,
                                            DCCSigningCredential          second)
        {
            ArgumentNullException.ThrowIfNull(certificate);
            ArgumentNullException.ThrowIfNull(first);
            ArgumentNullException.ThrowIfNull(second);

            var payloadBytes = certificate.ToMcborBytes();
            return SignValidatedPayload(payloadBytes, [first, second], externalAad: []);
        }

        private static Byte[] SignValidatedPayload(Byte[]                             payloadBytes,
                                                   IReadOnlyList<DCCSigningCredential> credentials,
                                                   ReadOnlySpan<Byte>                 externalAad)
        {
            var aadBytes   = externalAad.ToArray();
            var signatures = new List<CBORValue>(credentials.Count);
            foreach (var cred in credentials)
                signatures.Add(BuildCoseSignatureEntry(cred, CanonicalBodyProtectedBytes, payloadBytes, aadBytes));

            return EncodeEnvelope(payloadBytes, signatures);
        }

        private static Byte[] EncodeEnvelope(Byte[] payloadBytes, IReadOnlyList<CBORValue> signatures)
        {
            var envelope = CBORValue.Tagged(
                CBORTag.COSESign,
                CBORValue.FromArray([
                    CBORValue.FromBytes(CanonicalBodyProtectedBytes),
                    CBORValue.FromMap(Array.Empty<KeyValuePair<CBORValue, CBORValue>>()),
                    CBORValue.FromBytes(payloadBytes),
                    CBORValue.FromArray(signatures)
                ]));

            var encoded = envelope.ToByteArray(CBORWriterOptions.Canonical);
            DCCResourceLimits.Default.CheckCbor(encoded);
            return encoded;
        }

        private static CBORValue BuildCoseSignatureEntry(DCCSigningCredential           credential,
                                                         Byte[]                         bodyProtectedBytes,
                                                         Byte[]                         payloadBytes,
                                                         Byte[]                         externalAadBytes,
                                                         IEnumerable<X509Certificate2>? issuers = null,
                                                         Boolean                        includeSpki = true)
        {
            var (algHeaderValue, spkiBytes) = ResolveCredentialForSigning(credential);

            var signProtEntries = new List<KeyValuePair<CBORValue, CBORValue>>(2)
            {
                new(CBORValue.FromInt64(HeaderLabelAlg), algHeaderValue)
            };

            var kidBytes = ResolveCredentialKeyId(credential);
            if (kidBytes is { Length: > 0 })
                signProtEntries.Add(new(CBORValue.FromInt64(HeaderLabelKid), CBORValue.FromBytes(kidBytes)));

            var unprotEntries = new List<KeyValuePair<CBORValue, CBORValue>>(2);
            if (includeSpki)
                unprotEntries.Add(new(CBORValue.FromText(HeaderLabelSpki), CBORValue.FromBytes(spkiBytes)));

            DCCMcborCertificateHeaders.Add(credential, spkiBytes, signProtEntries, unprotEntries, issuers);

            var signProtectedBytes = CBORValue.FromMap(signProtEntries).ToByteArray(CBORWriterOptions.Canonical);
            var sigStructureBytes  = EncodeSigStructure(bodyProtectedBytes, signProtectedBytes, externalAadBytes, payloadBytes);
            var rawSignatureBytes  = ComputeCoseSignatureBytes(credential, sigStructureBytes);

            return CBORValue.FromArray([
                CBORValue.FromBytes(signProtectedBytes),
                CBORValue.FromMap(unprotEntries),
                CBORValue.FromBytes(rawSignatureBytes)
            ]);
        }

        private static Byte[]? ResolveCredentialKeyId(DCCSigningCredential credential)
        {
            if (credential.KeyId is { Length: > 0 })
                return credential.KeyId;

            if (!String.IsNullOrWhiteSpace(credential.SignatureId))
                return Encoding.UTF8.GetBytes(credential.SignatureId);

            return null;
        }

        #endregion

        #region Verification Overloads

        /// <summary>
        /// Verifies all <c>COSE_Signature</c> entries on a signed <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) envelope
        /// using embedded <c>x5chain</c> / <c>"spki"</c> public keys.
        /// Embedded keys establish payload integrity; pass trusted keys to authenticate signer identity.
        /// </summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte> externalAad = default)
            => VerifyCore(signedMcborBytes, trustedKeys: null, policy, externalAad, GetDefaultImporters());

        /// <summary>
        /// Verifies all <c>COSE_Signature</c> entries on a signed <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) envelope
        /// using a single trusted <see cref="DCCVerificationKey"/> (or embedded keys when <paramref name="trustedKey"/> is <c>null</c>).
        /// </summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte>  signedMcborBytes,
                                                                 DCCVerificationKey? trustedKey,
                                                                 DCCSignaturePolicy  policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte>  externalAad = default)
            => VerifyCore(signedMcborBytes,
                          trustedKey is not null ? [trustedKey] : null,
                          policy,
                          externalAad,
                          GetDefaultImporters());

        /// <summary>
        /// Verifies all <c>COSE_Signature</c> entries on a signed <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) envelope
        /// against a set of trusted verification keys (or embedded keys when <paramref name="trustedKeys"/> is <c>null</c>).
        /// </summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte>               signedMcborBytes,
                                                                 IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                 DCCSignaturePolicy               policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte>               externalAad = default)
            => VerifyCore(signedMcborBytes, trustedKeys, policy, externalAad, GetDefaultImporters());

        /// <summary>
        /// Verifies all <c>COSE_Signature</c> entries on a signed <c>mCBOR-DCC</c> (<c>COSE_Sign</c>, Tag <c>98</c>) envelope
        /// with an explicit <see cref="DCCCertificatePolicy"/>, against a set of trusted verification keys
        /// (or embedded keys when <paramref name="trustedKeys"/> is <c>null</c>).
        /// All other overloads default to <see cref="DCCCertificatePolicy.RequireBindingWhenPresent"/>.
        /// </summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte>               signedMcborBytes,
                                                                 IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                 DCCCertificatePolicy             certificatePolicy,
                                                                 DCCSignaturePolicy               policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte>               externalAad = default,
                                                                 DCCResourceLimits?               limits      = null)
            => VerifyCore(signedMcborBytes, trustedKeys, policy, externalAad, GetDefaultImporters(),
                          limits: limits, certificatePolicy: certificatePolicy);

        /// <summary>Verify the original COSE envelope and optionally validate the decoded DCC.
        /// Schematron implies XSD. Only a null key list permits embedded-key verification.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte>               signedMcborBytes,
                                                                 IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                 Boolean                          validateSchema,
                                                                 Boolean                          validateSchematron,
                                                                 DCCSignaturePolicy               policy            = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte>               externalAad       = default,
                                                                 DCCResourceLimits?               limits            = null,
                                                                 DCCCertificatePolicy             certificatePolicy = DCCCertificatePolicy.RequireBindingWhenPresent)
            => VerifyCore(signedMcborBytes, trustedKeys, policy, externalAad, GetDefaultImporters(),
                          validateSchema, validateSchematron, limits, certificatePolicy);

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted <see cref="ECDsa"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 ECDsa              trustedEcdsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedEcdsaKey);
            using var vk = DCCVerificationKey.FromECDsa(trustedEcdsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted <see cref="RSA"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 RSA                trustedRsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedRsaKey);
            using var vk = DCCVerificationKey.FromRSA(trustedRsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted <see cref="DCCEdDsaKey"/> (<c>Ed25519</c> / <c>Ed448</c>) public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 DCCEdDsaKey        trustedEdDsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedEdDsaKey);
            using var vk = DCCVerificationKey.FromEdDsa(trustedEdDsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted Post-Quantum <see cref="MLDsa"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 MLDsa              trustedMLDsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequirePostQuantum,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedMLDsaKey);
            using var vk = DCCVerificationKey.FromMLDsa(trustedMLDsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted Post-Quantum <see cref="DCCHashMLDsaKey"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 DCCHashMLDsaKey    trustedHashMLDsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequirePostQuantum,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedHashMLDsaKey);
            using var vk = DCCVerificationKey.FromHashMLDsa(trustedHashMLDsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted Post-Quantum <see cref="SlhDsa"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 SlhDsa             trustedSlhDsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequirePostQuantum,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedSlhDsaKey);
            using var vk = DCCVerificationKey.FromSlhDsa(trustedSlhDsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted Post-Quantum <see cref="DCCHashSlhDsaKey"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 DCCHashSlhDsaKey   trustedHashSlhDsaKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequirePostQuantum,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedHashSlhDsaKey);
            using var vk = DCCVerificationKey.FromHashSlhDsa(trustedHashSlhDsaKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted Atomic Hybrid <see cref="CompositeMLDsa"/> public key.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 CompositeMLDsa     trustedCompositeKey,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireHybrid,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedCompositeKey);
            using var vk = DCCVerificationKey.FromCompositeMLDsa(trustedCompositeKey);
            return Verify(signedMcborBytes, vk, policy, externalAad);
        }

        /// <summary>Verifies a signed <c>mCBOR-DCC</c> envelope using a trusted <see cref="X509Certificate2"/>.</summary>
        public static DCCMcborSignatureVerificationResult Verify(ReadOnlySpan<Byte> signedMcborBytes,
                                                                 X509Certificate2   trustedCertificate,
                                                                 DCCSignaturePolicy policy      = DCCSignaturePolicy.RequireAllPresentValid,
                                                                 ReadOnlySpan<Byte> externalAad = default)
        {
            ArgumentNullException.ThrowIfNull(trustedCertificate);

            // Try direct .NET key extraction first; fall back to SPKI extraction for portable OIDs (e.g. Ed25519/Ed448/Composite)
            try
            {
                using var vk = DCCVerificationKey.FromCertificate(trustedCertificate);
                return Verify(signedMcborBytes, vk, policy, externalAad);
            }
            catch (ArgumentException)
            {
                var importers = GetDefaultImporters();
                var spki      = trustedCertificate.PublicKey.ExportSubjectPublicKeyInfo();
                if (TryImportAnySpkiKey(spki, importers, out var portableVk))
                {
                    using (portableVk)
                        return VerifyCore(signedMcborBytes, [portableVk], policy, externalAad, importers);
                }
                throw;
            }
        }

        #endregion

        #region Core Verification Engine

        internal static DCCMcborSignatureVerificationResult VerifyCore(ReadOnlySpan<Byte>               signedMcborBytes,
                                                                       IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                       DCCSignaturePolicy               policy,
                                                                       ReadOnlySpan<Byte>               externalAad,
                                                                       EmbeddedMcborKeyImporters        importers,
                                                                       Boolean                          validateSchema     = false,
                                                                       Boolean                          validateSchematron = false,
                                                                       DCCResourceLimits?               limits             = null,
                                                                       DCCCertificatePolicy             certificatePolicy  = DCCCertificatePolicy.RequireBindingWhenPresent)
        {
            if (!Enum.IsDefined(certificatePolicy))
                throw new ArgumentOutOfRangeException(nameof(certificatePolicy));

            try
            {
                return VerifyBounded(signedMcborBytes, trustedKeys, policy, externalAad, importers,
                                     validateSchema, validateSchematron, limits ?? DCCResourceLimits.Default, certificatePolicy);
            }
            catch (DCCLimitException ex)
            {
                return new DCCMcborSignatureVerificationResult([], [], [ex.Message]) { Checks = new(LimitCode: ex.Code) };
            }
        }

        private static DCCMcborSignatureVerificationResult VerifyBounded(ReadOnlySpan<Byte>               signedMcborBytes,
                                                                         IEnumerable<DCCVerificationKey>? trustedKeys,
                                                                         DCCSignaturePolicy               policy,
                                                                         ReadOnlySpan<Byte>               externalAad,
                                                                         EmbeddedMcborKeyImporters        importers,
                                                                         Boolean                          validateSchema,
                                                                         Boolean                          validateSchematron,
                                                                         DCCResourceLimits                limits,
                                                                         DCCCertificatePolicy             certificatePolicy)
        {
            var errors      = new List<String>();
            var subjects    = new List<String>();
            var sigInfos    = new List<DCCMcborSingleSignatureInfo>();
            var remaining = limits.KeyBudget();
            var trustedList = trustedKeys?.Take(remaining + 1).ToArray();

            CBORValue outer;
            try
            {
                outer = limits.ParseCbor(signedMcborBytes);
            }
            catch (CBORException ex)
            {
                return new DCCMcborSignatureVerificationResult([], [], [$"Non-deterministic or malformed outer CBOR envelope: {ex.Message}"]);
            }

            DCCMcborSignatureVerificationResult Finish(DigitalCalibrationCertificate certificate)
            {
                var checks = DCCChecks.Evaluate(sigInfos.Select(s => (s.Integrity, s.Family)),
                                                trustedList is not null, policy, errors,
                                                validateSchema || validateSchematron ? certificate.Validate() : null,
                                                validateSchematron ? certificate.ValidateSchematron : null);
                return new DCCMcborSignatureVerificationResult(sigInfos, subjects, errors, errors.Count == 0 ? certificate : null)
                {
                    Checks = checks
                };
            }

            if (outer.HasTag(CBORTag.SelfDescribedCBOR))
            {
                outer = outer.UntaggedValue;
                if (outer.Kind == CBORValueKind.Map)
                {
                    errors.Add("Expected a COSE_Sign (CBOR Tag 98) mCBOR-DCC envelope.");
                    try
                    {
                        return Finish(DCCMcborCodec.DecodeParsed(outer, limits));
                    }
                    catch (Exception ex) when (ex is not DCCLimitException && ex is (FormatException or CBORException or ArgumentException))
                    {
                        return new DCCMcborSignatureVerificationResult([], [], [.. errors, ex.Message]);
                    }
                }
            }

            if (!outer.HasTag(CBORTag.COSESign) || outer.UntaggedValue.Kind != CBORValueKind.Array)
                return new DCCMcborSignatureVerificationResult([], [], ["Expected a COSE_Sign (CBOR Tag 98) mCBOR-DCC envelope."]);

            var coseArr = outer.UntaggedValue.AsArray();
            if (coseArr.Count != 4)
                return new DCCMcborSignatureVerificationResult([], [], [$"Invalid COSE_Sign array length {coseArr.Count}; expected 4."]);

            var bodyProtVal   = coseArr[0];
            var bodyUnprotVal = coseArr[1];
            var payloadVal    = coseArr[2];
            var sigsVal       = coseArr[3];

            Byte[] bodyProtectedBytes;
            if (bodyProtVal.Kind != CBORValueKind.ByteString)
            {
                errors.Add("COSE_Sign body_protected header must be a deterministic CBOR byte string.");
                bodyProtectedBytes = [];
            }
            else
            {
                bodyProtectedBytes = bodyProtVal.AsBytes();
                if (!TryValidateBodyProtected(bodyProtectedBytes, out var bodyErr, limits) && bodyErr is not null)
                    errors.Add(bodyErr);
            }

            if (bodyUnprotVal.Kind != CBORValueKind.Map)
                errors.Add("COSE_Sign body_unprotected header must be a CBOR map.");
            else if (MapContainsAlgHeader(bodyUnprotVal.AsMap()))
                errors.Add("COSE_Sign body_unprotected header MUST NOT contain an 'alg' parameter.");
            else if (DCCMcborCertificateHeaders.ArePresent(bodyUnprotVal.AsMap()))
                errors.Add("COSE x5chain and x5t must identify an individual signer.");

            if (payloadVal.Kind != CBORValueKind.ByteString)
                return new DCCMcborSignatureVerificationResult([], [], [.. errors, "COSE_Sign payload must be an embedded byte string (detached payloads are disallowed)."]);

            if (errors.Count != 0)
                return new DCCMcborSignatureVerificationResult([], [], errors);

            if (sigsVal.Kind == CBORValueKind.Array) limits.Signatures(sigsVal.Count);
            var payloadBytes = payloadVal.AsBytes();
            DigitalCalibrationCertificate decodedCert;
            try
            {
                decodedCert = DCCMcborCodec.DecodeFromBytes(payloadBytes, limits);
            }
            catch (Exception ex) when (ex is not DCCLimitException && ex is (FormatException or CBORException or ArgumentException))
            {
                return new DCCMcborSignatureVerificationResult([], [], [$"Invalid inner mCBOR-DCC payload: {ex.Message}"]);
            }

            if (sigsVal.Kind != CBORValueKind.Array)
                return new DCCMcborSignatureVerificationResult([], [], [.. errors, "COSE_Sign signatures field must be a CBOR array."]);

            var sigEntries = sigsVal.AsArray();
            if (sigEntries.Count == 0)
            {
                errors.Add("COSE_Sign envelope contains zero signatures.");
                return Finish(decodedCert);
            }

            var externalAadBytes = externalAad.ToArray();

            for (var i = 0; i < sigEntries.Count; i++)
            {
                var info = VerifySingleCoseSignature(
                    index:              i,
                    sigEntry:           sigEntries[i],
                    bodyProtectedBytes: bodyProtectedBytes,
                    payloadBytes:       payloadBytes,
                    externalAadBytes:   externalAadBytes,
                    trustedList:        trustedList,
                    importers:          importers,
                    certificatePolicy:  certificatePolicy,
                    subjects:           subjects,
                    limits:             limits,
                    remaining:          ref remaining);

                sigInfos.Add(info);
                if (!info.IsValid && info.Error is not null)
                    errors.Add(info.Error);
            }

            return Finish(decodedCert);
        }

        private static DCCMcborSingleSignatureInfo VerifySingleCoseSignature(Int32                      index,
                                                                             CBORValue                  sigEntry,
                                                                             Byte[]                     bodyProtectedBytes,
                                                                             Byte[]                     payloadBytes,
                                                                             Byte[]                     externalAadBytes,
                                                                             DCCVerificationKey[]?      trustedList,
                                                                             EmbeddedMcborKeyImporters  importers,
                                                                             DCCCertificatePolicy       certificatePolicy,
                                                                             List<String>               subjects,
                                                                             DCCResourceLimits          limits,
                                                                             ref Int32                  remaining)
        {
            if (sigEntry.Kind != CBORValueKind.Array || sigEntry.AsArray().Count != 3)
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: COSE_Signature entry must be a 3-element CBOR array.");
            }

            var arr           = sigEntry.AsArray();
            var signProtVal   = arr[0];
            var signUnprotVal = arr[1];
            var sigBytesVal   = arr[2];

            if (signProtVal.Kind != CBORValueKind.ByteString || signProtVal.AsBytes().Length == 0)
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: sign_protected header must be a non-empty deterministic CBOR byte string.");
            }

            if (signUnprotVal.Kind != CBORValueKind.Map)
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: unprotected header must be a CBOR map.");
            }

            var unprotMap = signUnprotVal.AsMap();
            if (MapContainsAlgHeader(unprotMap))
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: 'alg' header (label 1) MUST NOT appear in unprotected headers.");
            }

            if (sigBytesVal.Kind != CBORValueKind.ByteString)
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: signature value must be a CBOR byte string.");
            }

            var signProtectedBytes = signProtVal.AsBytes();
            CBORValue signProtDecoded;
            try
            {
                signProtDecoded = limits.ParseCbor(signProtectedBytes);
            }
            catch (CBORException ex)
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: non-deterministic or malformed sign_protected CBOR bytes: {ex.Message}");
            }

            if (signProtDecoded.Kind != CBORValueKind.Map)
            {
                return new DCCMcborSingleSignatureInfo(
                    index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: sign_protected must decode to a CBOR map.");
            }

            var signProtMap = signProtDecoded.AsMap();

            Byte[]? kidBytes = null;
            String? kidText  = null;
            if (TryGetIntKey(signProtMap, HeaderLabelKid, out var kidVal))
            {
                if (kidVal.Kind != CBORValueKind.ByteString)
                {
                    return new DCCMcborSingleSignatureInfo(
                        index, null, "unknown", DCCSignatureFamily.Classical, false, null,
                        $"Signature #{index}: protected 'kid' (label 4) must be a CBOR byte string.");
                }
                kidBytes = kidVal.AsBytes();
                kidText  = FormatKeyId(kidBytes);
            }
            else if (TryGetIntKey(unprotMap, HeaderLabelKid, out var unprotKidVal) && unprotKidVal.Kind == CBORValueKind.ByteString)
            {
                kidBytes = unprotKidVal.AsBytes();
                kidText  = FormatKeyId(kidBytes);
            }

            if (!TryGetIntKey(signProtMap, HeaderLabelAlg, out var algVal))
            {
                return new DCCMcborSingleSignatureInfo(
                    index, kidText, "missing", DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: missing required protected 'alg' (label 1) header.")
                {
                    KeyIdBytes = kidBytes
                };
            }

            var rawAlgDisplay = FormatAlgorithmDisplay(algVal);
            if (!TryResolveCoseAlgorithm(algVal, out var resolvedAlg))
            {
                return new DCCMcborSingleSignatureInfo(
                    index, kidText, rawAlgDisplay, DCCSignatureFamily.Classical, false, null,
                    $"Signature #{index}: unsupported COSE algorithm '{rawAlgDisplay}'.")
                {
                    KeyIdBytes = kidBytes
                };
            }

            if (!DCCMcborCertificateHeaders.TryRead(signProtMap, unprotMap, certificatePolicy,
                                                    resolvedAlg.Primitive == CosePrimitiveKind.HashMlDsa,
                                                    out var embeddedCert, out var binding, out var x5Err))
            {
                return new DCCMcborSingleSignatureInfo(
                    index, kidText, resolvedAlg.DisplayId, resolvedAlg.Family, false, null,
                    $"Signature #{index}: {x5Err}")
                {
                    KeyIdBytes = kidBytes
                };
            }

            using (embeddedCert)
            {
                // The subject of an unbound certificate says nothing about the signer.
                var signerSubj = binding is null ? null : embeddedCert?.Subject;
                var signatureBytes = sigBytesVal.AsBytes();
                if (resolvedAlg.ExpectedSignatureLength is { } expectedLen && signatureBytes.Length != expectedLen)
                {
                    return new DCCMcborSingleSignatureInfo(
                        index, kidText, resolvedAlg.DisplayId, resolvedAlg.Family, false, null,
                        $"Signature #{index} ({resolvedAlg.DisplayId}): invalid signature length {signatureBytes.Length} (expected {expectedLen} bytes).")
                    {
                        KeyIdBytes = kidBytes
                    };
                }

                Byte[]? spkiBytes = null;
                if (TryGetTextKey(unprotMap, HeaderLabelSpki, out var spkiVal))
                {
                    if (spkiVal.Kind != CBORValueKind.ByteString || spkiVal.AsBytes().Length == 0)
                    {
                        return new DCCMcborSingleSignatureInfo(
                            index, kidText, resolvedAlg.DisplayId, resolvedAlg.Family, false, null,
                            $"Signature #{index}: unprotected 'spki' header must be a non-empty CBOR byte string.")
                        {
                            KeyIdBytes = kidBytes
                        };
                    }
                    spkiBytes = spkiVal.AsBytes();
                }

                Byte[]? certSpki = null;
                if (embeddedCert is not null)
                {
                    certSpki = embeddedCert.PublicKey.ExportSubjectPublicKeyInfo();
                    if (spkiBytes is not null && !certSpki.AsSpan().SequenceEqual(spkiBytes))
                    {
                        return new DCCMcborSingleSignatureInfo(
                            index, kidText, resolvedAlg.DisplayId, resolvedAlg.Family, false, null,
                            $"Signature #{index}: embedded 'x5chain' leaf public key does not match embedded 'spki' header.")
                        {
                            KeyIdBytes = kidBytes
                        };
                    }
                    spkiBytes = certSpki;
                }

                var sigStructureBytes = EncodeSigStructure(bodyProtectedBytes, signProtectedBytes, externalAadBytes, payloadBytes);

                Boolean sigOk = false;
                Boolean unavailable = false;
                Int32? trustedKeyIndex = null;
                String? keyErr = null;

                if (trustedList is not null)
                {
                    if (trustedList.Length == 0)
                    {
                        unavailable = true;
                        keyErr = $"Signature #{index}: no trusted verification keys were supplied.";
                    }
                    else
                    {
                        unavailable = true;
                        for (var i = 0; i < trustedList.Length; i++)
                        {
                            DCCResourceLimits.Attempt(ref remaining);
                            var valid = VerifyWithKey(trustedList[i], resolvedAlg, sigStructureBytes, signatureBytes);
                            if (!valid.HasValue) continue;
                            unavailable = false;
                            if (valid.Value)
                            {
                                trustedKeyIndex = i;
                                sigOk = true;
                                break;
                            }
                        }

                        if (!sigOk)
                        {
                            keyErr = unavailable ? $"Signature #{index}: no compatible trusted key." :
                                $"Signature #{index} ({resolvedAlg.DisplayId}): cryptographic signature verification failed against all supplied trusted keys.";
                        }
                        else if (certSpki is not null)
                        {
                            if (!TryImportSpkiForAlgorithm(certSpki, resolvedAlg, importers, out var certVk, out var certImportErr))
                            {
                                sigOk  = false;
                                keyErr = $"Signature #{index} ({resolvedAlg.DisplayId}): embedded 'x5chain' leaf public key is invalid ({certImportErr}).";
                            }
                            else
                            {
                                using (certVk)
                                {
                                    if (VerifyWithKey(certVk, resolvedAlg, sigStructureBytes, signatureBytes) != true)
                                    {
                                        sigOk  = false;
                                        keyErr = $"Signature #{index} ({resolvedAlg.DisplayId}): embedded 'x5chain' leaf certificate public key does not match the verified signing key.";
                                    }
                                }
                            }
                        }
                    }
                }
                else
                {
                    if (spkiBytes is null)
                    {
                        unavailable = true;
                        keyErr = $"Signature #{index}: no trusted key provided and no embedded 'x5chain' (33) or 'spki' public key was found.";
                    }
                    else if (TryImportSpkiForAlgorithm(spkiBytes, resolvedAlg, importers, out var embeddedVk, out var importErr))
                    {
                        using (embeddedVk)
                        {
                            DCCResourceLimits.Attempt(ref remaining);
                            sigOk = VerifyWithKey(embeddedVk, resolvedAlg, sigStructureBytes, signatureBytes) == true;
                            if (!sigOk)
                                keyErr = $"Signature #{index} ({resolvedAlg.DisplayId}): cryptographic signature verification failed.";
                        }
                    }
                    else
                    {
                        keyErr = $"Signature #{index} ({resolvedAlg.DisplayId}): {importErr}";
                    }
                }

                if (sigOk && !String.IsNullOrWhiteSpace(signerSubj))
                    subjects.Add(signerSubj);

                return new DCCMcborSingleSignatureInfo(
                    index,
                    kidText,
                    resolvedAlg.DisplayId,
                    resolvedAlg.Family,
                    sigOk,
                    sigOk ? signerSubj : null,
                    sigOk ? null : keyErr)
                {
                    CertificateBinding = sigOk ? binding : null,
                    KeyIdBytes = kidBytes,
                    Unavailable = unavailable,
                    TrustedKeyIndex = sigOk ? trustedKeyIndex : null
                };
            }
        }

        #endregion

        #region COSE Algorithm & Key Helpers

        private enum CosePrimitiveKind : Byte
        {
            Ecdsa,
            EdDsa,
            Rsa,
            MlDsa,
            HashMlDsa,
            SlhDsa,
            HashSlhDsa,
            CompositeMlDsa
        }

        private sealed record ResolvedCoseAlgorithm(
            String                   DisplayId,
            DCCSignatureFamily       Family,
            CosePrimitiveKind        Primitive,
            Int32?                   ExpectedSignatureLength = null,
            String?                  EcdsaCurveOid           = null,
            Int32                    EcdsaKeySize            = 0,
            HashAlgorithmName        HashAlgorithm           = default,
            RSASignaturePadding?     RsaPadding              = null,
            MLDsaAlgorithm?          MlDsaAlg                = null,
            SlhDsaAlgorithm?         SlhDsaAlg               = null,
            CompositeMLDsaAlgorithm? CompositeAlg            = null,
            String?                  PreHashOid              = null);

        private static (CBORValue AlgHeader, Byte[] SpkiBytes) ResolveCredentialForSigning(DCCSigningCredential credential)
        {
            if (credential.EcdsaKey is { } ec)
            {
                var spki = ec.ExportSubjectPublicKeyInfo();
                var (algInt, _) = ResolveEcdsaCurveForSigning(ec);
                return (CBORValue.FromInt64(algInt), spki);
            }

            if (credential.EdDsaKey is { } ed)
                return (CBORValue.FromInt64(AlgEdDsa), ed.ExportSubjectPublicKeyInfo());

            if (credential.RsaKey is { } rsa)
            {
                var isPss = credential.RsaPadding == RSASignaturePadding.Pss;
                var algInt = (isPss, credential.RsaHashAlgorithm.Name) switch
                {
                    (false, "SHA256") => AlgRs256,
                    (false, "SHA384") => AlgRs384,
                    (false, "SHA512") => AlgRs512,
                    (true,  "SHA256") => AlgPs256,
                    (true,  "SHA384") => AlgPs384,
                    (true,  "SHA512") => AlgPs512,
                    _ => throw new NotSupportedException($"Unsupported RSA configuration ({credential.RsaPadding}, {credential.RsaHashAlgorithm.Name}).")
                };
                return (CBORValue.FromInt64(algInt), rsa.ExportSubjectPublicKeyInfo());
            }

            if (credential.MLDsaKey is { } mldsa)
            {
                Int64 algInt;
                if (mldsa.Algorithm == MLDsaAlgorithm.MLDsa44)
                    algInt = AlgMlDsa44;
                else if (mldsa.Algorithm == MLDsaAlgorithm.MLDsa65)
                    algInt = AlgMlDsa65;
                else if (mldsa.Algorithm == MLDsaAlgorithm.MLDsa87)
                    algInt = AlgMlDsa87;
                else
                    throw new NotSupportedException($"Unsupported ML-DSA algorithm '{mldsa.Algorithm.Name}'.");

                return (CBORValue.FromInt64(algInt), mldsa.ExportSubjectPublicKeyInfo());
            }

            if (credential.SlhDsaKey is { } slh)
            {
                var fragment = ExtractUriFragment(DCCSignatureAlgorithms.GetUri(slh.Algorithm));
                return (CBORValue.FromText(fragment), slh.ExportSubjectPublicKeyInfo());
            }

            if (credential.CompositeKey is { } comp)
            {
                var fragment = ExtractUriFragment(DCCSignatureAlgorithms.GetUri(comp.Algorithm));
                return (CBORValue.FromText(fragment), comp.ExportSubjectPublicKeyInfo());
            }

            if (credential.PreHashKey is { } preHash)
            {
                if (credential.Certificate is not null && preHash is DCCHashMLDsaKey)
                    throw new NotSupportedException("HashML-DSA is excluded from X.509 / PKIX x5chain per RFC 9881 §8.3.");

                var mapping = Array.Find(PreHashProfileMappings, m => String.Equals(m.Oid, preHash.AlgorithmOid, StringComparison.Ordinal));
                if (mapping.ProfileId is null)
                    throw new NotSupportedException($"Unsupported pre-hash OID '{preHash.AlgorithmOid}' for COSE_Sign.");

                return (CBORValue.FromText(mapping.ProfileId), preHash.ExportSubjectPublicKeyInfo());
            }

            throw new InvalidOperationException("No private key present in DCCSigningCredential.");
        }

        private static (Int64 CoseAlg, HashAlgorithmName HashAlg) ResolveEcdsaCurveForSigning(ECDsa ec)
        {
            String? oid          = null;
            String? friendlyName = null;
            try
            {
                var curve    = ec.ExportParameters(false).Curve;
                oid          = curve.Oid?.Value;
                friendlyName = curve.Oid?.FriendlyName;
            }
            catch (CryptographicException)
            {
                // Some HSM/CNG handles may not allow parameter export; fall back to KeySize when curve is non-Brainpool.
            }

            if (friendlyName is not null && friendlyName.Contains("brainpool", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException($"Brainpool curve '{friendlyName}' is not mapped to standalone COSE ES256/ES384/ES512; use NIST P-256/P-384/P-521 or an RFC 10073 Brainpool CompositeMLDsa profile.");

            if (oid is not null && oid is not (NistP256Oid or NistP384Oid or NistP521Oid))
                throw new NotSupportedException($"Unsupported ECDSA curve OID '{oid}' for COSE_Sign; expected NIST P-256, P-384, or P-521.");

            return ec.KeySize switch
            {
                256 => (AlgEs256, HashAlgorithmName.SHA256),
                384 => (AlgEs384, HashAlgorithmName.SHA384),
                521 => (AlgEs512, HashAlgorithmName.SHA512),
                _   => throw new NotSupportedException($"Unsupported ECDSA key size {ec.KeySize} for COSE_Sign; expected 256, 384, or 521.")
            };
        }

        private static Byte[] ComputeCoseSignatureBytes(DCCSigningCredential credential, Byte[] sigStructureBytes)
        {
            if (credential.EcdsaKey is { } ec)
            {
                var (_, hashAlg) = ResolveEcdsaCurveForSigning(ec);
                return ec.SignData(sigStructureBytes, hashAlg, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }

            if (credential.EdDsaKey is { } ed)
                return ed.SignData(sigStructureBytes);

            if (credential.RsaKey is { } rsa)
                return rsa.SignData(sigStructureBytes, credential.RsaHashAlgorithm, credential.RsaPadding);

            if (credential.MLDsaKey is { } mldsa)
                return mldsa.SignData(sigStructureBytes);

            if (credential.SlhDsaKey is { } slh)
                return slh.SignData(sigStructureBytes);

            if (credential.CompositeKey is { } comp)
                return comp.SignData(sigStructureBytes);

            if (credential.PreHashKey is { } preHash)
                return preHash.SignData(sigStructureBytes);

            throw new InvalidOperationException("No private key present in DCCSigningCredential.");
        }

        private static Boolean TryResolveCoseAlgorithm(CBORValue                                   algVal,
                                                       [NotNullWhen(true)] out ResolvedCoseAlgorithm? resolved)
        {
            resolved = null;

            if (algVal.TryGetInt64(out var algInt))
            {
                var display = algInt.ToString(CultureInfo.InvariantCulture);
                resolved = algInt switch
                {
                    AlgEs256 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Ecdsa,
                                    ExpectedSignatureLength: 64, EcdsaCurveOid: NistP256Oid, EcdsaKeySize: 256, HashAlgorithm: HashAlgorithmName.SHA256),
                    AlgEs384 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Ecdsa,
                                    ExpectedSignatureLength: 96, EcdsaCurveOid: NistP384Oid, EcdsaKeySize: 384, HashAlgorithm: HashAlgorithmName.SHA384),
                    AlgEs512 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Ecdsa,
                                    ExpectedSignatureLength: 132, EcdsaCurveOid: NistP521Oid, EcdsaKeySize: 521, HashAlgorithm: HashAlgorithmName.SHA512),

                    AlgEdDsa => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.EdDsa),

                    AlgRs256 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Rsa,
                                    HashAlgorithm: HashAlgorithmName.SHA256, RsaPadding: RSASignaturePadding.Pkcs1),
                    AlgRs384 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Rsa,
                                    HashAlgorithm: HashAlgorithmName.SHA384, RsaPadding: RSASignaturePadding.Pkcs1),
                    AlgRs512 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Rsa,
                                    HashAlgorithm: HashAlgorithmName.SHA512, RsaPadding: RSASignaturePadding.Pkcs1),

                    AlgPs256 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Rsa,
                                    HashAlgorithm: HashAlgorithmName.SHA256, RsaPadding: RSASignaturePadding.Pss),
                    AlgPs384 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Rsa,
                                    HashAlgorithm: HashAlgorithmName.SHA384, RsaPadding: RSASignaturePadding.Pss),
                    AlgPs512 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.Classical, CosePrimitiveKind.Rsa,
                                    HashAlgorithm: HashAlgorithmName.SHA512, RsaPadding: RSASignaturePadding.Pss),

                    AlgMlDsa44 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.PostQuantum, CosePrimitiveKind.MlDsa, MlDsaAlg: MLDsaAlgorithm.MLDsa44),
                    AlgMlDsa65 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.PostQuantum, CosePrimitiveKind.MlDsa, MlDsaAlg: MLDsaAlgorithm.MLDsa65),
                    AlgMlDsa87 => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.PostQuantum, CosePrimitiveKind.MlDsa, MlDsaAlg: MLDsaAlgorithm.MLDsa87),

                    AlgMlDsa44Ed25519Alias => new ResolvedCoseAlgorithm(display, DCCSignatureFamily.HybridComposite, CosePrimitiveKind.CompositeMlDsa,
                                                  CompositeAlg: CompositeMLDsaAlgorithm.MLDsa44WithEd25519),
                    _ => null
                };
                return resolved is not null;
            }

            if (algVal.Kind == CBORValueKind.TextString)
            {
                var profileId = algVal.AsText();
                foreach (var (slhAlg, uri) in DCCSignatureAlgorithms.SlhDsaMappings)
                {
                    if (String.Equals(ExtractUriFragment(uri), profileId, StringComparison.Ordinal))
                    {
                        resolved = new ResolvedCoseAlgorithm(profileId, DCCSignatureFamily.PostQuantum, CosePrimitiveKind.SlhDsa, SlhDsaAlg: slhAlg);
                        return true;
                    }
                }

                foreach (var (compAlg, uri) in DCCSignatureAlgorithms.CompositeMappings)
                {
                    if (String.Equals(ExtractUriFragment(uri), profileId, StringComparison.Ordinal))
                    {
                        resolved = new ResolvedCoseAlgorithm(profileId, DCCSignatureFamily.HybridComposite, CosePrimitiveKind.CompositeMlDsa, CompositeAlg: compAlg);
                        return true;
                    }
                }

                foreach (var (preProfileId, oid, isHashMl) in PreHashProfileMappings)
                {
                    if (String.Equals(preProfileId, profileId, StringComparison.Ordinal))
                    {
                        resolved = new ResolvedCoseAlgorithm(
                            profileId,
                            DCCSignatureFamily.PostQuantum,
                            isHashMl ? CosePrimitiveKind.HashMlDsa : CosePrimitiveKind.HashSlhDsa,
                            PreHashOid: oid);
                        return true;
                    }
                }
            }

            return false;
        }

        private static Boolean? VerifyWithKey(DCCVerificationKey    key,
                                             ResolvedCoseAlgorithm alg,
                                             Byte[]                sigStructureBytes,
                                             Byte[]                signatureBytes)
        {
            try
            {
                switch (alg.Primitive)
                {
                    case CosePrimitiveKind.Ecdsa:
                        if (key.EcdsaKey is not { } ec || !IsMatchingNistCurve(ec, alg.EcdsaCurveOid!, alg.EcdsaKeySize))
                            return null;
                        return ec.VerifyData(sigStructureBytes, signatureBytes, alg.HashAlgorithm, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

                    case CosePrimitiveKind.EdDsa:
                        if (key.EdDsaKey is not { } ed || signatureBytes.Length != ed.SignatureSize)
                            return null;
                        return ed.VerifyData(sigStructureBytes, signatureBytes);

                    case CosePrimitiveKind.Rsa:
                        if (key.RsaKey is not { } rsa)
                            return null;
                        return rsa.VerifyData(sigStructureBytes, signatureBytes, alg.HashAlgorithm, alg.RsaPadding!);

                    case CosePrimitiveKind.MlDsa:
                        if (key.MLDsaKey is not { } mldsa || mldsa.Algorithm != alg.MlDsaAlg)
                            return null;
                        return mldsa.VerifyData(sigStructureBytes, signatureBytes);

                    case CosePrimitiveKind.SlhDsa:
                        if (key.SlhDsaKey is not { } slh || slh.Algorithm != alg.SlhDsaAlg)
                            return null;
                        return slh.VerifyData(sigStructureBytes, signatureBytes);

                    case CosePrimitiveKind.HashMlDsa:
                    case CosePrimitiveKind.HashSlhDsa:
                        if (key.PreHashKey is not { } preHash || !String.Equals(preHash.AlgorithmOid, alg.PreHashOid, StringComparison.Ordinal))
                            return null;
                        return preHash.VerifyData(sigStructureBytes, signatureBytes);

                    case CosePrimitiveKind.CompositeMlDsa:
                        if (key.CompositeKey is not { } comp || comp.Algorithm != alg.CompositeAlg)
                            return null;
                        return comp.VerifyData(sigStructureBytes, signatureBytes);

                    default:
                        return null;
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
        }

        private static Boolean IsMatchingNistCurve(ECDsa ec, String expectedOid, Int32 expectedKeySize)
        {
            if (ec.KeySize != expectedKeySize)
                return false;

            try
            {
                var curve = ec.ExportParameters(false).Curve;
                if (curve.Oid?.FriendlyName is { } friendly && friendly.Contains("brainpool", StringComparison.OrdinalIgnoreCase))
                    return false;

                var oid = curve.Oid?.Value;
                return String.IsNullOrEmpty(oid) || String.Equals(oid, expectedOid, StringComparison.Ordinal);
            }
            catch (CryptographicException)
            {
                return true;
            }
        }

        private static Boolean TryImportSpkiForAlgorithm(Byte[]                                      spkiBytes,
                                                         ResolvedCoseAlgorithm                       alg,
                                                         EmbeddedMcborKeyImporters                   importers,
                                                         [NotNullWhen(true)] out DCCVerificationKey? key,
                                                         out String                                  error)
        {
            key   = null;
            error = String.Empty;

            try
            {
                switch (alg.Primitive)
                {
                    case CosePrimitiveKind.Ecdsa:
                    {
                        var ecdsa = ECDsa.Create();
                        try
                        {
                            ecdsa.ImportSubjectPublicKeyInfo(spkiBytes, out var read);
                            if (read != spkiBytes.Length || !IsMatchingNistCurve(ecdsa, alg.EcdsaCurveOid!, alg.EcdsaKeySize))
                            {
                                ecdsa.Dispose();
                                error = "embedded ECDSA SPKI does not match the required NIST curve.";
                                return false;
                            }
                            key = DCCVerificationKey.CreateOwned(ecdsa: ecdsa);
                            return true;
                        }
                        catch
                        {
                            ecdsa.Dispose();
                            throw;
                        }
                    }

                    case CosePrimitiveKind.EdDsa:
                    {
                        if (importers.EdDsa is null)
                        {
                            error = "Ed25519/Ed448 embedded SPKI verification requires DCC.Portable (use DCCCompositeKey.VerifyEmbeddedMcbor or DCCPortableEdDsa.VerifyEmbeddedMcbor).";
                            return false;
                        }
                        key = DCCVerificationKey.WrapEdDsa(importers.EdDsa(spkiBytes), ownsKey: true);
                        return true;
                    }

                    case CosePrimitiveKind.Rsa:
                    {
                        var rsa = RSA.Create();
                        try
                        {
                            rsa.ImportSubjectPublicKeyInfo(spkiBytes, out var read);
                            if (read != spkiBytes.Length)
                            {
                                rsa.Dispose();
                                error = "embedded RSA SPKI contains trailing data.";
                                return false;
                            }
                            key = DCCVerificationKey.CreateOwned(rsa: rsa);
                            return true;
                        }
                        catch
                        {
                            rsa.Dispose();
                            throw;
                        }
                    }

                    case CosePrimitiveKind.MlDsa:
                    {
                        var mldsa = MLDsa.ImportSubjectPublicKeyInfo(spkiBytes);
                        if (mldsa.Algorithm != alg.MlDsaAlg)
                        {
                            mldsa.Dispose();
                            error = $"embedded ML-DSA SPKI algorithm '{mldsa.Algorithm.Name}' does not match header '{alg.DisplayId}'.";
                            return false;
                        }
                        key = DCCVerificationKey.CreateOwned(mldsa: mldsa);
                        return true;
                    }

                    case CosePrimitiveKind.SlhDsa:
                    {
                        var slh = importers.SlhDsa(spkiBytes);
                        if (slh.Algorithm != alg.SlhDsaAlg)
                        {
                            slh.Dispose();
                            error = $"embedded SLH-DSA SPKI algorithm '{slh.Algorithm.Name}' does not match header '{alg.DisplayId}'.";
                            return false;
                        }
                        key = DCCVerificationKey.CreateOwned(slhdsa: slh);
                        return true;
                    }

                    case CosePrimitiveKind.HashMlDsa:
                    {
                        var hml = importers.HashMLDsa(spkiBytes);
                        if (!String.Equals(hml.AlgorithmOid, alg.PreHashOid, StringComparison.Ordinal))
                        {
                            hml.Dispose();
                            error = $"embedded HashML-DSA SPKI OID '{hml.AlgorithmOid}' does not match header '{alg.DisplayId}'.";
                            return false;
                        }
                        key = DCCVerificationKey.WrapPreHash(hml, ownsKey: true);
                        return true;
                    }

                    case CosePrimitiveKind.HashSlhDsa:
                    {
                        var hslh = importers.HashSlhDsa(spkiBytes);
                        if (!String.Equals(hslh.AlgorithmOid, alg.PreHashOid, StringComparison.Ordinal))
                        {
                            hslh.Dispose();
                            error = $"embedded HashSLH-DSA SPKI OID '{hslh.AlgorithmOid}' does not match header '{alg.DisplayId}'.";
                            return false;
                        }
                        key = DCCVerificationKey.WrapPreHash(hslh, ownsKey: true);
                        return true;
                    }

                    case CosePrimitiveKind.CompositeMlDsa:
                    {
                        var comp = importers.Composite(spkiBytes);
                        if (comp.Algorithm != alg.CompositeAlg)
                        {
                            comp.Dispose();
                            error = $"embedded CompositeMLDsa SPKI algorithm '{comp.Algorithm.Name}' does not match header '{alg.DisplayId}'.";
                            return false;
                        }
                        key = DCCVerificationKey.CreateOwned(composite: comp);
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException)
            {
                error = $"failed to import embedded SPKI public key: {ex.Message}";
                return false;
            }

            error = "unsupported COSE algorithm primitive.";
            return false;
        }

        private static Boolean TryImportAnySpkiKey(Byte[]                                      spki,
                                                   EmbeddedMcborKeyImporters                   importers,
                                                   [NotNullWhen(true)] out DCCVerificationKey? key)
        {
            key = null;

            if (importers.EdDsa is not null)
            {
                try
                {
                    key = DCCVerificationKey.WrapEdDsa(importers.EdDsa(spki), ownsKey: true);
                    return true;
                }
                catch (CryptographicException) { }
            }

            try
            {
                key = DCCVerificationKey.CreateOwned(composite: importers.Composite(spki));
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException) { }

            try
            {
                key = DCCVerificationKey.CreateOwned(slhdsa: importers.SlhDsa(spki));
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException) { }

            return false;
        }

        private static Byte[] EncodeSigStructure(Byte[] bodyProtectedBytes,
                                                 Byte[] signProtectedBytes,
                                                 Byte[] externalAadBytes,
                                                 Byte[] payloadBytes)
            => CBORValue.FromArray([
                   CBORValue.FromText("Signature"),
                   CBORValue.FromBytes(bodyProtectedBytes),
                   CBORValue.FromBytes(signProtectedBytes),
                   CBORValue.FromBytes(externalAadBytes),
                   CBORValue.FromBytes(payloadBytes)
               ]).ToByteArray(CBORWriterOptions.Canonical);

        private static Boolean TryValidateBodyProtected(Byte[] bodyProtectedBytes, out String? error, DCCResourceLimits? limits = null)
        {
            error = null;
            if (bodyProtectedBytes.Length == 0)
            {
                error = "COSE_Sign body_protected header must not be empty.";
                return false;
            }

            CBORValue decoded;
            try
            {
                decoded = (limits ?? DCCResourceLimits.Default).ParseCbor(bodyProtectedBytes);
            }
            catch (CBORException ex)
            {
                error = $"Non-deterministic or malformed COSE_Sign body_protected CBOR: {ex.Message}";
                return false;
            }

            if (decoded.Kind != CBORValueKind.Map)
            {
                error = "COSE_Sign body_protected must decode to a CBOR map.";
                return false;
            }

            var map = decoded.AsMap();
            if (DCCMcborCertificateHeaders.ArePresent(map))
            {
                error = "COSE x5chain and x5t must identify an individual signer.";
                return false;
            }
            if (MapContainsAlgHeader(map))
            {
                error = "COSE_Sign body_protected MUST NOT contain an 'alg' parameter; place 'alg' in per-signer sign_protected.";
                return false;
            }

            if (!TryGetIntKey(map, HeaderLabelContentType, out var ctVal) ||
                ctVal.Kind != CBORValueKind.TextString ||
                !String.Equals(ctVal.AsText(), ContentType, StringComparison.Ordinal))
            {
                error = $"COSE_Sign body_protected must specify content_type (3) = '{ContentType}'.";
                return false;
            }

            return true;
        }

        private static Boolean MapContainsAlgHeader(IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> map)
        {
            foreach (var (k, _) in map)
            {
                if (k.TryGetInt64(out var i) && i == HeaderLabelAlg)
                    return true;
                if (k.Kind == CBORValueKind.TextString && String.Equals(k.AsText(), "alg", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static Boolean TryGetIntKey(IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> map, Int64 targetKey, out CBORValue value)
        {
            foreach (var (k, v) in map)
            {
                if (k.TryGetInt64(out var i) && i == targetKey)
                {
                    value = v;
                    return true;
                }
            }
            value = default!;
            return false;
        }

        private static Boolean TryGetTextKey(IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> map, String targetKey, out CBORValue value)
        {
            foreach (var (k, v) in map)
            {
                if (k.Kind == CBORValueKind.TextString && String.Equals(k.AsText(), targetKey, StringComparison.Ordinal))
                {
                    value = v;
                    return true;
                }
            }
            value = default!;
            return false;
        }

        // Co-signing checks the header binding without authenticating earlier signers.
        private static void CheckExistingCertificateHeaders(CBORValue entry)
        {
            if (entry.Kind != CBORValueKind.Array || entry.AsArray() is not { Count: 3 } parts ||
                parts[0].Kind != CBORValueKind.ByteString || parts[1].Kind != CBORValueKind.Map)
                throw new FormatException("Invalid COSE_Signature entry.");
            CBORValue decoded;
            try
            {
                decoded = DCCResourceLimits.Default.ParseCbor(parts[0].AsBytes());
            }
            catch (CBORException ex)
            {
                throw new FormatException("Malformed protected COSE signer headers.", ex);
            }
            if (decoded.Kind != CBORValueKind.Map)
                throw new FormatException("Expected a protected COSE signer map.");
            var headers = decoded.AsMap();
            var extra   = parts[1].AsMap();
            if (!DCCMcborCertificateHeaders.ArePresent(headers) && !DCCMcborCertificateHeaders.ArePresent(extra))
                return;
            if (!TryGetIntKey(headers, HeaderLabelAlg, out var alg) || !TryResolveCoseAlgorithm(alg, out var resolved))
                throw new FormatException("Missing or unsupported COSE certificate algorithm.");
            if (!DCCMcborCertificateHeaders.TryRead(headers, extra, DCCCertificatePolicy.RequireBindingWhenPresent,
                                                    resolved.Primitive == CosePrimitiveKind.HashMlDsa,
                                                    out var certificate, out _, out var error))
                throw new FormatException(error);
            using (certificate)
            {
                if (certificate is not null && TryGetTextKey(extra, HeaderLabelSpki, out var spki) &&
                    (spki.Kind != CBORValueKind.ByteString ||
                     !certificate.PublicKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(spki.AsBytes())))
                    throw new FormatException("The x5chain leaf does not match the embedded spki.");
            }
        }

        private static String ExtractUriFragment(String uri)
        {
            var idx = uri.LastIndexOf('#');
            return idx >= 0 ? uri[(idx + 1)..] : uri;
        }

        private static String FormatAlgorithmDisplay(CBORValue algVal)
        {
            if (algVal.TryGetInt64(out var i))
                return i.ToString(CultureInfo.InvariantCulture);
            if (algVal.Kind == CBORValueKind.TextString)
                return algVal.AsText();
            return algVal.Kind.ToString();
        }

        private static String FormatKeyId(Byte[] kidBytes)
        {
            try
            {
                var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(kidBytes);
                if (utf8.Length > 0 && !utf8.Any(Char.IsControl))
                    return utf8;
            }
            catch (DecoderFallbackException)
            {
                // Binary kid -> render as lowercase hex
            }

            return Convert.ToHexStringLower(kidBytes);
        }

        #endregion
    }

}
