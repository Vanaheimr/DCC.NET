namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCGumValidationTests
    {
        private static DCCGumResult Prediction(Decimal u = 1m)
            => DCCGum.FromCorrelations([u], [[1m]]).Propagate([1m], 1m);

        private static DSIReal Expanded() => new(0m, @"\volt", Uncertainty: new DSIExpandedMU(3.92m, 1.96m, .95));

        private static DSIReal Empirical(Decimal lower, Decimal upper, Double? p = .95, String unit = @"\volt")
            => new(0m, unit, Uncertainty: new DSICoverageIntervalMU(2m, lower, upper, p));

        [Test]
        public void TableTwoAndInclusiveBoundary()
        {
            var comparison = DCCGum.CompareIntervals(Expanded(), Empirical(-3.92m, 3.93m));
            Assert.That(comparison.NumericalTolerance, Is.EqualTo(.05m));
            Assert.That(comparison.LowerEndpointDifference, Is.Zero);
            Assert.That(comparison.UpperEndpointDifference, Is.EqualTo(.01m));
            Assert.That(comparison.IntervalsAgree, Is.True);
            Assert.That(DCCGum.CompareIntervals(Expanded(), Empirical(-3.97m, 3.87m)).IntervalsAgree, Is.True);
            Assert.That(DCCGum.CompareIntervals(Expanded(), Empirical(-3.97m, 3.8699999999999999999999999999m)).IntervalsAgree, Is.False);
        }

        [Test]
        public void RequireComparableIntervals()
        {
            foreach (var other in new[] { Empirical(1, -1), Empirical(-1, 1, null), Empirical(-1, 1, .9),
                                          Empirical(-1, 1, unit: @"\milli\volt"), Expanded() })
                Assert.Throws<ArgumentException>(() => DCCGum.CompareIntervals(Expanded(), other));
            Assert.Throws<ArgumentOutOfRangeException>(() => DCCGum.CompareIntervals(Expanded(), Empirical(-1, 1), 3));
        }

        [Test]
        public void AgreementRequiresStricterConvergence()
        {
            var i = 0;
            Decimal Shifted(DCCMonteCarloSampler _) => (i >= 10000 ? .02m : 0m) + (i++ % 2 == 0 ? -1m : 1m);
            var ordinary = DCCMonteCarlo.Adaptive(Shifted, 2, 42);
            Assert.That(ordinary.Converged, Is.True);
            i = 0;
            var validation = DCCGum.ValidateWithMonteCarlo(0m, Prediction(), Shifted, .95m, 2, 42);
            Assert.That(validation.Comparison.IntervalsAgree, Is.True);
            Assert.That(validation.Comparison.NumericalTolerance, Is.EqualTo(.05m));
            Assert.That(validation.MonteCarloResult.Tolerance, Is.EqualTo(.01m));
            Assert.That(validation.Status, Is.EqualTo(DCCGumValidationStatus.Inconclusive));
            Assert.That(validation.IsValidated, Is.False);
            Assert.That(i, Is.EqualTo(20000));
        }

        [Test]
        public void StabilizedIntervalsCanAgreeOrDisagree()
        {
            var constant = DCCGum.ValidateWithMonteCarlo(7m, Prediction(0), _ => 7m, .95m, 2, 42);
            Assert.That(constant.IsValidated, Is.True);
            Assert.That(constant.Comparison.NumericalTolerance, Is.Zero);
            var i = 0;
            var failed = DCCGum.ValidateWithMonteCarlo(0m, Prediction(0), _ => i++ % 2, .95m, 2, 42,
                                                       interval: DCCMonteCarloInterval.Shortest);
            Assert.That(failed.Status, Is.EqualTo(DCCGumValidationStatus.NotValidated));
            Assert.That(failed.MonteCarloResult.Result.Interval, Is.EqualTo(DCCMonteCarloInterval.Shortest));
            Assert.That(failed.Comparison.NumericalTolerance, Is.EqualTo(.005m));
        }
    }

}
