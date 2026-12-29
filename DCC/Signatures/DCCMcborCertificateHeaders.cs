using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Selects how a <c>COSE_Signature</c> binds the X.509 certificate of its signer (RFC 9360 section 2).
    /// </summary>
    public enum DCCCertificateBinding : Byte
    {
        /// <summary>Signs the certificate itself as <c>x5chain</c> (label <c>33</c>) in the protected signer header.</summary>
        X5Chain = 0,

        /// <summary>
        /// Signs a SHA-256 thumbprint of the leaf certificate as <c>x5t</c> (label <c>34</c>) in the protected signer header
        /// and carries the certificate chain in the unprotected signer header.
        /// </summary>
        X5T = 1
    }

    /// <summary>
    /// Selects which X.509 certificates are accepted when verifying a signed <c>mCBOR-DCC</c> document.
    /// A bound certificate alone does not establish trust. Its certification path, validity period and
    /// revocation status remain the caller's responsibility.
    /// </summary>
    public enum DCCCertificatePolicy : Byte
    {
        /// <summary>Accepts signatures without a certificate. Every certificate present must be bound by its signature.</summary>
        RequireBindingWhenPresent = 0,

        /// <summary>Requires a bound certificate on every signature.</summary>
        RequireBoundCertificate = 1,

        /// <summary>
        /// Also accepts the older form with an unsigned <c>x5chain</c>, as a public key hint only. Anyone can replace such
        /// a certificate by another one for the same key. Its subject is therefore not reported as the signer.
        /// </summary>
        AllowUnboundCertificate = 2
    }

    /// <summary>Writes and checks the RFC 9360 certificate headers of a <c>COSE_Signature</c>.</summary>
    internal static class DCCMcborCertificateHeaders
    {
        private const Int64 X5Chain   = 33;
        private const Int64 X5T       = 34;

        // IANA COSE hash algorithm identifiers (RFC 9054)
        private const Int64 AlgSha256 = -16;
        private const Int64 AlgSha384 = -43;
        private const Int64 AlgSha512 = -44;

        /// <summary>Adds the certificate headers of <paramref name="credential"/> to a new signer.</summary>
        internal static void Add(DCCSigningCredential                          credential,
                                 Byte[]                                        spkiBytes,
                                 ICollection<KeyValuePair<CBORValue, CBORValue>> protectedEntries,
                                 ICollection<KeyValuePair<CBORValue, CBORValue>> unprotectedEntries,
                                 IEnumerable<X509Certificate2>?                issuers = null)
        {
            if (credential.Certificate is not { } leaf)
                return;

            if (!leaf.PublicKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(spkiBytes))
                throw new ArgumentException("The public key of the X.509 certificate does not match the signing key.", nameof(credential));

            var leafDer   = leaf.RawData;
            var chainList = new List<CBORValue> { CBORValue.FromBytes(leafDer) };
            if (issuers is not null)
            {
                foreach (var issuer in issuers)
                {
                    ArgumentNullException.ThrowIfNull(issuer);
                    chainList.Add(CBORValue.FromBytes(issuer.RawData));
                }
            }

            var chainValue = chainList.Count == 1 ? chainList[0] : CBORValue.FromArray(chainList);
            var chainPair  = KeyValuePair.Create(CBORValue.FromInt64(X5Chain), chainValue);

            switch (credential.CertificateBinding)
            {
                case DCCCertificateBinding.X5Chain:
                    protectedEntries.Add(chainPair);
                    break;

                case DCCCertificateBinding.X5T:
                    protectedEntries.Add(new(CBORValue.FromInt64(X5T),
                                             CBORValue.FromArray([
                                                 CBORValue.FromInt64(AlgSha256),
                                                 CBORValue.FromBytes(SHA256.HashData(leafDer))
                                             ])));
                    unprotectedEntries.Add(chainPair);
                    break;

                default:
                    throw new ArgumentException($"Unsupported certificate binding '{credential.CertificateBinding}'.", nameof(credential));
            }
        }

        /// <summary>Detects certificate headers in the shared COSE_Sign headers, which cannot identify a signer.</summary>
        internal static Boolean ArePresent(IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> headers)
            => TryGet(headers, X5Chain, out _) || TryGet(headers, X5T, out _);

        /// <summary>
        /// Reads the leaf certificate of a signer and checks its binding against the original DER bytes.
        /// Succeeds with a <c>null</c> certificate when none is present and <paramref name="policy"/> permits that.
        /// </summary>
        internal static Boolean TryRead(IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> protectedHeader,
                                        IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> unprotectedHeader,
                                        DCCCertificatePolicy                              policy,
                                        Boolean                                           hashMlDsa,
                                        out X509Certificate2?                             leaf,
                                        out DCCCertificateBinding?                        binding,
                                        [NotNullWhen(false)] out String?                  error)
        {
            leaf    = null;
            binding = null;
            error   = null;

            var hasBoundChain = TryGet(protectedHeader,   X5Chain, out var chain);
            var hasThumbprint = TryGet(protectedHeader,   X5T,     out var thumbprint);
            var hasLooseChain = TryGet(unprotectedHeader, X5Chain, out var looseChain);

            if (TryGet(unprotectedHeader, X5T, out _))
            {
                error = "COSE 'x5t' (label 34) must not appear in the unprotected header.";
                return false;
            }

            if (hasBoundChain && hasLooseChain)
            {
                error = "COSE 'x5chain' (label 33) must not appear in both signer headers.";
                return false;
            }

            if (!hasBoundChain && !hasLooseChain)
            {
                if (hasThumbprint)
                    error = "COSE 'x5t' (label 34) requires an inline 'x5chain' (label 33).";
                else if (policy == DCCCertificatePolicy.RequireBoundCertificate)
                    error = "an X.509 certificate bound by the signature is required.";
                return error is null;
            }

            if (hashMlDsa)
            {
                error = "HashML-DSA is excluded from X.509 / PKIX x5chain per RFC 9881 §8.3.";
                return false;
            }

            if (!hasBoundChain && !hasThumbprint && policy != DCCCertificatePolicy.AllowUnboundCertificate)
            {
                error = "unprotected COSE 'x5chain' (label 33) is not bound by the signature. A protected 'x5t' (label 34) is required.";
                return false;
            }

            var value = hasBoundChain ? chain : looseChain;
            IReadOnlyList<CBORValue> items = value.Kind == CBORValueKind.Array ? value.AsArray() : [value];
            if (items.Count == 0 || items.Any(item => item.Kind != CBORValueKind.ByteString))
            {
                error = "COSE 'x5chain' (label 33) must be a DER byte string or a non-empty array of DER byte strings.";
                return false;
            }

            var leafDer = items[0].AsBytes();
            if (hasThumbprint && !IsMatchingThumbprint(thumbprint, leafDer))
            {
                error = "COSE 'x5t' (label 34) must match the 'x5chain' leaf using SHA-256, SHA-384 or SHA-512.";
                return false;
            }

            try
            {
                for (var i = 1; i < items.Count; i++)
                {
                    using var issuer = LoadDer(items[i].AsBytes());
                }

                leaf    = LoadDer(leafDer);
                binding = hasBoundChain ? DCCCertificateBinding.X5Chain
                        : hasThumbprint ? DCCCertificateBinding.X5T
                        : null;
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                error = $"Invalid X.509 certificate in COSE 'x5chain': {ex.Message}";
                return false;
            }
        }

        private static X509Certificate2 LoadDer(Byte[] der)
        {
            var certificate = X509CertificateLoader.LoadCertificate(der);
            // The loader also accepts PEM. Only the exact DER bytes may stand for a signed certificate.
            if (certificate.RawDataMemory.Span.SequenceEqual(der))
                return certificate;

            certificate.Dispose();
            throw new CryptographicException("Expected exactly one DER certificate per entry.");
        }

        private static Boolean IsMatchingThumbprint(CBORValue thumbprint, Byte[] leafDer)
        {
            if (thumbprint.Kind != CBORValueKind.Array ||
                thumbprint.AsArray() is not { Count: 2 } parts ||
                !parts[0].TryGetInt64(out var algorithm) ||
                parts[1].Kind != CBORValueKind.ByteString)
            {
                return false;
            }

            var digest = parts[1].AsBytes();
            return algorithm switch
            {
                AlgSha256 => CryptographicOperations.FixedTimeEquals(digest, SHA256.HashData(leafDer)),
                AlgSha384 => CryptographicOperations.FixedTimeEquals(digest, SHA384.HashData(leafDer)),
                AlgSha512 => CryptographicOperations.FixedTimeEquals(digest, SHA512.HashData(leafDer)),
                _         => false
            };
        }

        private static Boolean TryGet(IReadOnlyList<KeyValuePair<CBORValue, CBORValue>> map, Int64 label, out CBORValue value)
        {
            foreach (var (k, v) in map)
            {
                if (k.TryGetInt64(out var i) && i == label)
                {
                    value = v;
                    return true;
                }
            }
            value = default!;
            return false;
        }
    }

}
