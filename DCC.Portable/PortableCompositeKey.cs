#pragma warning disable SYSLIB5006 // CompositeMLDsa is experimental in .NET 11.

using System.Security.Cryptography;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Math.EC.Rfc8032;
using Org.BouncyCastle.Security;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal sealed partial class PortableCompositeKey : CompositeMLDsa
    {
        private readonly CompositeProfile profile;
        private readonly MLDsaPublicKeyParameters quantumPublic;
        private readonly AsymmetricKeyParameter? traditionalPublic;
        private readonly RSA? rsa;
        private MLDsaPrivateKeyParameters? quantumPrivate;
        private readonly Byte[]? privateSeed;
        private AsymmetricKeyParameter? traditionalPrivate;

        private PortableCompositeKey(CompositeProfile profile, MLDsaPublicKeyParameters publicKey,
                                     MLDsaPrivateKeyParameters? privateKey, AsymmetricKeyParameter? traditionalPublic,
                                     AsymmetricKeyParameter? traditionalPrivate, RSA? rsa, Byte[]? privateSeed = null)
            : base(profile.Algorithm)
        {
            this.profile = profile;
            quantumPublic = publicKey;
            quantumPrivate = privateKey;
            this.privateSeed = privateSeed;
            this.traditionalPublic = traditionalPublic;
            this.traditionalPrivate = traditionalPrivate;
            this.rsa = rsa;
        }

        private static ECDomainParameters Domain(CompositeProfile profile)
            => new(ECNamedCurveTable.GetByName(profile.Curve));

        internal static PortableCompositeKey Generate(CompositeProfile profile)
        {
            var random = new SecureRandom();
            if (profile.RsaBits != 0)
                return CreatePrivate(profile, [], null, null, RSA.Create(profile.RsaBits));

            if (profile.Signer == "Ed25519")
            {
                var key = new Ed25519PrivateKeyParameters(random);
                return CreatePrivate(profile, [], key.GeneratePublicKey(), key, null);
            }
            if (profile.Signer == "Ed448")
            {
                var key = new Ed448PrivateKeyParameters(random);
                return CreatePrivate(profile, [], key.GeneratePublicKey(), key, null);
            }

            var ec = new ECKeyPairGenerator();
            ec.Init(new ECKeyGenerationParameters(Domain(profile), random));
            var keys = ec.GenerateKeyPair();
            return CreatePrivate(profile, [], keys.Public, keys.Private, null);
        }

        internal static PortableCompositeKey Import(CompositeProfile profile, Byte[] raw)
        {
            var size = profile.Quantum.PublicSize;
            if (raw.Length <= size)
                throw new CryptographicException("Incomplete composite public key.");

            var pk = MLDsaPublicKeyParameters.FromEncoding(profile.Quantum.Parameters, raw[..size]);
            var tail = raw.AsSpan(size);
            if (profile.RsaBits != 0)
            {
                var key = RSA.Create();
                try
                {
                    key.ImportRSAPublicKey(tail, out var read);
                    if (read != tail.Length || key.KeySize != profile.RsaBits || !tail.SequenceEqual(key.ExportRSAPublicKey()))
                        throw new CryptographicException("Invalid composite RSA public key.");
                    return new(profile, pk, null, null, null, key);
                }
                catch
                {
                    key.Dispose();
                    throw;
                }
            }

            try
            {
                AsymmetricKeyParameter traditional = profile.Signer switch
                {
                    "Ed25519" when tail.Length == 32 && Ed25519.ValidatePublicKeyFull(tail)
                        => new Ed25519PublicKeyParameters(tail),
                    "Ed448" when tail.Length == 57 && Ed448.ValidatePublicKeyFull(tail)
                        => new Ed448PublicKeyParameters(tail),
                    _ when profile.Curve is not null && tail[0] == 4 => ImportPoint(profile, tail),
                    _ => throw new CryptographicException("Invalid traditional public key.")
                };
                return new(profile, pk, null, traditional, null, null);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                throw new CryptographicException("Invalid composite public key.", ex);
            }
        }

        private static ECPublicKeyParameters ImportPoint(CompositeProfile profile, ReadOnlySpan<Byte> point)
        {
            var domain = Domain(profile);
            return new ECPublicKeyParameters(domain.Curve.DecodePoint(point), domain);
        }

        protected override Int32 ExportCompositeMLDsaPublicKeyCore(Span<Byte> destination)
        {
            var traditional = traditionalPublic switch
            {
                Ed25519PublicKeyParameters key => key.GetEncoded(),
                Ed448PublicKeyParameters key   => key.GetEncoded(),
                ECPublicKeyParameters key      => key.Q.GetEncoded(false),
                _                              => rsa!.ExportRSAPublicKey()
            };
            var pq = quantumPublic.GetEncoded();
            pq.CopyTo(destination);
            traditional.CopyTo(destination[pq.Length..]);
            return pq.Length + traditional.Length;
        }

        private Byte[] Representative(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context)
        {
            Byte[] hash;
            if (profile.Signer == "Ed448")
            {
                var shake = new ShakeDigest(256);
                shake.BlockUpdate(data);
                hash = new Byte[64];
                shake.OutputFinal(hash, 0, hash.Length);
            }
            else
                hash = profile.Label.EndsWith("-SHA256", StringComparison.Ordinal) ? SHA256.HashData(data) : SHA512.HashData(data);

            return [.. "CompositeAlgorithmSignatures2025"u8, .. profile.Domain, checked((Byte) context.Length), .. context, .. hash];
        }

        private MLDsaSigner QuantumSigner(MLDsaKeyParameters key, Byte[] message)
        {
            var signer = new MLDsaSigner(profile.Quantum.Parameters, deterministic: false);
            signer.Init(key.IsPrivate, new ParametersWithContext(key, profile.Domain));
            signer.BlockUpdate(message);
            return signer;
        }

        private ISigner TraditionalSigner(AsymmetricKeyParameter key, Byte[] message)
        {
            var signer = SignerUtilities.GetSigner(profile.Signer);
            signer.Init(key.IsPrivate, key);
            signer.BlockUpdate(message, 0, message.Length);
            return signer;
        }

        protected override Int32 SignDataCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context, Span<Byte> destination)
        {
            if (quantumPrivate is null)
                throw new CryptographicException("A private composite key is required.");

            var message = Representative(data, context);
            var pq = QuantumSigner(quantumPrivate, message).GenerateSignature();
            var traditional = rsa is null
                                  ? TraditionalSigner(traditionalPrivate!, message).GenerateSignature()
                                  : rsa.SignData(message, profile.RsaHash, profile.Padding);
            pq.CopyTo(destination);
            traditional.CopyTo(destination[pq.Length..]);
            return pq.Length + traditional.Length;
        }

        protected override Boolean VerifyDataCore(ReadOnlySpan<Byte> data, ReadOnlySpan<Byte> context, ReadOnlySpan<Byte> signature)
        {
            var size = profile.Quantum.SignatureSize;
            if (signature.Length <= size)
                return false;

            var message = Representative(data, context);
            if (!QuantumSigner(quantumPublic, message).VerifySignature(signature[..size].ToArray()))
                return false;

            var traditional = signature[size..];
            return rsa is null
                       ? TraditionalSigner(traditionalPublic!, message).VerifySignature(traditional.ToArray())
                       : rsa.VerifyData(message, traditional, profile.RsaHash, profile.Padding);
        }

        protected override void Dispose(Boolean disposing)
        {
            if (disposing)
            {
                rsa?.Dispose();
                CryptographicOperations.ZeroMemory(privateSeed);
                quantumPrivate = null;
                traditionalPrivate = null;
            }
            base.Dispose(disposing);
        }
    }

}
