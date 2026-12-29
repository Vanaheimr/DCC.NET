namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCMonteCarloTests
    {
        [Test]
        public void SymmetricRanksAndShortestWindowFollowSection77()
        {
            Decimal[] values = [20, 1, 0, 5, 6, 8, 4, 7, 9, 3];
            var symmetric = DCCMonteCarlo.Summarize(values, .6m);
            var shortest = DCCMonteCarlo.Summarize(values, .6m, DCCMonteCarloInterval.Shortest);
            Assert.That((symmetric.Lower, symmetric.Upper), Is.EqualTo((1m, 8m)));
            Assert.That((shortest.Lower, shortest.Upper), Is.EqualTo((3m, 9m)));
            Assert.That(values[0], Is.EqualTo(20m));
        }

        [Test]
        public void SampleVarianceSurvivesLargeOffset()
        {
            var result = DCCMonteCarlo.Summarize([1e20m - 1, 1e20m, 1e20m + 1], .5m);
            Assert.That(result.Estimate, Is.EqualTo(1e20m));
            Assert.That(result.StandardUncertainty, Is.EqualTo(1m));
        }

        [Test]
        public void ReproducibleUniformAndPolarPair()
        {
            var random = new DCCMonteCarloSampler(0);
            Assert.That(random.Uniform(), Is.EqualTo(.883310808213642685370698m));
            Assert.That(random.Normal(), Is.EqualTo(-.060014176421655922049153m));
            Assert.That(random.Normal(), Is.EqualTo(-.415070188601246495219055m));
        }

        [Test]
        public void SharedGaussianCanCancelExactly()
        {
            var covariance = new DSICovarianceMatrix([[new(1, @"\one"), new(-1, @"\one")],
                                                       [new(-1, @"\one"), new(1, @"\one")]]);
            var draw = DCCMonteCarlo.MultivariateNormal([3, 5], covariance);
            var output = DCCMonteCarlo.Propagate(r => draw(r).Sum(), 100, 42);
            Assert.That(output.Estimate, Is.EqualTo(8m));
            Assert.That(output.StandardUncertainty, Is.Zero);
        }

        [Test]
        public void AdaptiveChecksBothEndpointsAndReturnsPooledSamples()
        {
            var i = 0;
            var result = DCCMonteCarlo.Adaptive(_ => i++ / 10000, 2, 0);
            Assert.That(result.Converged, Is.False);
            Assert.That(result.Result.Estimate, Is.EqualTo(.5m));
            Assert.That(result.Result.Trials, Is.EqualTo(20000));
            Assert.That(DCCMonteCarlo.Adaptive(_ => 5, 4, 0).Batches, Is.EqualTo(2));
        }

        [Test]
        public void EqualBatchMeansAndVariancesDoNotHideMovingIntervalLimits()
        {
            var i = 0;
            var result = DCCMonteCarlo.Adaptive(_ => {
                var x = i % 10000 < 2000 ? -2m : .5m;
                return i++ < 10000 ? x : -x;
            }, 2, 0);
            Assert.That(result.Converged, Is.False);
            Assert.That(result.Result.Estimate, Is.Zero);
            Assert.That(result.Result.Lower, Is.EqualTo(-2m));
            Assert.That(result.Result.Upper, Is.EqualTo(2m));
        }

        [Test]
        public void ReportsAsymmetricIntervalWithoutAssumingNormality()
        {
            var result = DCCMonteCarlo.Summarize([0, 0, 0, 1, 2, 3, 5, 6, 8, 10], .6m, DCCMonteCarloInterval.Shortest);
            var real = DSIReal.Parse(result.ToDSIReal(@"\volt").ToXml());
            Assert.That(real.Value, Is.EqualTo(3.5m));
            Assert.That(real.Uncertainty, Is.EqualTo(new DSICoverageIntervalMU(result.StandardUncertainty, 0, 5, .6)));
        }

        [Test]
        public void RejectsDegenerateCoverageAndPropagatesModelFailures()
        {
            Assert.Throws<ArgumentException>(() => DCCMonteCarlo.Propagate(_ => 1m, 4, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => DCCMonteCarlo.Adaptive(_ => 1m, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DCCMonteCarloSampler(0).Normal(0, -1));
            Assert.Throws<DivideByZeroException>(() => DCCMonteCarlo.Propagate(_ => throw new DivideByZeroException(), 100, 0));
        }
    }

}
