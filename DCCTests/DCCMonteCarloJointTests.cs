namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCMonteCarloJointTests
    {
        [Test]
        public void PairedNonlinearOutputsAndDsiUnits()
        {
            var i = 0;
            var buffer = new Decimal[2];
            var result = DCCMonteCarlo.PropagateMany(_ => {
                buffer[0] = i;
                buffer[1] = i * i;
                i++;
                return buffer;
            }, 5, 1);
            Assert.That(i, Is.EqualTo(5));
            Assert.That(result.Estimates, Is.EqualTo(new Decimal[] { 2, 6 }));
            Assert.That(result.Covariance[0][1], Is.EqualTo(10m));
            Assert.That(result.Covariance[1][1], Is.EqualTo(43.5m));
            Assert.That(result.Rank, Is.EqualTo(2));
            var list = result.ToDSIRealList([@"\volt", @"\milli\ampere"]);
            Assert.That(list.MultivariateUncertainty!.CovarianceMatrix.Columns[0][1].Unit.Text, Is.EqualTo(@"\volt\milli\ampere"));
            Assert.That(result.ToDSIRealListXmlList([@"\volt", @"\milli\ampere"]).MultivariateUncertainty!.CoverageFactor,
                        Is.EqualTo(result.CoverageFactor));
        }

        [Test]
        public void ClosedBoundaryIncludesAllTies()
        {
            Decimal[][] rows = [[-1, -1], [1, -1], [-1, 1], [1, 1]];
            var ellipsoid = DCCMonteCarlo.SummarizeMany(rows, .5m);
            var rectangle = DCCMonteCarlo.SummarizeMany(rows, .5m, DSIRegionKind.Rectangular);
            Assert.That(ellipsoid.CoveredTrials, Is.EqualTo(4));
            Assert.That(rectangle.CoveredTrials, Is.EqualTo(4));
            Assert.That(ellipsoid.CoverageFactor, Is.EqualTo(1.2247448713915890490986420374m));
            Assert.That(rectangle.CoverageFactor, Is.EqualTo(.8660254037844386467637231708m));
            Assert.Throws<InvalidOperationException>(() => rectangle.ToDSIRealList([@"\one", @"\one"]));
        }

        [Test]
        public void SingularSupportAndConstantAxis()
        {
            var result = DCCMonteCarlo.SummarizeMany([[7, 0, 0], [7, 1, -2], [7, 2, -4]]);
            Assert.That(result.Rank, Is.EqualTo(1));
            Assert.That(result.Correlation[1][2], Is.EqualTo(-1m));
            Assert.That(result.Correlation[0][1], Is.Null);
            Assert.That(result.CoverageFactor, Is.EqualTo(1m));
        }

        [Test]
        public void AdaptiveWaitsForElevenBatches()
        {
            var i = 0;
            var adaptive = DCCMonteCarlo.AdaptiveMany(_ => [i % 2, i++ / 2 % 2], 11, 0);
            Assert.That(adaptive.Result.Trials, Is.EqualTo(110000));
            Assert.That(adaptive.Converged, Is.True);
            Assert.That(adaptive.EigenvalueTolerance, Is.EqualTo(.05m));
            Assert.Throws<ArgumentOutOfRangeException>(() => DCCMonteCarlo.AdaptiveMany(_ => [0, 0], 10, 0));
        }

        [Test]
        public void SparseMeshAndShapeChecks()
        {
            var grid = DCCMonteCarlo.SmallestRegion([[0, 0], [2, 2], [2, 2], [1, 1]], 2, .75m);
            Assert.That(grid.Cells.Single().Indices, Is.All.EqualTo(1));
            Assert.That(grid.CoveredTrials, Is.EqualTo(3));
            Assert.Throws<ArgumentException>(() => DCCMonteCarlo.SummarizeMany([[1, 2], [3]]));
            Assert.Throws<ArgumentException>(() => DCCMonteCarlo.SummarizeMany([[1, 2]]));
        }
    }

}
