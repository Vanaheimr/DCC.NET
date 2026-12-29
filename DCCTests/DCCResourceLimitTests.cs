using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCResourceLimitTests
    {
        private static String Minimal
            => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml"));

        [Test]
        public void ChecksXmlBeforeSchemaAndModelConstruction()
        {
            var xml = Minimal;
            var limits = new DCCResourceLimits { MaxInputLength = xml.Length };
            Assert.DoesNotThrow(() => DigitalCalibrationCertificate.Parse(xml, limits: limits));
            Assert.That(Assert.Throws<DCCLimitException>(() =>
                DigitalCalibrationCertificate.Parse(xml + " ", limits: limits))!.Code, Is.EqualTo("ERR_XML_LIMIT_EXCEEDED"));
            var deep = "<a>" + String.Concat(Enumerable.Repeat("<a>", 128)) + String.Concat(Enumerable.Repeat("</a>", 129));
            Assert.Throws<DCCLimitException>(() => DCCSchematron.Validate(deep));
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(deep));
            Assert.That(DCCSchema.Validate(stream).Errors, Has.Some.Contains("ERR_XML_LIMIT_EXCEEDED"));
            Assert.That(DCCSchema.Validate(XDocument.Parse(deep)).Errors, Has.Some.Contains("ERR_XML_LIMIT_EXCEEDED"));
        }

        [Test]
        public async Task StreamsStopAtFirstExcessByte()
        {
            var bytes = DigitalCalibrationCertificate.Parse(Minimal).ToMcborBytes();
            var limits = new DCCResourceLimits { MaxInputBytes = bytes.Length };
            using var stream = new MemoryStream(bytes);
            await DigitalCalibrationCertificate.LoadMcborAsync(stream, limits: limits);
            foreach (var mode in new[] { "xml", "auto", "mcbor" })
            {
                stream.Position = 0;
                var shortLimit = limits with { MaxInputBytes = 17 };
                var ex = await Assert.ThrowsAsync<DCCLimitException>(async () =>
                {
                    if (mode == "xml") await DigitalCalibrationCertificate.LoadAsync(stream, limits: shortLimit);
                    else if (mode == "auto") await DigitalCalibrationCertificate.ParseAutoAsync(stream, limits: shortLimit);
                    else await DigitalCalibrationCertificate.LoadMcborAsync(stream, limits: shortLimit);
                });
                Assert.That(ex!.Code, Is.EqualTo("ERR_MCBOR_LIMIT_EXCEEDED"));
                Assert.That(stream.Position, Is.EqualTo(18));
            }
        }

        [Test]
        public void ChecksMaterializedCborAndIndividualDecimalTokens()
        {
            var cert = DigitalCalibrationCertificate.Parse(Minimal);
            var value = cert.ToMcborValue();
            Assert.Throws<DCCLimitException>(() => DigitalCalibrationCertificate.FromMcborValue(value, new() { MaxItems = 2 }));
            Assert.Throws<DCCLimitException>(() => DSIXmlFormatting.TryParseDecimal(new String('1', 4097), out _));
            Assert.That(DSIXmlFormatting.TryParseDecimalList(String.Join(' ', Enumerable.Repeat("1", 4097)), out var list), Is.True);
            Assert.That(list, Has.Length.EqualTo(4097));
        }

        [TestCase("9bffffffffffffffff")]
        [TestCase("bbffffffffffffffff")]
        [TestCase("5bffffffffffffffff")]
        [TestCase("7bffffffffffffffff")]
        public void ChecksDeclaredLengthBeforeReadingContents(String hex)
        {
            var bytes = Convert.FromHexString("d9d9f7" + hex);
            Assert.That(Assert.Throws<DCCLimitException>(() => DigitalCalibrationCertificate.ParseAuto(bytes))!.Code,
                        Is.EqualTo("ERR_MCBOR_LIMIT_EXCEEDED"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SignatureWorkIsBoundedEvenWithLazyKeys(Boolean xml)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var wrong = DCCVerificationKey.FromECDsa(other);
            using var right = DCCVerificationKey.FromECDsa(key);
            var cert = DigitalCalibrationCertificate.Parse(Minimal);
            var signed = cert.SignToXmlString(key);
            var bytes = cert.SignToMcborBytes(key);
            IEnumerable<DCCVerificationKey> Keys()
            {
                yield return wrong;
                yield return right;
                throw new InvalidOperationException("Read beyond the lookahead.");
            }
            var limits = new DCCResourceLimits { MaxKeyAttempts = 1 };
            DCCVerificationResult result = xml
                ? DCCXmlSignature.Verify(signed, Keys(), false, false, limits: limits)
                : DCCMcborSignature.Verify(bytes, Keys(), false, false, limits: limits);
            Assert.That(result.LimitCode, Is.EqualTo("ERR_SIGNATURE_LIMIT_EXCEEDED"));
            Assert.That(result.Integrity, Is.EqualTo(DCCIntegrity.NotChecked));
            Assert.That(result.Accepted || result.Authenticated || result.AllValid, Is.False);
        }

        [Test]
        public void BoundsStreamsBeforeAccumulation()
        {
            var reads = 0;
            IEnumerable<Decimal> Samples()
            {
                while (true) yield return ++reads;
            }
            var limits = new DCCSimulationLimits(MaxTrials: 5);
            Assert.Throws<DCCLimitException>(() => DCCMonteCarlo.Summarize(Samples(), limits: limits));
            Assert.That(reads, Is.EqualTo(6));
            Assert.Throws<DCCLimitException>(() => DCCMonteCarlo.SmallestRegion([[1, 2], [3, 4]], 2,
                limits: new(MaxValues: 3)));
            Assert.Throws<DCCLimitException>(() => new DSICovarianceMatrix(
                [Enumerable.Repeat(new DSICovarianceComponent(1, @"\one"), 65)]));
        }

        [Test]
        public void ReservesWholeSimulationAndCountsOneWidthProbe()
        {
            var calls = 0;
            Decimal Draw(DCCMonteCarloSampler _) => ++calls;
            Decimal[] Vector(DCCMonteCarloSampler _) => [++calls, 2, 3];
            Assert.Throws<DCCLimitException>(() => DCCMonteCarlo.Propagate(Draw, 1_000_001, 42));
            Assert.Throws<DCCLimitException>(() => DCCMonteCarlo.Adaptive(Draw, 2, 42, limits: new(MaxTrials: 19999)));
            Assert.Throws<DCCLimitException>(() => DCCMonteCarlo.AdaptiveMany(Vector, 11, 42, limits: new(MaxValues: 219999)));
            Assert.That(calls, Is.Zero);
            Assert.Throws<DCCLimitException>(() => DCCMonteCarlo.AdaptiveMany(Vector, 11, 42, limits: new(MaxValues: 329999)));
            Assert.That(calls, Is.EqualTo(1));
        }
    }

}
