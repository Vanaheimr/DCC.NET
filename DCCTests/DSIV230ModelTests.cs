using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC.Tests
{

    [TestFixture]
    public sealed class DSIV230ModelTests
    {
        [Test]
        public void PreservesBothConstantUncertainties()
        {
            var si = DCCSchema.SINamespace;
            var xml = XElement.Parse($"""
                <constant xmlns="{si}">
                  <value>1.200</value><unit>\volt</unit>
                  <uncertainty>0.00500</uncertainty><valueStandardMU>0.0040</valueStandardMU>
                </constant>
                """);
            var constant = (DSIConstant) DSIQuantity.Parse(xml);
            Assert.That(constant.LegacyUncertainty, Is.EqualTo(0.00500m));
            Assert.That(constant.ToXml().Element(si + "uncertainty")?.Value, Is.EqualTo("0.00500"));
            Assert.That(constant.ToXml().Element(si + "valueStandardMU")?.Value, Is.EqualTo("0.0040"));
        }

        [Test]
        public void PreservesHistoricRowWrapper()
        {
            var si = DCCSchema.SINamespace;
            var xml = XElement.Parse($"""
                <realList xmlns="{si}">
                  <listUnit>\volt</listUnit><listsignificantDigit>4</listsignificantDigit>
                  <real><value>1.200</value><measurementUncertaintyUnivaraite>
                    <standardMU><valueStandardMU>0.050</valueStandardMU></standardMU>
                  </measurementUncertaintyUnivaraite></real>
                </realList>
                """);
            Assert.That(DSIRealList.TryParse(xml, out var list), Is.True);
            Assert.That(list!.LegacyDigit, Is.True);
            Assert.That(list.Items[0].LegacyRowWrapper, Is.True);
            Assert.That(list.ToXml().Descendants(si + "measurementUncertaintyUnivaraite").Count(), Is.EqualTo(1));
        }

        [Test]
        public void RejectsHistoricRegionWithoutCovariance()
        {
            var xml = XElement.Parse($"""
                <complex xmlns="{DCCSchema.SINamespace}">
                  <valueReal>1</valueReal><valueImag>0</valueImag><unit>\volt</unit>
                  <rectangularRegion><coverageFactor>2</coverageFactor><coverageProbability>0.95</coverageProbability></rectangularRegion>
                </complex>
                """);
            Assert.That(DSIComplex.TryParse(xml, out _), Is.False);
        }

        [Test]
        public void PreservesLegacyScalarUncertainty()
        {
            var si = DCCSchema.SINamespace;
            var xml = XElement.Parse($"""
                <real xmlns="{si}">
                  <value>10</value><unit>\volt</unit>
                  <expandedUnc>
                    <uncertainty>0.100</uncertainty><coverageFactor>2</coverageFactor>
                    <coverageProbability>0.95</coverageProbability>
                  </expandedUnc>
                </real>
                """);
            var real = (DSIReal) DSIQuantity.Parse(xml);
            Assert.That(real.Uncertainty is DSIExpandedMU { IsLegacy: true, ValueExpandedMU: 0.100m, CoverageFactor: 2m, CoverageProbability: 0.95 }, Is.True);
            Assert.That(real.ToXml().Element(si + "expandedUnc")?.Element(si + "uncertainty")?.Value, Is.EqualTo("0.100"));
        }

        [Test]
        public void BroadcastsEachIntervalColumnIndependently()
        {
            var si = DCCSchema.SINamespace;
            var xml = XElement.Parse($"""
                <realListXMLList xmlns="{si}">
                  <valueXMLList>1 2 3</valueXMLList><unitXMLList>\volt</unitXMLList>
                  <measurementUncertaintyUnivariateXMLList>
                    <coverageIntervalMUXMLList>
                      <valueStandardMUXMLList>0.100</valueStandardMUXMLList>
                      <intervalMinXMLList>0.9 1.9 2.9</intervalMinXMLList>
                      <intervalMaxXMLList>1.1 2.1 3.1</intervalMaxXMLList>
                      <coverageProbabilityXMLList>0.95</coverageProbabilityXMLList>
                      <distributionXMLList>normal</distributionXMLList>
                      <distrParameter1XMLList>0.01 0.020 0.03</distrParameter1XMLList>
                      <distrParameter2XMLList>0.400</distrParameter2XMLList>
                      <degreesOfFreedomXMLList>10 INF 12</degreesOfFreedomXMLList>
                    </coverageIntervalMUXMLList>
                  </measurementUncertaintyUnivariateXMLList>
                </realListXMLList>
                """);
            var list = (DSIRealListXmlList) DSIQuantity.Parse(xml);
            Assert.That(list.UnivariateUncertainties, Has.Count.EqualTo(3));
            Assert.That(list.UnivariateUncertainties![1], Is.EqualTo(
                new DSICoverageIntervalMU(0.100m, 1.9m, 2.1m, 0.95, "normal", 0.020m, 0.400m, Double.PositiveInfinity)));
            Assert.That(list.ToXml().Descendants(si + "distrParameter1XMLList").Single().Value, Is.EqualTo("0.01 0.020 0.03"));
            xml.Descendants(si + "distrParameter1XMLList").Single().Value = "0.01 0.02";
            Assert.That(DSIRealListXmlList.TryParse(xml, out _), Is.False);
        }

        [Test]
        public void ChecksFullCovarianceExactlyWithoutChangingEntries()
        {
            static DSICovarianceMatrix Matrix(params Decimal[][] columns)
                => new(columns.Select(col => col.Select(v => new DSICovarianceComponent(v, @"\volt\tothe{2}"))));
            static DSICovarianceMatrix Equicorrelation(Decimal x)
                => Matrix([1, x, x], [x, 1, x], [x, x, 1]);

            Assert.That(Equicorrelation(-0.4999999999999999999999999999m).IsPositiveSemidefinite(), Is.True);
            var singular = Equicorrelation(-0.5000m);
            var before = singular.ToXmlList();
            Assert.That(singular.IsPositiveSemidefinite(), Is.True);
            Assert.That(XNode.DeepEquals(singular.ToXmlList(), before), Is.True);
            Assert.That(Equicorrelation(-0.5000000000000000000000000001m).IsPositiveSemidefinite(), Is.False);
            Assert.That(Matrix([0, 0, 0], [0, 4, 2], [0, 2, 1]).IsPositiveSemidefinite(), Is.True);
            Assert.That(Matrix([4, 2, 0], [2, 1, 1], [0, 1, 2]).IsPositiveSemidefinite(), Is.False);
            Assert.That(Matrix([1, 0], [1, 1]).IsPositiveSemidefinite(), Is.False);
            Assert.That(Matrix([-1]).IsPositiveSemidefinite(), Is.False);
            Assert.That(Matrix([0]).IsPositiveSemidefinite(), Is.True);
        }

        [Test]
        public void CovarianceVerdictRequiresComparableUnits()
        {
            var v = new DSICovarianceComponent(1, @"\volt\tothe{2}");
            var a = new DSICovarianceComponent(1, @"\ampere\tothe{2}");
            var cross = new DSICovarianceComponent(1, @"\volt\ampere");
            Assert.That(new DSICovarianceMatrix([[v, cross], [cross, a]]).IsPositiveSemidefinite(), Is.True);
            Assert.That(new DSICovarianceMatrix([[v, a], [a, a]]).IsPositiveSemidefinite(), Is.Null);
        }

        private static String MinimalExamplePath
            => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestAssets", "minimal_v3.4.0.xml");

        [Test]
        public void DSIUnit_MultiPrefixCompoundUnit_NormalizesToMetrologicalValueWhilePreservingRawXml()
        {
            // \milli\volt\kilo\ohm\tothe{-1} = 10^-3 * (10^3)^-1 V*Ohm^-1 = 10^-6 V*Ohm^-1 (micro)
            var dsiReal = new DSIReal(
                Value:       25.0m,
                Unit:        new DSIUnit(@"\milli\volt\kilo\ohm\tothe{-1}"),
                Uncertainty: new DSIStandardMU(0.5m));

            var ok = dsiReal.TryToMetrologicalValue(out var mv);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ok,           Is.True);
                Assert.That(mv.Value,     Is.EqualTo(25.0m));
                Assert.That(mv.Prefix,    Is.EqualTo(SIPrefix.Micro));
                Assert.That(dsiReal.ToXml().Element(DCCSchema.SINamespace + "unit")?.Value,
                            Is.EqualTo(@"\milli\volt\kilo\ohm\tothe{-1}"));
            }
        }

        [Test]
        public void ElectrotechnicalPower_DisambiguatesActiveApparentAndReactivePowerViaQuantityKindPid()
        {
            var active   = Watt.FromKW(22.0m).ToDSIReal(SIPrefix.Kilo);
            var apparent = VoltAmpere.FromKVA(22.5m).ToDSIReal(SIPrefix.Kilo);
            var reactive = VoltAmpereReactive.FromKVAr(4.7m).ToDSIReal(SIPrefix.Kilo);

            var activeXml   = DSIReal.Parse(active.ToXml());
            var apparentXml = DSIReal.Parse(apparent.ToXml());
            var reactiveXml = DSIReal.Parse(reactive.ToXml());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(activeXml.TryToWatt(out var w),                   Is.True);
                Assert.That(w.kW,                                             Is.EqualTo(22.0m));

                Assert.That(apparentXml.Unit.Text,                            Is.EqualTo(@"\kilo\volt\ampere"));
                Assert.That(apparentXml.TryToVoltAmpere(out var va),          Is.True);
                Assert.That(va.kVA,                                           Is.EqualTo(22.5m));

                Assert.That(reactiveXml.Unit.Text,                            Is.EqualTo(@"\kilo\volt\ampere"));
                Assert.That(reactiveXml.TryToVoltAmpereReactive(out var var), Is.True);
                Assert.That(var.kVAr,                                         Is.EqualTo(4.7m));
            }
        }

        [Test]
        public void DSIRealInterval_And_MetrologicalCompatibility_EvaluateAcrossSIPrefixes()
        {
            // [207.0, 253.0) V grid voltage tolerance window
            var interval = new DSIRealInterval(
                LowerBound:          207.0m,
                UpperBound:          253.0m,
                Unit:                @"\volt",
                LowerBoundInclusive: true,
                UpperBoundInclusive: false,
                Label:               "EN 50160 Grid Voltage Window",
                UnitPid:             DSIUnitPid.SIDFVolt,
                QuantityKind:        DSIQuantityKindPid.QUDTVoltage);

            // Certified reference point: 800.00 V ± 0.20 V (k=2)
            var certPoint = Volt.FromV(800.00m).ToDSIReal(
                uncertainty: new MeasurementUncertainty(0.20m, CoverageFactor: 2m, CoverageProbability: 0.95));

            var liveInSpec  = MetrologicalValue.Parse("0.80015 kV");
            var liveOutSpec = MetrologicalValue.Parse("0.80050 kV");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(interval.Contains(MetrologicalValue.Parse("0.207 kV")), Is.True);
                Assert.That(interval.Contains(MetrologicalValue.Parse("230.0 V")),  Is.True);
                Assert.That(interval.Contains(MetrologicalValue.Parse("0.253 kV")), Is.False); // exclusive upper bound

                Assert.That(certPoint.IsCompatibleWith(liveInSpec),  Is.True);
                Assert.That(certPoint.IsCompatibleWith(liveOutSpec), Is.False);
            }
        }

        [Test]
        public void DSIHybrid_EichrechtEnergy_PairsCoherentMegajouleWithKilowattHourAndVerifiesConsistency()
        {
            var billingEnergy = new MetrologicalValue(
                Value:       50.000m,
                Unit:        UnitOfMeasure.WattHour,
                Prefix:      SIPrefix.Kilo,
                Uncertainty: new MeasurementUncertainty(0.025m, CoverageFactor: 2m, CoverageProbability: 0.95, Distribution: UncertaintyDistribution.Normal));

            var hybrid       = billingEnergy.ToDSIHybridWithCoherentSI(label: "Delivered Energy");
            var parsedHybrid = (DSIHybrid) DSIQuantity.Parse(hybrid.ToXml());

            var tamperedHybrid = DSIHybrid.FromReals(
                new DSIReal(181.000m, @"\mega\joule"), // wrong: 50 kWh is 180 MJ, not 181 MJ
                new DSIReal(50.000m,  @"\kilo\watt\hour"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(parsedHybrid.Representations,               Has.Count.EqualTo(2));
                Assert.That(parsedHybrid.AreRealsPhysicallyConsistent(), Is.True);
                Assert.That(tamperedHybrid.AreRealsPhysicallyConsistent(), Is.False);

                Assert.That(parsedHybrid.TryToWattHour(out var wh),     Is.True);
                Assert.That(wh.kWh,                                     Is.EqualTo(50.000m));
            }
        }

        [Test]
        public void StdDevSamples_BridgeDirectlyToDSIRealWithStandardMU()
        {
            WattHour[] samples =
            [
                WattHour.FromWh(25_248m),
                WattHour.FromWh(25_251m),
                WattHour.FromWh(25_250m),
                WattHour.FromWh(25_251m)
            ];

            var stats   = samples.StdDev(IsSampleData: true);
            var dsiReal = stats.ToDSIReal(SIPrefix.Kilo, degreesOfFreedom: 3, label: "Repeatability Test");
            var parsed  = DSIReal.Parse(dsiReal.ToXml());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(parsed.Unit.Text,   Is.EqualTo(@"\kilo\watt\hour"));
                Assert.That(parsed.Uncertainty, Is.InstanceOf<DSIStandardMU>());
                Assert.That(parsed.TryToWattHour(out var meanWh), Is.True);
                Assert.That(meanWh.Value, Is.EqualTo(25_250m));
            }
        }

        [Test]
        public void FullDSIV230ShowcaseCertificate_RoundtripsAndPassesOfflineDCCV340Validation()
        {
            var doc = XDocument.Load(MinimalExamplePath);
            var dcc = DCCSchema.Namespace;

            // 1. Input quantities + DependenciesMU & CoverageIntervalMU
            var inputRefVoltage = new DSIReal(
                Value:        800.000m,
                Unit:         @"\volt",
                UniqueId:     "q_u_ref",
                Label:        "Reference Voltage",
                QuantityKind: DSIQuantityKindPid.QUDTVoltage,
                UnitPid:      DSIUnitPid.SIDFVolt,
                SignificantDigit: -3,
                Uncertainty:  new DSIStandardMU(
                    ValueStandardMU:  0.020m,
                    Distribution:     "normal",
                    DegreesOfFreedom: 50,
                    Correlations:     new DSICorrelations([0.25], ["q_i_ref"])));

            var dependentPower = new DSIReal(
                Value:        240.00m,
                Unit:         @"\kilo\watt",
                UniqueId:     "q_p_dc",
                Label:        "Combined DC Power",
                QuantityKind: DSIQuantityKindPid.QUDTActivePower,
                Uncertainty:  new DSIDependenciesMU(
                    inputQuantityIds:          ["q_u_ref", "q_i_ref"],
                    valueContributionsMU:      [0.06m, 0.08m],
                    valueStandardMU:           0.10m,
                    labels:                    ["VoltageContribution", "CurrentContribution"],
                    effectiveDegreesOfFreedom: 42));

            var asymmetricTemp = new DSIReal(
                Value:       23.0m,
                Unit:        @"\degreecelsius",
                Label:       "Ambient Temperature",
                Uncertainty: new DSICoverageIntervalMU(
                    ValueStandardMU:     0.3m,
                    IntervalMin:         22.4m,
                    IntervalMax:         23.7m,
                    CoverageProbability: 0.95,
                    Distribution:        "rectangular"));

            // 2. RealInterval (new in DCC v3.4.0 primitiveQuantityGroup)
            var operatingInterval = new DSIRealInterval(
                LowerBound:          150.0m,
                UpperBound:          1000.0m,
                Unit:                @"\volt",
                LowerBoundInclusive: true,
                UpperBoundInclusive: true,
                Label:               "Certified DC Voltage Range",
                UnitPid:             DSIUnitPid.SIDFVolt);

            // 3. Constant
            var elementaryCharge = new DSIConstant(
                Value:           1.602176634e-19m,
                Unit:            @"\coulomb",
                Label:           "Elementary charge e",
                ValueStandardMU: 0m);

            // 4. Hybrid (MJ + kWh)
            var hybridEnergy = MetrologicalValue
                .Parse("(50.000 ±0.025) kWh, k=2, p=0.95, dist=normal")
                .ToDSIHybridWithCoherentSI(label: "Calibration Energy Pulse");

            // 5. Complex (AC Grid Impedance in Cartesian & Polar + 2x2 Ellipsoidal Covariance Matrix)
            var cov2x2 = new DSICovarianceMatrix(
            [
                [new DSICovarianceComponent(0.0004m, @"\ohm\tothe{2}"), new DSICovarianceComponent(0.0001m, @"\ohm\tothe{2}")],
                [new DSICovarianceComponent(0.0001m, @"\ohm\tothe{2}"), new DSICovarianceComponent(0.0009m, @"\ohm\tothe{2}")]
            ]);

            var acImpedance = DSIComplex.FromCartesian(
                valueReal:            0.120m,
                valueImag:            0.045m,
                unit:                 @"\ohm",
                label:                "AC Loop Impedance Z",
                componentUniqueIds:   ("z_re", "z_im"),
                unitPid:              DSIUnitPid.SIDFOhm,
                bivariateUncertainty: new DSIRegionMU(DSIRegionKind.Ellipsoidal, cov2x2, CoverageFactor: 2m, CoverageProbability: 0.95, Distribution: "normal"));

            var acPhasorList = DSIComplexListXmlList.FromPolar(
                magnitudes: [230.1m, 229.8m, 230.3m],
                phases:     [0.0m, -120.0m, 120.0m],
                units:      [@"\volt"],
                phaseUnits: [@"\degree"],
                labels:     ["L1", "L2", "L3"]);

            // 6. Multi-point DC Current Calibration Curve as compact <si:realListXMLList>
            MetrologicalValue[] currentCurvePoints =
            [
                MetrologicalValue.Parse("(50.00 ±0.05) A, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(150.00 ±0.10) A, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(300.00 ±0.18) A, k=2, p=0.95, dist=normal"),
                MetrologicalValue.Parse("(500.00 ±0.30) A, k=2, p=0.95, dist=normal")
            ];
            var currentXmlList = currentCurvePoints.ToDSIRealListXmlList();

            // 7. Composite <si:list> containing <si:realList>, <si:realListXMLList>, and <si:complexList>
            var compositeMatrixList = new DSIList(
                children:
                [
                    new DSIRealList(
                        items:                     [new DSIReal(50.01m, @"\ampere"), new DSIReal(150.03m, @"\ampere")],
                        label:                     "DUT Readings",
                        listUnit:                  @"\ampere",
                        listUnivariateUncertainty: new DSIExpandedMU(0.05m, 2m, 0.95, "normal")),
                    currentXmlList,
                    new DSIComplexList(
                        items:    [acImpedance],
                        label:    "Impedance Vector",
                        listUnit: @"\ohm")
                ],
                label: "Composite Calibration Table");

            IDSIQuantity[] allQuantities =
            [
                inputRefVoltage,
                dependentPower,
                asymmetricTemp,
                operatingInterval,
                elementaryCharge,
                hybridEnergy,
                acImpedance,
                acPhasorList,
                currentXmlList,
                compositeMatrixList
            ];

            // Roundtrip every single D-SI v2.3.0 quantity via XML and embed all of them into a DCC v3.4.0 certificate
            var dccQuantityElements = new List<XElement>(allQuantities.Length);
            for (var idx = 0; idx < allQuantities.Length; idx++)
            {
                var xml          = allQuantities[idx].ToXml();
                var roundtripped = DSIQuantity.Parse(xml);

                Assert.That(roundtripped.ElementName, Is.EqualTo(allQuantities[idx].ElementName));

                dccQuantityElements.Add(
                    new XElement(
                        dcc + "quantity",
                        new XElement(dcc + "name", new XElement(dcc + "content", $"Quantity_{idx + 1}")),
                        roundtripped.ToXml()));
            }

            // Verify 4-point current curve roundtrips back to exact MetrologicalValue[]
            var parsedCurrentList = (DSIRealListXmlList) DSIQuantity.Parse(currentXmlList.ToXml());
            Assert.That(parsedCurrentList.TryToMetrologicalValues(out var roundtrippedCurve), Is.True);
            Assert.That(roundtrippedCurve, Is.EqualTo(currentCurvePoints));

            var dataElement = doc.Descendants(dcc + "data").Single();
            dataElement.ReplaceNodes(dccQuantityElements);

            var validation = DCCSchema.Validate(doc);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(validation.IsValid,  Is.True, String.Join(Environment.NewLine, validation.Errors));
                Assert.That(validation.Errors,   Is.Empty);
                Assert.That(validation.Warnings, Is.Empty);
            }
        }
    }

}
