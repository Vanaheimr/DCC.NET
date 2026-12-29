using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DCCCalibrationCurveTests
    {
        private static DCCCalibrationCurve CreateSampleVoltageCurve()
        {
            var referenceTable = new[]
            {
                MetrologicalValue.Parse("(200.00 ±0.04) V, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(500.00 ±0.08) V, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(1000.00 ±0.16) V, k=2, p=0.95, dist=normal")
            }.ToDSIRealListXmlList();

            var indicatedTable = new[]
            {
                MetrologicalValue.Parse("200.20 V"),
                MetrologicalValue.Parse("500.50 V"),
                MetrologicalValue.Parse("1001.00 V")
            }.ToDSIRealListXmlList();

            return DCCCalibrationCurve.FromDSIRealLists(referenceTable, indicatedTable);
        }

        [Test]
        public void FromDSIRealLists_PiecewiseLinearInterpolationAndCrossPrefixEvaluation_ComputesExactValues()
        {
            var curve = CreateSampleVoltageCurve();

            // 1. Exact knot evaluation at 500.50 V
            var knotEval = curve.Evaluate(MetrologicalValue.Parse("500.50 V"));

            // 2. Midpoint evaluation in Segment 1: 350.35 V -> Reference = 350.00 V, Correction = -0.35 V, U = 0.06 V
            var midEval = curve.Evaluate(MetrologicalValue.Parse("350.35 V"));

            // 3. Cross-prefix evaluation in kV (Segment 2 midpoint: 0.75075 kV == 750.75 V -> 0.75000 kV ± 0.00012 kV)
            var kvEval = curve.Evaluate(MetrologicalValue.Parse("0.75075 kV"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(knotEval.IsExtrapolated,                  Is.False);
                Assert.That(knotEval.CorrectedValue.Value,            Is.EqualTo(500.00m));
                Assert.That(knotEval.AppliedCorrection,               Is.EqualTo(-0.50m));
                Assert.That(knotEval.EstimatedSystematicError,        Is.EqualTo(0.50m));
                Assert.That(knotEval.InterpolatedExpandedUncertainty, Is.EqualTo(0.08m));
                Assert.That(knotEval.CombinedExpandedUncertainty,     Is.EqualTo(0.08m));

                Assert.That(midEval.CorrectedValue.Value,             Is.EqualTo(350.00m));
                Assert.That(midEval.AppliedCorrection,                Is.EqualTo(-0.35m));
                Assert.That(midEval.CombinedExpandedUncertainty,      Is.EqualTo(0.06m));
                Assert.That(midEval.RawIndicatedReading.Value + midEval.AppliedCorrection, Is.EqualTo(midEval.CorrectedValue.Value));

                Assert.That(kvEval.CorrectedValue.Prefix,             Is.EqualTo(SIPrefix.Kilo));
                Assert.That(kvEval.CorrectedValue.Value,              Is.EqualTo(0.75000m));
                Assert.That(kvEval.AppliedCorrection,                 Is.EqualTo(-0.00075m));
                Assert.That(kvEval.CombinedExpandedUncertainty,       Is.EqualTo(0.00012m));
                Assert.That(kvEval.RawIndicatedReading.Value + kvEval.AppliedCorrection, Is.EqualTo(kvEval.CorrectedValue.Value));
            }
        }

        [Test]
        public void Evaluate_WithLiveRepeatabilityUncertainty_CombinesInQuadraturePerGum()
        {
            // At 350.35 V, curve U_cal = 0.06 V (k=2 -> u_cal = 0.03 V).
            // Live reading carries U_live = 0.08 V (k=2 -> u_live = 0.04 V).
            // Combined standard u = sqrt(0.03^2 + 0.04^2) = 0.05 V -> U_combined (k=2) = 0.10 V!
            var curve       = CreateSampleVoltageCurve();
            var liveWithUnc = MetrologicalValue.Parse("(350.35 ±0.08) V, k=2, p=0.95, dist=normal");

            var eval = curve.Evaluate(liveWithUnc);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(eval.InterpolatedExpandedUncertainty, Is.EqualTo(0.06m));
                Assert.That(eval.CombinedExpandedUncertainty,     Is.EqualTo(0.10m).Within(1e-24m));
                Assert.That(eval.CorrectedValue.Uncertainty?.Value, Is.EqualTo(0.10m).Within(1e-24m));
            }
        }

        [Test]
        public void Evaluate_OutOfRangeReading_ThrowsByDefaultAndExtrapolatesLinearlyWhenAllowed()
        {
            var curve      = CreateSampleVoltageCurve();
            var outOfRange = MetrologicalValue.Parse("1101.10 V");

            Assert.Throws<ArgumentOutOfRangeException>(() => curve.Evaluate(outOfRange, allowExtrapolation: false));

            var extrap = curve.Evaluate(outOfRange, allowExtrapolation: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(extrap.IsExtrapolated,           Is.True);
                Assert.That(extrap.CorrectedValue.Value,     Is.EqualTo(1100.00m));
                Assert.That(extrap.AppliedCorrection,        Is.EqualTo(-1.10m));
                Assert.That(extrap.CombinedExpandedUncertainty, Is.EqualTo(0.176m));
            }
        }

        [Test]
        public void FromDSIRealLists_StructuredRealListWithMixedPrefixesAndDescendingOrder_SortsAndNormalizes()
        {
            var refList = new DSIRealList(
            [
                MetrologicalValue.Parse("(1.000 ±0.001) kV, k=2").ToDSIReal(),
                MetrologicalValue.Parse("(500.0 ±0.5) V, k=2").ToDSIReal(),
                MetrologicalValue.Parse("(100000 ±100) mV, k=2").ToDSIReal()
            ]);

            var indList = new DSIRealList(
            [
                MetrologicalValue.Parse("1002.0 V").ToDSIReal(),
                MetrologicalValue.Parse("0.501 kV").ToDSIReal(),
                MetrologicalValue.Parse("100.2 V").ToDSIReal()
            ]);

            var curve = DCCCalibrationCurve.FromDSIRealLists(refList, indList);
            var eval  = curve.Evaluate(MetrologicalValue.Parse("501.0 V"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(curve.Points,               Has.Count.EqualTo(3));
                Assert.That(curve.Prefix,               Is.EqualTo(SIPrefix.Kilo));
                Assert.That(curve.MinimumIndicatedValue, Is.EqualTo(0.1002m));
                Assert.That(curve.MaximumIndicatedValue, Is.EqualTo(1.002m));
                Assert.That(eval.CorrectedValue.Value,  Is.EqualTo(500.0m));
                Assert.That(eval.CombinedExpandedUncertainty, Is.EqualTo(0.5m));
            }
        }

        [Test]
        public void CheckConformityAtReading_And_StaticMpeCheck_DistinguishSimpleVsGuardBandedDecisionRules()
        {
            // Reference = 100.00 V ± 0.20 V (k=2), Indicated = 100.85 V -> Error = +0.85 V.
            // For 1.0% MPE on 100.00 V -> MPE = 1.00 V.
            // Simple acceptance: |0.85| <= 1.00 -> PASS.
            // Guard-banded acceptance (MPE - U = 1.00 - 0.20 = 0.80 V): |0.85| > 0.80 -> FAIL!
            var curve = DCCCalibrationCurve.FromMetrologicalVectors(
                referencePoints:
                [
                    MetrologicalValue.Parse("(50.00 ±0.10) V, k=2"),
                    MetrologicalValue.Parse("(100.00 ±0.20) V, k=2")
                ],
                indicatedPoints:
                [
                    MetrologicalValue.Parse("50.40 V"),
                    MetrologicalValue.Parse("100.85 V")
                ]);

            var reading     = MetrologicalValue.Parse("100.85 V");
            var simpleCheck = curve.CheckConformityAtReading(reading, relativeMpePercent: 1.0m, includeExpandedUncertainty: false);
            var strictCheck = curve.CheckConformityAtReading(reading, relativeMpePercent: 1.0m, includeExpandedUncertainty: true);

            var directCheck = DCCCalibrationCurve.CheckMaximumPermissibleError(
                liveIndicatedReading:       MetrologicalValue.Parse("0.10085 kV"),
                referenceReading:           MetrologicalValue.Parse("(100.00 ±0.20) V, k=2"),
                relativeMpePercent:         1.0m,
                includeExpandedUncertainty: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(simpleCheck.IsCompliant,             Is.True);
                Assert.That(simpleCheck.MeasuredError,           Is.EqualTo(0.85m));
                Assert.That(simpleCheck.MaximumPermissibleError, Is.EqualTo(1.00m));
                Assert.That(simpleCheck.GuardBandedLimit,        Is.EqualTo(1.00m));

                Assert.That(strictCheck.IsCompliant,             Is.False);
                Assert.That(strictCheck.GuardBandedLimit,        Is.EqualTo(0.80m));

                Assert.That(directCheck.IsCompliant,             Is.False);
                Assert.That(directCheck.MeasuredError,           Is.EqualTo(0.85m));
                Assert.That(directCheck.GuardBandedLimit,        Is.EqualTo(0.80m));
            }
        }
    }

}
