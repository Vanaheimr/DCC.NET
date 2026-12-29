namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCJointConformityTests
    {
        private static readonly DCCJointRegion Box = DCCJointRegion.Box([new(-1, 1), new(-1, 1)]);
        private static readonly DCCJointRegion Disk = DCCJointRegion.Ellipsoid([0, 0], [[1, 0], [0, 1]]);

        [Test]
        public void PairedSamplesAndExactThreshold()
        {
            var rule = new DCCJointConformity([@"\volt", @"\ampere"], Box, Disk);
            var a = rule.AssessSamples([.8m, .8m], [[0, 0], [2, 0], [0, 2]]);
            Assert.That(a.Result.Accepted, Is.False);
            Assert.That(a.Result.SpecificProducerRisk, Is.EqualTo(1m / 3m));
            Assert.That(a.Result.SpecificConsumerRisk, Is.Null);
            Assert.That(a.MeetsProbability(1m / 3m), Is.True);
            var b = rule.AssessSamples([.6m, .8m], [[0, 0], [1, -1], [2, 2]]);
            Assert.That(b.Result.Accepted, Is.True);
            Assert.That(b.ConformingTrials, Is.EqualTo(2));
            Assert.That(b.MeetsProbability(2m / 3m), Is.False);
            Assert.That(b.Result.SpecificConsumerRisk, Is.EqualTo(1m - 2m / 3m));
            Assert.Throws<ArgumentOutOfRangeException>(() => a.MeetsProbability(-1));
            var risks = rule.GlobalSamples([([0, 0], [0, 0]), ([0, 2], [0, 0]), ([1, 1], [1, 1]), ([3, 0], [3, 0])]);
            Assert.That(risks, Is.EqualTo(new DCCGlobalRisks(.5m, .5m, .25m, .25m)));
        }

        [Test]
        public void SingularEllipsoidsRequireSupport()
        {
            var plane = DCCJointRegion.Ellipsoid([1, 2, 3], [[1, -1, 0], [-1, 1, 0], [0, 0, 4]]);
            Assert.That(plane.Contains([1.6m, 1.4m, 4.6m]), Is.True);
            Assert.That(plane.Contains([1.6m, 1.4000000000000000000000000001m, 4.6m]), Is.False);
            Assert.That(plane.Contains([1.6m, 1.4m, 4.6000000000000000000000000001m]), Is.False);
            var point = DCCJointRegion.Ellipsoid([1, 2], [[0, 0], [0, 0]]);
            Assert.That(point.Contains([1, 2]), Is.True);
            Assert.That(point.Contains([1, 3]), Is.False);
        }

        [Test]
        public void SimulationPreservesDependence()
        {
            var region = DCCJointRegion.Box([new(Upper: 0), new(Upper: 0)]);
            var rule = new DCCJointConformity([@"\one", @"\one"], region);
            var same = rule.AssessCorrelatedNormal([0, 0], [0, 0], [1, 1], [[1, 1], [1, 1]], 512, 42);
            var opposite = rule.AssessCorrelatedNormal([0, 0], [0, 0], [1, 1], [[1, -1], [-1, 1]], 512, 42);
            Assert.That(same.Result.ConformanceProbability, Is.InRange(.4m, .6m));
            Assert.That(opposite.ConformingTrials, Is.Zero);
            var nonlinear = rule.AssessMonteCarlo([0, 0], r => { var x = r.Normal(); return [x, x * x]; }, 128, 42);
            Assert.That(nonlinear.ConformingTrials, Is.Zero);
            Assert.Throws<ArgumentException>(() => rule.AssessCorrelatedNormal([0, 0], [0, 0], [0, 0], [[1, 2], [2, 1]], 10, 0));
        }

        [Test]
        public void CovarianceNeedsSimpleCoordinateUnits()
        {
            var rule = new DCCJointConformity([@"\volt\ampere", @"\volt\ampere"], Box);
            var component = new DSICovarianceComponent(1m, @"\volt\ampere\tothe{2}");
            var matrix = new DSICovarianceMatrix([[component, component], [component, component]]);
            Assert.That(() => rule.AssessNormal([0, 0], [0, 0], matrix, 8, 42),
                        Throws.ArgumentException.With.Message.Contains("simple coordinate"));
        }

        [Test]
        public void VerifyOrderedJointStatement()
        {
            var rule = new DCCJointConformity([@"\volt", @"\ampere"], Box, Disk);
            var a = DCCQuantity.FromDSI(new DSIReal(.8m, @"\volt"), id: "v");
            var b = DCCQuantity.FromDSI(new DSIReal(.8m, @"\ampere"), id: "i");
            var s = rule.CreateStatement([a, b]);
            Assert.That(s.Conformity, Is.EqualTo(DCCConformityStatus.Fail));
            Assert.That(rule.Matches(s, [a, b]), Is.True);
            Assert.That(rule.Matches(s with { References = new(refIds: ["i", "v"]) }, [a, b]), Is.False);
            Assert.Throws<ArgumentException>(() => rule.CreateStatement([b, a]));
            Assert.Throws<ArgumentException>(() => rule.AssessSamples([0, 0], []));
            Assert.Throws<ArgumentException>(() => Disk.Contains([1]));
            Assert.Throws<ArgumentException>(() => DCCJointRegion.Ellipsoid([0, 0], [[1, 2], [2, 1]]));
        }
    }

}
