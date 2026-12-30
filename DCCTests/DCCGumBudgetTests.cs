namespace org.GraphDefined.Vanaheimr.DCC.Tests
{
    [TestFixture]
    public sealed class DCCGumBudgetTests
    {
        private static DCCGum Model(Decimal correlation = 0m)
            => DCCGum.FromCorrelations([1m, 2m], [[1m, correlation], [correlation, 1m]]);

        [Test]
        public void IndependentBudgetUsesUnroundedVarianceTerms()
        {
            var budget = Model().BudgetForProbability([1, -1], [10, 20]);
            Assert.That(budget.Coverage!.EffectiveDegreesOfFreedom, Is.EqualTo(250m / 9m));
            Assert.That(budget.Coverage.TableDegreesOfFreedom, Is.EqualTo(27));
            Assert.That(budget.Result.CoverageFactor, Is.EqualTo(2.05183051648028m).Within(1e-13m));
            Assert.That(budget.Inputs[1].SignedContribution, Is.EqualTo(-2));
            Assert.That(budget.Inputs[1].Fraction, Is.EqualTo(.8m));
            Assert.That(budget.Pairs, Is.Empty);
        }

        [Test]
        public void CorrelatedAttributionIncludesNegativeSharesAndCancellation()
        {
            var model = Model(.75m);
            var budget = model.Budget([1, -1]);
            Assert.That(budget.Coverage, Is.Null);
            Assert.That(budget.Pairs.Single().Correlation, Is.EqualTo(.75m));
            Assert.That(budget.Pairs.Single().ExactCrossTerm, Is.EqualTo("-3"));
            Assert.That(budget.Inputs[0].ExactAllocatedVariance, Is.EqualTo("-0.5"));
            Assert.That(budget.Inputs[0].Fraction, Is.EqualTo(-.25m));
            Assert.That(budget.Inputs[1].Fraction, Is.EqualTo(1.25m));
            Assert.That(budget.Result.Variance, Is.EqualTo(2));
            Assert.That(Model(1).Budget([2, -1]).Inputs.All(i => i.Fraction is null), Is.True);
            Assert.Throws<ArgumentException>(() => model.BudgetForProbability([1, -1], [10, null]));
            var known = model.BudgetForProbability([1, -1], [null, null]);
            Assert.That(known.Coverage!.EffectiveDegreesOfFreedom, Is.Null);
            Assert.That(known.Result.CoverageFactor, Is.EqualTo(1.9599639845400542m));
        }

        [Test]
        public void FactorLimitsAndInvalidInputs()
        {
            Assert.That(DCCGum.StudentFactor(.5m, 1), Is.EqualTo(1));
            Assert.That(DCCGum.StudentFactor(.95m, 2.99m), Is.EqualTo(4.3026527297494639m));
            Assert.That(DCCGum.StudentFactor(.95m, 512), Is.EqualTo(1.9646081128301985m));
            Assert.That(Model().BudgetForProbability([1, 0], [5, null]).Coverage!.TableDegreesOfFreedom, Is.EqualTo(5));
            Assert.Throws<ArgumentOutOfRangeException>(() => DCCGum.StudentFactor(1, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => DCCGum.StudentFactor(.95m, 0));
            Assert.Throws<ArgumentException>(() => Model().BudgetForProbability([1, 1], [1]));
            Assert.Throws<ArgumentException>(() => Model().BudgetForProbability([0, 0], [1, 1]));
        }
    }
}
