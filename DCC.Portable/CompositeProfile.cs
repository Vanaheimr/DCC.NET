#pragma warning disable SYSLIB5006 // CompositeMLDsa is experimental in .NET 11.

using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Parameters;
using Alg = System.Security.Cryptography.CompositeMLDsaAlgorithm;

namespace org.GraphDefined.Vanaheimr.DCC
{

    internal sealed record QuantumComponent(MLDsaParameters Parameters, Int32 PublicSize, Int32 SignatureSize);

    internal sealed record CompositeProfile(Alg Algorithm, Int32 Arc, String Label, QuantumComponent Quantum,
                                            Int32 RsaBits = 0, Boolean Pss = false, String? Signer = null, String? Curve = null)
    {
        internal Byte[] Domain { get; } = Encoding.ASCII.GetBytes("COMPSIG-" + Label);
        internal String Oid { get; } = FormattableString.Invariant($"1.3.6.1.5.5.7.6.{Arc}");
        internal HashAlgorithmName RsaHash => RsaBits == 4096 ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA256;
        internal RSASignaturePadding Padding => Pss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;

        private static readonly QuantumComponent Level44 = new(MLDsaParameters.ml_dsa_44, 1312, 2420);
        private static readonly QuantumComponent Level65 = new(MLDsaParameters.ml_dsa_65, 1952, 3309);
        private static readonly QuantumComponent Level87 = new(MLDsaParameters.ml_dsa_87, 2592, 4627);

        // RFC 10073 labels are case sensitive. In particular the Brainpool labels differ from .NET algorithm names.
        private static readonly CompositeProfile[] Profiles =
        [
            new(Alg.MLDsa44WithRSA2048Pss, 37, "MLDSA44-RSA2048-PSS-SHA256", Level44, RsaBits: 2048, Pss: true),
            new(Alg.MLDsa44WithRSA2048Pkcs15, 38, "MLDSA44-RSA2048-PKCS15-SHA256", Level44, RsaBits: 2048, Pss: false),
            new(Alg.MLDsa44WithEd25519, 39, "MLDSA44-Ed25519-SHA512", Level44, Signer: "Ed25519"),
            new(Alg.MLDsa44WithECDsaP256, 40, "MLDSA44-ECDSA-P256-SHA256", Level44, Signer: "SHA256withECDSA", Curve: "secp256r1"),
            new(Alg.MLDsa65WithRSA3072Pss, 41, "MLDSA65-RSA3072-PSS-SHA512", Level65, RsaBits: 3072, Pss: true),
            new(Alg.MLDsa65WithRSA3072Pkcs15, 42, "MLDSA65-RSA3072-PKCS15-SHA512", Level65, RsaBits: 3072, Pss: false),
            new(Alg.MLDsa65WithRSA4096Pss, 43, "MLDSA65-RSA4096-PSS-SHA512", Level65, RsaBits: 4096, Pss: true),
            new(Alg.MLDsa65WithRSA4096Pkcs15, 44, "MLDSA65-RSA4096-PKCS15-SHA512", Level65, RsaBits: 4096, Pss: false),
            new(Alg.MLDsa65WithECDsaP256, 45, "MLDSA65-ECDSA-P256-SHA512", Level65, Signer: "SHA256withECDSA", Curve: "secp256r1"),
            new(Alg.MLDsa65WithECDsaP384, 46, "MLDSA65-ECDSA-P384-SHA512", Level65, Signer: "SHA384withECDSA", Curve: "secp384r1"),
            new(Alg.MLDsa65WithECDsaBrainpoolP256r1, 47, "MLDSA65-ECDSA-BP256-SHA512", Level65, Signer: "SHA256withECDSA", Curve: "brainpoolP256r1"),
            new(Alg.MLDsa65WithEd25519, 48, "MLDSA65-Ed25519-SHA512", Level65, Signer: "Ed25519"),
            new(Alg.MLDsa87WithECDsaP384, 49, "MLDSA87-ECDSA-P384-SHA512", Level87, Signer: "SHA384withECDSA", Curve: "secp384r1"),
            new(Alg.MLDsa87WithECDsaBrainpoolP384r1, 50, "MLDSA87-ECDSA-BP384-SHA512", Level87, Signer: "SHA384withECDSA", Curve: "brainpoolP384r1"),
            new(Alg.MLDsa87WithEd448, 51, "MLDSA87-Ed448-SHAKE256", Level87, Signer: "Ed448"),
            new(Alg.MLDsa87WithRSA3072Pss, 52, "MLDSA87-RSA3072-PSS-SHA512", Level87, RsaBits: 3072, Pss: true),
            new(Alg.MLDsa87WithRSA4096Pss, 53, "MLDSA87-RSA4096-PSS-SHA512", Level87, RsaBits: 4096, Pss: true),
            new(Alg.MLDsa87WithECDsaP521, 54, "MLDSA87-ECDSA-P521-SHA512", Level87, Signer: "SHA512withECDSA", Curve: "secp521r1"),
        ];

        internal static CompositeProfile ForAlgorithm(Alg algorithm)
            => Profiles.FirstOrDefault(p => p.Algorithm == algorithm) ?? throw new NotSupportedException(algorithm.Name);

        internal static CompositeProfile ForOid(String oid)
            => Profiles.FirstOrDefault(p => p.Oid == oid) ?? throw new CryptographicException("Unknown composite OID.");
    }

}
