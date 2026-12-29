namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCConformityTests
    {
        [Test]
        public void DiodeAndOilExamples()
        {
            var diode = new DCCConformity(new(Upper: -5.40m)).AssessNormal(-5.47m, .05m);
            Assert.That(diode.Accepted, Is.True);
            Assert.That(diode.ConformanceProbability, Is.EqualTo(.9192433407662289535038113694m));
            Assert.That(diode.SpecificConsumerRisk, Is.EqualTo(1 - diode.ConformanceProbability));
            Assert.That(diode.SpecificProducerRisk, Is.Null);
            var oil = new DCCConformity(new(12.5m, 16.3m)).AssessNormal(13.6m, 1.8m);
            Assert.That(oil.ConformanceProbability, Is.EqualTo(.6626297864953078253558684507m));
        }

        [Test]
        public void GuardsChangeTheDecisionOnly()
        {
            var limits = new DCCConformityLimits(-1m, 1m);
            var simple = new DCCConformity(limits).AssessNormal(1m, .1m);
            var guarded = DCCConformity.Guarded(limits, .2m);
            var rejected = guarded.AssessNormal(1m, .1m);
            Assert.That(simple.Accepted, Is.True);
            Assert.That(rejected.Accepted, Is.False);
            Assert.That(rejected.SpecificProducerRisk, Is.EqualTo(simple.ConformanceProbability));
            Assert.That(rejected.SpecificConsumerRisk, Is.Null);
            Assert.That(guarded.AssessNormal(-.8m, 0m).Accepted, Is.True);
            Assert.That(DCCConformity.Guarded(limits, -.2m).AssessNormal(1.2m, 0m).SpecificConsumerRisk, Is.EqualTo(1m));
        }

        [Test]
        public void NormalDsiAndMpe()
        {
            var rule = new DCCConformity(new(-1m, 1m));
            var s = new DSIReal(0, @"\volt", Uncertainty: new DSIStandardMU(.5m, "normal"));
            var e = new DSIReal(0, @"\volt", Uncertainty: new DSIExpandedMU(1m, 2m, Distribution: "normal"));
            var expected = rule.AssessNormal(0, .5m);
            Assert.That(rule.AssessNormalReading(s, @"\volt"), Is.EqualTo(expected));
            Assert.That(rule.AssessNormalReading(e, @"\volt"), Is.EqualTo(expected));
            Assert.That(DCCConformity.AssessMpeNormal(new(true, 0m, 1m, 1m, 0m), 2m), Is.EqualTo(expected));
            Assert.Throws<ArgumentException>(() => rule.AssessNormalReading(s, @"\milli\volt"));
            Assert.Throws<ArgumentException>(() => rule.AssessNormalReading(new(0, @"\volt", Uncertainty: new DSIStandardMU(1)), @"\volt"));
        }

        [Test]
        public void EmpiricalRisksUseAllItems()
        {
            var rule = new DCCConformity(new(0, 1));
            Assert.That(rule.AssessRectangular(0, -1, 1).ConformanceProbability, Is.EqualTo(.5m));
            Assert.That(rule.AssessSamples(0, [-1, 0, 1, 2]).ConformanceProbability, Is.EqualTo(.5m));
            var risks = rule.GlobalSamples([(0, 0), (1, 2), (2, 0), (2, 2), (2, 3)]);
            Assert.That(risks, Is.EqualTo(new DCCGlobalRisks(.4m, .4m, .2m, .2m)));
        }

        [Test]
        public void NormalProcessAndNarrowTransitions()
        {
            var rule = new DCCConformity(new(Upper: 0));
            Assert.That(rule.GlobalNormal(0, 1, 1), Is.EqualTo(new DCCGlobalRisks(.5m, .5m, .125m, .125m)));
            Assert.That(rule.GlobalNormal(0, 1, .0000000001m).ConsumerRisk, Is.EqualTo(.000000000015915494m));
            var resistor = DCCConformity.Guarded(new(1499.8m, 1500.2m), .02m).GlobalNormal(1500, .12m, .04m);
            Assert.That(resistor.ConsumerRisk, Is.EqualTo(.01m).Within(.0002m));
            Assert.That(resistor.ProducerRisk, Is.EqualTo(.07m).Within(.001m));
        }

        [Test]
        public void IntervalBoundsAndCapability()
        {
            var rule = DCCConformity.Guarded(new(-1, 1), .2m);
            Assert.That(rule.MeasurementCapabilityIndex(.1m), Is.EqualTo(5m));
            var reading = DCCMonteCarlo.Summarize([-1m, 0m, 1m], .5m).ToDSIReal(@"\volt");
            Assert.That(rule.AssessIntervalReading(reading, @"\volt"), Is.EqualTo(new DCCConformanceBounds(true, .5m, 1m)));
            Assert.That(rule.AssessInterval(2m, 1m, 3m, .95m), Is.EqualTo(new DCCConformanceBounds(false, 0m, 1m)));
            Assert.That(rule.AssessInterval(2m, 1.1m, 3m, .95m), Is.EqualTo(new DCCConformanceBounds(false, 0m, .05m)));
            Assert.Throws<InvalidOperationException>(() => new DCCConformity(new(Upper: 1)).MeasurementCapabilityIndex(.1m));
        }

        [Test]
        public void InvalidInputs()
        {
            Assert.Throws<ArgumentException>(() => new DCCConformity(new()));
            Assert.Throws<ArgumentException>(() => DCCConformity.Guarded(new(-1, 1), 2m));
            var rule = new DCCConformity(new(Upper: 1));
            Assert.Throws<ArgumentException>(() => rule.AssessSamples(0, []));
            Assert.Throws<ArgumentOutOfRangeException>(() => rule.GlobalNormal(0, -1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => rule.AssessNormal(0, -1));
        }
    }

}
