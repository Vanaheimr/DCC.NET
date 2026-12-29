namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCDecisionRuleTests
    {
        private static readonly DCCConformity Limits = DCCConformity.Guarded(new(-1m, 1m), .2m);
        private static DSIReal Reading(Decimal x, Decimal u = .2m) => new(x, @"\volt", Uncertainty: new DSIExpandedMU(u, 2m, Distribution: "normal"));

        [Test]
        public void BoundariesAndOneSidedReports()
        {
            var rule = new DCCDecisionRule(Limits, @"\volt", DCCDecisionMode.NonBinary);
            foreach (var sign in new[] { -1m, 1m })
            {
                Assert.That(rule.Decide(Reading(sign * .79m)), Is.EqualTo(DCCConformityStatus.Pass));
                Assert.That(rule.Decide(Reading(sign * .8m)), Is.EqualTo(DCCConformityStatus.ConditionalPass));
                Assert.That(rule.Decide(Reading(sign)), Is.EqualTo(DCCConformityStatus.ConditionalPass));
                Assert.That(rule.Decide(Reading(sign * 1.2m)), Is.EqualTo(DCCConformityStatus.ConditionalFail));
                Assert.That(rule.Decide(Reading(sign * 1.21m)), Is.EqualTo(DCCConformityStatus.Fail));
            }
            Assert.That(new DCCDecisionRule(Limits, @"\volt").Decide(Reading(.8m)), Is.EqualTo(DCCConformityStatus.Pass));
            Assert.That(new DCCDecisionRule(Limits, @"\volt", DCCDecisionMode.PassOnly).Decide(Reading(.9m)), Is.EqualTo(DCCConformityStatus.NoPass));
            Assert.That(new DCCDecisionRule(Limits, @"\volt", DCCDecisionMode.FailOnly).Decide(Reading(.7m)), Is.EqualTo(DCCConformityStatus.NoFail));
        }

        [Test]
        public void RecomputeStatementsAndLimitsPerReading()
        {
            var rule = new DCCDecisionRule(new(new(Upper: 1m)), @"\volt", DCCDecisionMode.NonBinary, .5m);
            var a = DCCQuantity.FromDSI(Reading(.85m), id: "a");
            var b = DCCQuantity.FromDSI(Reading(.85m, .4m), id: "b");
            var statement = rule.CreateStatement([a, b]);
            Assert.That(statement.ConformityXmlList, Is.EqualTo(new[] { DCCConformityStatus.Pass, DCCConformityStatus.ConditionalPass }));
            Assert.That(rule.Matches(statement, [a, b]), Is.True);
            Assert.That(rule.Matches(statement, [b, a]), Is.False);
            Assert.That(rule.Matches(statement with { Convention = "other" }, [a, b]), Is.False);
            Assert.That(rule.Matches(statement with { Conformity = DCCConformityStatus.Pass }, [a, b]), Is.False);
            Assert.That(rule.CreateStatement([a]).Conformity, Is.EqualTo(DCCConformityStatus.Pass));
            Assert.That(rule.LimitsFor(Reading(.85m)).AssessNormalReading(Reading(.85m), @"\volt").Accepted, Is.True);
            Assert.Throws<ArgumentException>(() => rule.CreateStatement([a, a]));
            Assert.Throws<ArgumentException>(() => rule.CreateStatement([]));
            Assert.Throws<ArgumentException>(() => rule.CreateStatement([DCCQuantity.FromDSI(Reading(.1m))]));
            Assert.Throws<ArgumentException>(() => rule.Decide(new DSIReal(1m, @"\volt")));
            Assert.Throws<ArgumentException>(() => rule.Decide(new DSIReal(1m, @"\ampere")));
            Assert.Throws<ArgumentException>(() => new DCCDecisionRule(Limits, @"\volt", expandedMultiplier: 1m));
            Assert.Throws<ArgumentException>(() => new DCCDecisionRule(new(new(Upper: 1m)), @"\volt", DCCDecisionMode.NonBinary, -1m));
            Assert.Throws<OverflowException>(() => rule.Decide(Reading(0m, 0.0000000000000000000000000001m)));
        }
    }

}
