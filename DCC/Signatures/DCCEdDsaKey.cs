using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// RFC 8032 / RFC 8410 Edwards-curve Digital Signature Algorithm parameter set (<c>Ed25519</c> or <c>Ed448</c>).
    /// </summary>
    public enum DCCEdDsaAlgorithm : Byte
    {
        /// <summary>Ed25519 (<c>1.3.101.112</c>, 32-byte public key, 64-byte signature).</summary>
        Ed25519 = 0,

        /// <summary>Ed448 (<c>1.3.101.113</c>, 57-byte public key, 114-byte signature).</summary>
        Ed448 = 1
    }

    /// <summary>
    /// Abstract Edwards-curve Digital Signature Algorithm (<c>Ed25519</c> / <c>Ed448</c>, COSE <c>alg = -8</c>) key
    /// for signing and verifying XMLDSig and <c>mCBOR-DCC</c> (<c>COSE_Sign</c>) documents without adding third-party dependencies to core <c>DCC</c>.
    /// Concrete portable implementations are provided in <c>org.GraphDefined.Vanaheimr.DCC.Portable</c>.
    /// </summary>
    public abstract class DCCEdDsaKey : IDisposable
    {
        /// <summary>RFC 8410 OID for <c>Ed25519</c> (<c>1.3.101.112</c>).</summary>
        public const String Ed25519Oid = "1.3.101.112";

        /// <summary>RFC 8410 OID for <c>Ed448</c> (<c>1.3.101.113</c>).</summary>
        public const String Ed448Oid = "1.3.101.113";

        private Boolean disposed;

        /// <summary>Initializes a new <see cref="DCCEdDsaKey"/> instance.</summary>
        protected DCCEdDsaKey(DCCEdDsaAlgorithm algorithm)
        {
            Algorithm        = algorithm;
            AlgorithmOid     = algorithm == DCCEdDsaAlgorithm.Ed25519 ? Ed25519Oid : Ed448Oid;
            PublicKeySize    = algorithm == DCCEdDsaAlgorithm.Ed25519 ? 32 : 57;
            PrivateKeySize   = algorithm == DCCEdDsaAlgorithm.Ed25519 ? 32 : 57;
            SignatureSize    = algorithm == DCCEdDsaAlgorithm.Ed25519 ? 64 : 114;
        }

        /// <summary>Gets the EdDSA curve/algorithm (<see cref="DCCEdDsaAlgorithm.Ed25519"/> or <see cref="DCCEdDsaAlgorithm.Ed448"/>).</summary>
        public DCCEdDsaAlgorithm Algorithm { get; }

        /// <summary>Gets the RFC 8410 OID string (<c>1.3.101.112</c> or <c>1.3.101.113</c>).</summary>
        public String AlgorithmOid { get; }

        /// <summary>Gets the raw public key size in bytes (<c>32</c> or <c>57</c>).</summary>
        public Int32 PublicKeySize { get; }

        /// <summary>Gets the raw private seed size in bytes (<c>32</c> or <c>57</c>).</summary>
        public Int32 PrivateKeySize { get; }

        /// <summary>Gets the RFC 8032 signature size in bytes (<c>64</c> or <c>114</c>).</summary>
        public Int32 SignatureSize { get; }

        /// <summary>Exports the raw RFC 8032 public key bytes.</summary>
        public Byte[] ExportRawPublicKey()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return ExportPublicKeyCore();
        }

        /// <summary>Exports the raw RFC 8032 private key bytes. Clear the returned buffer after use.</summary>
        public Byte[] ExportRawPrivateKey()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return ExportPrivateKeyCore();
        }

        /// <summary>Exports an RFC 8410 DER <c>SubjectPublicKeyInfo</c> structure (with absent parameters).</summary>
        public Byte[] ExportSubjectPublicKeyInfo()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                    writer.WriteObjectIdentifier(AlgorithmOid);
                writer.WriteBitString(ExportPublicKeyCore());
            }
            return writer.Encode();
        }

        /// <summary>Exports an RFC 8410 unencrypted PKCS#8 <c>OneAsymmetricKey</c> DER structure.</summary>
        public Byte[] ExportPkcs8PrivateKey()
        {
            var raw = ExportRawPrivateKey();
            var innerWriter = new AsnWriter(AsnEncodingRules.DER);
            try
            {
                innerWriter.WriteOctetString(raw);
                var curvePrivateKey = innerWriter.Encode();
                try
                {
                    return new Pkcs8PrivateKeyInfo(new Oid(AlgorithmOid), null, curvePrivateKey, skipCopies: true).Encode();
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(curvePrivateKey);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
            }
        }

        /// <summary>Computes a pure RFC 8032 EdDSA signature over <paramref name="data"/>.</summary>
        public Byte[] SignData(ReadOnlySpan<Byte> data)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return SignCore(data);
        }

        /// <summary>Verifies a pure RFC 8032 EdDSA <paramref name="signature"/> over <paramref name="data"/>.</summary>
        public Boolean VerifyData(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return signature.Length == SignatureSize && VerifyCore(data, signature);
        }

        internal static (DCCEdDsaAlgorithm Algorithm, Byte[] RawPublicKey) ParseSubjectPublicKeyInfo(ReadOnlyMemory<Byte> source)
        {
            try
            {
                var reader = new AsnReader(source, AsnEncodingRules.DER);
                var seq    = reader.ReadSequence();
                reader.ThrowIfNotEmpty();

                var algId = seq.ReadSequence();
                var oid   = algId.ReadObjectIdentifier();
                algId.ThrowIfNotEmpty();

                var alg = oid switch
                {
                    Ed25519Oid => DCCEdDsaAlgorithm.Ed25519,
                    Ed448Oid   => DCCEdDsaAlgorithm.Ed448,
                    _          => throw new CryptographicException($"OID '{oid}' is not an RFC 8410 Ed25519 or Ed448 public key.")
                };

                var raw      = seq.ReadBitString(out var unused);
                var expected = alg == DCCEdDsaAlgorithm.Ed25519 ? 32 : 57;
                seq.ThrowIfNotEmpty();

                if (unused != 0 || raw.Length != expected)
                    throw new CryptographicException("Invalid RFC 8410 EdDSA public key length.");

                return (alg, raw);
            }
            catch (AsnContentException ex)
            {
                throw new CryptographicException("Invalid RFC 8410 EdDSA SubjectPublicKeyInfo.", ex);
            }
        }

        /// <summary>Exports the raw public key bytes.</summary>
        protected abstract Byte[] ExportPublicKeyCore();

        /// <summary>Exports the raw private key bytes.</summary>
        protected abstract Byte[] ExportPrivateKeyCore();

        /// <summary>Computes a pure EdDSA signature.</summary>
        protected abstract Byte[] SignCore(ReadOnlySpan<Byte> data);

        /// <summary>Verifies a pure EdDSA signature.</summary>
        protected abstract Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature);

        /// <inheritdoc />
        public void Dispose()
        {
            if (!disposed)
            {
                disposed = true;
                Dispose(true);
            }
            GC.SuppressFinalize(this);
        }

        /// <summary>Releases key material owned by the derived implementation.</summary>
        protected abstract void Dispose(Boolean disposing);
    }

}
