using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCGumTests
    {
        [Test]
        public void JointCovarianceRetainsTheSign()
        {
            var matrix = new DSICovarianceMatrix([[new(4, @"\one"), new(3, @"\one")],
                                                  [new(3, @"\one"), new(9, @"\one")]]);
            foreach (var model in new[] { DCCGum.FromCovariance(matrix), DCCGum.FromCorrelations([2, 3], [[1, .5m], [.5m, 1]]) })
            {
                var joint = model.PropagateMany([[1, 1], [1, -1]]);
                Assert.That(joint.Covariance(0, 0), Is.EqualTo(19m));
                Assert.That(joint.Covariance(0, 1), Is.EqualTo(-5m));
                Assert.That(joint.Covariance(1, 0), Is.EqualTo(-5m));
                Assert.That(joint.Outputs[1].Variance, Is.EqualTo(7m));
                Assert.That(model.Propagate([1, -1]).StandardUncertainty, Is.EqualTo(joint.Outputs[1].StandardUncertainty));
            }
        }

        [Test]
        public void TinyResidualSurvivesLargeCancellation()
        {
            var model = DCCGum.FromCorrelations([1e20m, 1e20m, 1e-28m], [[1, 1, 0], [1, 1, 0], [0, 0, 1]]);
            var output = model.Propagate([1, -1, 1], 3);
            Assert.That(output.StandardUncertainty, Is.EqualTo(1e-28m));
            Assert.That(output.ExpandedUncertainty, Is.EqualTo(3e-28m));
            Assert.That(output.ExactVariance, Is.EqualTo("0." + new String('0', 55) + "1"));
            Assert.Throws<OverflowException>(() => _ = output.Variance);
        }

        [Test]
        public void InvalidModelsAreRejectedEvenForZeroUncertainty()
        {
            Assert.Throws<ArgumentException>(() => DCCGum.FromCorrelations([0, 1, 1], [[1, 1, 1], [1, 1, -1], [1, -1, 1]]));
            Assert.Throws<ArgumentException>(() => DCCGum.FromCorrelations([-1], [[1]]));
            Assert.Throws<ArgumentException>(() => DCCGum.FromCorrelations([1], [[0]]));
            var model = DCCGum.FromCorrelations([1], [[1]]);
            Assert.Throws<ArgumentException>(() => model.Propagate([]));
            Assert.Throws<ArgumentOutOfRangeException>(() => model.Propagate([1], 0));
            Assert.Throws<ArgumentException>(() => model.PropagateMany([]));
        }

        [Test]
        public void PropagatesSlopeWithoutInferringDistribution()
        {
            var curve = DCCCalibrationCurve.FromMetrologicalVectors(
                [MetrologicalValue.Parse("(0 ±1) A"), MetrologicalValue.Parse("(6 ±2) A")],
                [MetrologicalValue.Parse("0 A"), MetrologicalValue.Parse("3 A")]);
            var output = curve.EvaluateCorrelated(MetrologicalValue.Parse("(1000 ±100) mA"),
                                                  [[1, -1, 0], [-1, 1, 0], [0, 0, 1]]);
            Assert.That(output.CorrectedValue.Value, Is.EqualTo(2000m));
            Assert.That(output.InterpolatedExpandedUncertainty, Is.Zero);
            Assert.That(output.CombinedExpandedUncertainty, Is.EqualTo(400m));
            Assert.That(output.CorrectedValue.Uncertainty?.Distribution, Is.EqualTo(UncertaintyDistribution.Unspecified));
            Assert.That(output.CorrectedValue.Uncertainty?.CoverageProbability, Is.Null);
        }
    }

}
