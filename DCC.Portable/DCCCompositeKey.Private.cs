#pragma warning disable SYSLIB5006 // CompositeMLDsa is experimental in .NET 11.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace org.GraphDefined.Vanaheimr.DCC
{

    public static partial class DCCCompositeKey
    {
        /// <summary>Imports an RFC 10073 private key. The raw format does not identify its algorithm.</summary>
        public static CompositeMLDsa ImportCompositeMLDsaPrivateKey(CompositeMLDsaAlgorithm algorithm,
                                                                   ReadOnlyMemory<Byte> source,
                                                                   CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
            => ResolveProvider(algorithm, provider) == CompositeSignatureProvider.DotNet
                   ? CompositeMLDsa.ImportCompositeMLDsaPrivateKey(algorithm, source.Span)
                   : PortableCompositeKey.ImportPrivate(CompositeProfile.ForAlgorithm(algorithm), source);

        /// <summary>Imports a single PKCS#8 private key. The caller retains ownership of the plaintext buffer.</summary>
        public static CompositeMLDsa ImportPkcs8PrivateKey(ReadOnlyMemory<Byte> source,
                                                         CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
        {
            var info = Pkcs8PrivateKeyInfo.Decode(source, out var read, skipCopy: true);
            return ImportPrivateInfo(info, read == source.Length, provider);
        }

        /// <summary>Decrypts and imports a single encrypted PKCS#8 private key using a character password.</summary>
        public static CompositeMLDsa ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Char> password,
                                                                   ReadOnlyMemory<Byte> source,
                                                                   CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
        {
            var info = Pkcs8PrivateKeyInfo.DecryptAndDecode(password, source, out var read);
            return ImportDecrypted(info, read == source.Length, provider);
        }

        /// <summary>Decrypts and imports a single encrypted PKCS#8 private key using a byte password.</summary>
        public static CompositeMLDsa ImportEncryptedPkcs8PrivateKey(ReadOnlySpan<Byte> passwordBytes,
                                                                   ReadOnlyMemory<Byte> source,
                                                                   CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
        {
            var info = Pkcs8PrivateKeyInfo.DecryptAndDecode(passwordBytes, source, out var read);
            return ImportDecrypted(info, read == source.Length, provider);
        }

        private static CompositeMLDsa ImportPrivateInfo(Pkcs8PrivateKeyInfo info, Boolean complete,
                                                       CompositeSignatureProvider provider)
        {
            if (!complete || info.AlgorithmParameters.HasValue || info.AlgorithmId.Value is not { } oid)
                throw new CryptographicException("Expected one composite PKCS#8 key with absent parameters.");

            return ImportCompositeMLDsaPrivateKey(CompositeProfile.ForOid(oid).Algorithm, info.PrivateKeyBytes, provider);
        }

        private static CompositeMLDsa ImportDecrypted(Pkcs8PrivateKeyInfo info, Boolean complete,
                                                     CompositeSignatureProvider provider)
        {
            try
            {
                return ImportPrivateInfo(info, complete, provider);
            }
            finally
            {
                // Only the decrypted buffer belongs to us. Never clear a caller's PKCS#8 input.
                if (MemoryMarshal.TryGetArray(info.PrivateKeyBytes, out var bytes))
                    CryptographicOperations.ZeroMemory(bytes.AsSpan());
            }
        }

        /// <summary>Imports a single unencrypted PKCS#8 PRIVATE KEY PEM block.</summary>
        public static CompositeMLDsa ImportFromPem(ReadOnlySpan<Char> pem,
                                                  CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
        {
            var decoded = DecodePem(pem, "PRIVATE KEY");
            try
            {
                return ImportPkcs8PrivateKey(decoded, provider);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(decoded);
            }
        }

        /// <summary>Imports a single ENCRYPTED PRIVATE KEY PEM block using a character password.</summary>
        public static CompositeMLDsa ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Char> password,
                                                           CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
            => ImportEncryptedPkcs8PrivateKey(password, DecodePem(pem, "ENCRYPTED PRIVATE KEY"), provider);

        /// <summary>Imports a single ENCRYPTED PRIVATE KEY PEM block using a byte password.</summary>
        public static CompositeMLDsa ImportFromEncryptedPem(ReadOnlySpan<Char> pem, ReadOnlySpan<Byte> passwordBytes,
                                                           CompositeSignatureProvider provider = CompositeSignatureProvider.Auto)
            => ImportEncryptedPkcs8PrivateKey(passwordBytes, DecodePem(pem, "ENCRYPTED PRIVATE KEY"), provider);

        private static Byte[] DecodePem(ReadOnlySpan<Char> pem, String label)
        {
            pem = pem.Trim();
            if (!PemEncoding.TryFind(pem, out var fields) || !pem[fields.Label].SequenceEqual(label) ||
                pem[fields.Location].Length != pem.Length)
                throw new CryptographicException($"Expected one {label} block.");

            var der = new Byte[fields.DecodedDataLength];
            if (Convert.TryFromBase64Chars(pem[fields.Base64Data], der, out var written) && written == der.Length)
                return der;

            CryptographicOperations.ZeroMemory(der);
            throw new CryptographicException("Invalid PEM data.");
        }
    }

}
