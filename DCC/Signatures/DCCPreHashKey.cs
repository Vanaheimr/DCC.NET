using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>A key bound to a single NIST prehash signature profile.</summary>
    /// <remarks>SignData and VerifyData take the original message. The provider performs the prehash exactly once.</remarks>
    public abstract class DCCPreHashKey : IDisposable
    {
        private Boolean disposed;
        private readonly Int32 signatureSize;

        internal DCCPreHashKey(String oid, Int32 signatureSize)
        {
            AlgorithmOid = oid;
            SignatureUri = "urn:oid:" + oid;
            this.signatureSize = signatureSize;
        }

        /// <summary>The NIST algorithm identifier for the signature and its public key.</summary>
        public String AlgorithmOid { get; }

        internal String SignatureUri { get; }

        internal static (String Oid, Byte[] PublicKey) ReadSpki(ReadOnlyMemory<Byte> source)
        {
            try
            {
                var reader = new AsnReader(source, AsnEncodingRules.DER);
                var sequence = reader.ReadSequence();
                reader.ThrowIfNotEmpty();
                var identifier = sequence.ReadSequence();
                var oid = identifier.ReadObjectIdentifier();
                identifier.ThrowIfNotEmpty();
                var raw = sequence.ReadBitString(out var unused);
                sequence.ThrowIfNotEmpty();
                if (unused != 0)
                    throw new CryptographicException("Expected a byte-aligned public key.");
                return (oid, raw);
            }
            catch (AsnContentException ex)
            {
                throw new CryptographicException("Invalid prehash SubjectPublicKeyInfo.", ex);
            }
        }

        /// <summary>Exports a DER SubjectPublicKeyInfo with absent parameters and a prehash OID.</summary>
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

        /// <summary>Signs the message with an optional FIPS 204 or 205 context of at most 255 octets.</summary>
        public Byte[] SignData(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(context.Length, Byte.MaxValue, nameof(context));
            return SignCore(data, context);
        }

        /// <summary>Verifies a signature over the original message with the same context.</summary>
        public Boolean VerifyData(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return context.Length <= Byte.MaxValue && signature.Length == signatureSize &&
                   VerifyCore(data, signature, context);
        }

        /// <summary>Exports a raw SLH-DSA private key or the 32-byte ML-DSA seed. Clear the result after use.</summary>
        public Byte[] ExportRawPrivateKey()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return ExportPrivateKeyCore();
        }

        internal abstract Byte[] ExportPrivateKeyCore();

        internal virtual Byte[] ExportPrivatePayload() => ExportRawPrivateKey();

        private Pkcs8PrivateKeyInfo PrivateInfo(Byte[] payload)
            => new(new Oid(AlgorithmOid), null, payload, skipCopies: true);

        /// <summary>Exports a plaintext PKCS#8 private key. Clear the result after use.</summary>
        public Byte[] ExportPkcs8PrivateKey()
        {
            var payload = ExportPrivatePayload();
            try { return PrivateInfo(payload).Encode(); }
            finally { CryptographicOperations.ZeroMemory(payload); }
        }

        /// <summary>Exports PKCS#8 protected by a character password.</summary>
        public Byte[] ExportEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password, PbeParameters pbeParameters)
        {
            var payload = ExportPrivatePayload();
            try { return PrivateInfo(payload).Encrypt(password, pbeParameters); }
            finally { CryptographicOperations.ZeroMemory(payload); }
        }

        /// <summary>Exports PKCS#8 protected by a byte password.</summary>
        public Byte[] ExportEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes, PbeParameters pbeParameters)
        {
            var payload = ExportPrivatePayload();
            try { return PrivateInfo(payload).Encrypt(passwordBytes, pbeParameters); }
            finally { CryptographicOperations.ZeroMemory(payload); }
        }

        /// <summary>Exports a plaintext PRIVATE KEY PEM block. The returned string cannot be cleared.</summary>
        public String ExportPkcs8PrivateKeyPem()
        {
            var der = ExportPkcs8PrivateKey();
            try { return PemEncoding.WriteString("PRIVATE KEY", der); }
            finally { CryptographicOperations.ZeroMemory(der); }
        }

        /// <summary>Exports an ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public String ExportEncryptedPkcs8PrivateKeyPem(ReadOnlySpan<Char> password, PbeParameters pbeParameters)
            => PemEncoding.WriteString("ENCRYPTED PRIVATE KEY", ExportEncryptedPkcs8PrivateKey(password, pbeParameters));

        /// <summary>Exports an ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public String ExportEncryptedPkcs8PrivateKeyPem(ReadOnlySpan<Byte> passwordBytes, PbeParameters pbeParameters)
            => PemEncoding.WriteString("ENCRYPTED PRIVATE KEY", ExportEncryptedPkcs8PrivateKey(passwordBytes, pbeParameters));

        internal abstract Byte[] ExportPublicKeyCore();
        internal abstract Byte[] SignCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context);
        internal abstract Boolean VerifyCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> signature, ReadOnlySpan<Byte> context);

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

        /// <summary>Releases provider-owned key material.</summary>
        protected abstract void Dispose(Boolean disposing);
    }

}
