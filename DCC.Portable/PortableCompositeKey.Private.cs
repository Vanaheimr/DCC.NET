#pragma warning disable SYSLIB5006 // CompositeMLDsa is experimental in .NET 11.

using System.Formats.Asn1;
using System.Security.Cryptography;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Math.EC.Multiplier;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal sealed partial class PortableCompositeKey
    {
        private const Int32 SeedSize = 32;
        private static readonly Asn1Tag NamedCurveTag = new(TagClass.ContextSpecific, 0, isConstructed: true);

        // FromSeed retains its input. Own that array for the lifetime of the key.
        private static PortableCompositeKey CreatePrivate(CompositeProfile profile, ReadOnlySpan<Byte> seed,
                                                           AsymmetricKeyParameter? publicKey,
                                                           AsymmetricKeyParameter? privateKey, RSA? rsa)
        {
            var owned = seed.IsEmpty ? RandomNumberGenerator.GetBytes(SeedSize) : seed.ToArray();
            try
            {
                var sk = MLDsaPrivateKeyParameters.FromSeed(profile.Quantum.Parameters, owned);
                return new(profile, sk.GetPublicKey(), sk, publicKey, privateKey, rsa, owned);
            }
            catch
            {
                CryptographicOperations.ZeroMemory(owned);
                rsa?.Dispose();
                throw;
            }
        }

        internal static PortableCompositeKey ImportPrivate(CompositeProfile profile, ReadOnlyMemory<Byte> source)
        {
            if (source.Length <= SeedSize)
                throw new CryptographicException("Incomplete composite private key.");

            var seed = source.Span[..SeedSize];
            var tail = source[SeedSize..];
            try
            {
                if (profile.RsaBits != 0)
                    return CreatePrivate(profile, seed, null, null, ImportRsa(profile, tail));

                if (profile.Signer == "Ed25519" && tail.Length == Ed25519PrivateKeyParameters.KeySize)
                {
                    var key = new Ed25519PrivateKeyParameters(tail.Span);
                    return CreatePrivate(profile, seed, key.GeneratePublicKey(), key, null);
                }

                if (profile.Signer == "Ed448" && tail.Length == Ed448PrivateKeyParameters.KeySize)
                {
                    var key = new Ed448PrivateKeyParameters(tail.Span);
                    return CreatePrivate(profile, seed, key.GeneratePublicKey(), key, null);
                }

                if (profile.Curve is null)
                    throw new CryptographicException("Invalid EdDSA private key size.");

                var domain = Domain(profile);
                var reader = new AsnReader(tail, AsnEncodingRules.DER);
                var ec = reader.ReadSequence();
                reader.ThrowIfNotEmpty();
                if (ec.ReadInteger() != 1 || !ec.TryReadPrimitiveOctetString(out var scalar) ||
                    scalar.Length != (domain.N.BitLength + 7) / 8)
                    throw new CryptographicException("Invalid EC private key.");

                var parameters = ec.ReadSequence(NamedCurveTag);
                if (parameters.ReadObjectIdentifier() != ECNamedCurveTable.GetOid(profile.Curve).Id)
                    throw new CryptographicException("Composite EC curve mismatch.");
                parameters.ThrowIfNotEmpty();
                ec.ThrowIfNotEmpty();

                var sk = new ECPrivateKeyParameters(new BigInteger(1, scalar.Span), domain);
                var pk = new ECPublicKeyParameters(new FixedPointCombMultiplier().Multiply(domain.G, sk.D), domain);
                return CreatePrivate(profile, seed, pk, sk, null);
            }
            catch (Exception ex) when (ex is AsnContentException or ArgumentException)
            {
                throw new CryptographicException("Invalid composite private key.", ex);
            }
        }

        private static RSA ImportRsa(CompositeProfile profile, ReadOnlyMemory<Byte> source)
        {
            var reader = new AsnReader(source, AsnEncodingRules.DER);
            var sequence = reader.ReadSequence();
            reader.ThrowIfNotEmpty();
            if (sequence.ReadInteger() != 0)
                throw new CryptographicException("Expected a two-prime RSA key.");
            for (var i = 0; i < 8; i++)
                sequence.ReadIntegerBytes();
            sequence.ThrowIfNotEmpty();

            var key = RSA.Create();
            try
            {
                key.ImportRSAPrivateKey(source.Span, out var read);
                if (read != source.Length || key.KeySize != profile.RsaBits)
                    throw new CryptographicException("Composite RSA key size mismatch.");
                return key;
            }
            catch
            {
                key.Dispose();
                throw;
            }
        }

        protected override Int32 ExportCompositeMLDsaPrivateKeyCore(Span<Byte> destination)
        {
            if (privateSeed is null)
                throw new CryptographicException("A private composite key is required.");

            var tail = destination[SeedSize..];
            Int32 written;
            switch (traditionalPrivate)
            {
                case Ed25519PrivateKeyParameters ed25519:
                    ed25519.Encode(tail);
                    written = Ed25519PrivateKeyParameters.KeySize;
                    break;
                case Ed448PrivateKeyParameters ed448:
                    ed448.Encode(tail);
                    written = Ed448PrivateKeyParameters.KeySize;
                    break;
                case ECPrivateKeyParameters ec:
                    written = ExportEc(ec, tail);
                    break;
                default:
                    if (rsa is null || !rsa.TryExportRSAPrivateKey(tail, out written))
                        throw new CryptographicException("Cannot export the RSA component.");
                    break;
            }
            privateSeed.CopyTo(destination);
            return SeedSize + written;
        }

        private Int32 ExportEc(ECPrivateKeyParameters ec, Span<Byte> destination)
        {
            // RFC 10073 requires the RFC 5915 named curve and omits the optional public point.
            Span<Byte> scalar = stackalloc Byte[(ec.Parameters.N.BitLength + 7) / 8];
            var writer = new AsnWriter(AsnEncodingRules.DER, 128);
            try
            {
                scalar.Clear();
                var length = (ec.D.BitLength + 7) / 8;
                ec.D.ToByteArrayUnsigned(scalar[^length..]);
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    writer.WriteOctetString(scalar);
                    using (writer.PushSequence(NamedCurveTag))
                        writer.WriteObjectIdentifier(ECNamedCurveTable.GetOid(profile.Curve).Id);
                }
                return writer.Encode(destination);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(scalar);
                writer.Reset();
            }
        }

        protected override Boolean TryExportPkcs8PrivateKeyCore(Span<Byte> destination, out Int32 bytesWritten)
        {
            var raw = ExportCompositeMLDsaPrivateKey();
            var writer = new AsnWriter(AsnEncodingRules.DER, raw.Length + 32);
            try
            {
                using (writer.PushSequence())
                {
                    writer.WriteInteger(0);
                    using (writer.PushSequence())
                        writer.WriteObjectIdentifier(profile.Oid);
                    writer.WriteOctetString(raw);
                }
                return writer.TryEncode(destination, out bytesWritten);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
                writer.Reset();
            }
        }
    }

}
