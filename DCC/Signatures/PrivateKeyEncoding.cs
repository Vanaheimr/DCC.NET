using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace org.GraphDefined.Vanaheimr.DCC
{

    // Only ephemeral internal buffers are cleared here. Importers must copy any data they retain.
    internal static class PrivateKeyEncoding
    {
        internal delegate T Importer<T>(String oid, ReadOnlySpan<Byte> payload);

        internal static T Import<T>(ReadOnlyMemory<Byte> source, Importer<T> importer)
        {
            var info = Pkcs8PrivateKeyInfo.Decode(source, out var read, skipCopy: true);
            return ImportInfo(info, read == source.Length, importer);
        }

        internal static T Decrypt<T>(ReadOnlySpan<Char> password, ReadOnlyMemory<Byte> source, Importer<T> importer)
        {
            var info = Pkcs8PrivateKeyInfo.DecryptAndDecode(password, source, out var read);
            return ImportDecrypted(info, read == source.Length, importer);
        }

        internal static T Decrypt<T>(ReadOnlySpan<Byte> passwordBytes, ReadOnlyMemory<Byte> source, Importer<T> importer)
        {
            var info = Pkcs8PrivateKeyInfo.DecryptAndDecode(passwordBytes, source, out var read);
            return ImportDecrypted(info, read == source.Length, importer);
        }

        private static T ImportDecrypted<T>(Pkcs8PrivateKeyInfo info, Boolean complete, Importer<T> importer)
        {
            try
            {
                return ImportInfo(info, complete, importer);
            }
            finally
            {
                if (MemoryMarshal.TryGetArray(info.PrivateKeyBytes, out var bytes))
                    CryptographicOperations.ZeroMemory(bytes.AsSpan());
            }
        }

        private static T ImportInfo<T>(Pkcs8PrivateKeyInfo info, Boolean complete, Importer<T> importer)
        {
            if (!complete || info.AlgorithmParameters.HasValue || info.AlgorithmId.Value is not { } oid)
                throw new CryptographicException("Expected one PKCS#8 private key with absent algorithm parameters.");
            return importer(oid, info.PrivateKeyBytes.Span);
        }

        internal static T ImportPem<T>(ReadOnlySpan<Char> pem, Importer<T> importer)
        {
            var der = DecodePem(pem, "PRIVATE KEY");
            try
            {
                return Import(der, importer);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(der);
            }
        }

        internal static Byte[] EncryptedPem(ReadOnlySpan<Char> pem) => DecodePem(pem, "ENCRYPTED PRIVATE KEY");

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
