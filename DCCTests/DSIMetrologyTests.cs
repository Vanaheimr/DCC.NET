using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DSIMetrologyTests
    {
        private static String MinimalExamplePath
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml");

        [Test]
        public void ToDSIUnitString_FormatsPrefixedCoherentAndCompoundUnits()
        {
            var kilovolt     = new MetrologicalValue(0.800m, UnitOfMeasure.Volt,     SIPrefix.Kilo);
            var kilogram     = new MetrologicalValue(1.500m, UnitOfMeasure.Gram,     SIPrefix.Kilo);
            var kilowattHour = new MetrologicalValue(42.50m, UnitOfMeasure.WattHour, SIPrefix.Kilo);
            var celsius      = new MetrologicalValue(23.1m,  UnitOfMeasure.Celsius);
            var acceleration = new MetrologicalValue(
                9.81m,
                new UnitExpression([new UnitFactor(UnitOfMeasure.Meter, 1), new UnitFactor(UnitOfMeasure.Second, -2)]));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(kilovolt.ToDSIUnitString(),     Is.EqualTo(@"\kilo\volt"));
                Assert.That(kilogram.ToDSIUnitString(),     Is.EqualTo(@"\kilogram"));
                Assert.That(kilowattHour.ToDSIUnitString(), Is.EqualTo(@"\kilo\watt\hour"));
                Assert.That(celsius.ToDSIUnitString(),      Is.EqualTo(@"\degreecelsius"));
                Assert.That(acceleration.ToDSIUnitString(), Is.EqualTo(@"\metre\second\tothe{-2}"));
            }
        }

        [Test]
        public void ExpandedUncertainty_RoundtripsBetweenMetrologicalValueAndDSIReal()
        {
            var uncertainty = new MeasurementUncertainty(
                Value:               0.12m,
                CoverageFactor:      2m,
                CoverageProbability: 0.95,
                Distribution:        UncertaintyDistribution.Normal,
                DegreesOfFreedom:    50);

            var original = new MetrologicalValue(
                Value:       800.00m,
                Unit:        UnitOfMeasure.Volt,
                Prefix:      SIPrefix.None,
                Uncertainty: uncertainty);

            var dsiElement = original.ToDSIRealElement(label: "U_DC");
            var parsedOk   = DSIMetrologyExtensions.TryParseDSIReal(dsiElement, out var roundtripped);

            Assert.That(parsedOk,     Is.True);
            Assert.That(roundtripped, Is.EqualTo(original));
        }

        [Test]
        public void StandardUncertainty_RoundtripsBetweenMetrologicalValueAndDSIReal()
        {
            var original = new MetrologicalValue(
                Value:       16.000m,
                Unit:        UnitOfMeasure.Ampere,
                Prefix:      SIPrefix.Milli,
                Uncertainty: new MeasurementUncertainty(0.004m));

            var dsiElement = original.ToDSIRealElement();
            var parsedOk   = DSIMetrologyExtensions.TryParseDSIReal(dsiElement, out var roundtripped);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(parsedOk, Is.True);
                Assert.That(
                    dsiElement.Element(DCCSchema.SINamespace + "measurementUncertaintyUnivariate")
                              ?.Element(DCCSchema.SINamespace + "standardMU"),
                    Is.Not.Null);
                Assert.That(roundtripped, Is.EqualTo(original));
            }
        }

        [Test]
        public void DCCWithMetrologicalCBORQuantity_PassesFullOfflineV340SchemaValidation()
        {
            var doc = XDocument.Load(MinimalExamplePath);
            var dcc = DCCSchema.Namespace;

            var calibratedVoltage = new MetrologicalValue(
                Value:  800.00m,
                Unit:   UnitOfMeasure.Volt,
                Prefix: SIPrefix.None,
                Uncertainty: new MeasurementUncertainty(
                    Value:               0.12m,
                    CoverageFactor:      2m,
                    CoverageProbability: 0.95,
                    Distribution:        UncertaintyDistribution.Normal,
                    DegreesOfFreedom:    50));

            var calibratedEnergy = new MetrologicalValue(
                Value:  50.000m,
                Unit:   UnitOfMeasure.WattHour,
                Prefix: SIPrefix.Kilo,
                Uncertainty: new MeasurementUncertainty(
                    Value:               0.025m,
                    CoverageFactor:      2m,
                    CoverageProbability: 0.95,
                    Distribution:        UncertaintyDistribution.Normal));

            // Add new v3.4.0 reportTitle and replace minimal placeholder <dcc:text> with real D-SI v2.3.0 <dcc:quantity> measurements
            doc.Root!.AddFirst(
                new XElement(
                    dcc + "reportTitle",
                    new XElement(dcc + "content", new XAttribute("lang", "en"), "DC Fast Charger Calibration Certificate")));

            var dataElement = doc.Descendants(dcc + "data").Single();
            dataElement.ReplaceNodes(
                new XElement(
                    dcc + "quantity",
                    new XAttribute("refType", "basic_measuredValue"),
                    new XElement(dcc + "name", new XElement(dcc + "content", "DC Output Voltage")),
                    calibratedVoltage.ToDSIRealElement(label: "U_out", dateTime: new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero))),
                new XElement(
                    dcc + "quantity",
                    new XAttribute("refType", "basic_measuredValue"),
                    new XElement(dcc + "name", new XElement(dcc + "content", "Delivered DC Energy")),
                    calibratedEnergy.ToDSIRealElement(label: "E_DC")));

            var validationResult = DCCSchema.Validate(doc);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(validationResult.IsValid,  Is.True, String.Join(Environment.NewLine, validationResult.Errors));
                Assert.That(validationResult.Errors,   Is.Empty);
                Assert.That(validationResult.Warnings, Is.Empty);
            }
        }
    }

}
