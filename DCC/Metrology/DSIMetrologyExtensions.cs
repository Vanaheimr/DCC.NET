using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// High-level bridges between <c>MetrologicalCBOR.NET</c> (<see cref="MetrologicalValue"/>, strongly-typed SI structs
    /// such as <see cref="Volt"/>, <see cref="Ampere"/>, <see cref="Watt"/>, <see cref="WattHour"/>, and <see cref="StdDev{T}"/>)
    /// and the PTB D-SI v2.3.0 domain model (<see cref="DSIReal"/>, <see cref="DSIHybrid"/>, <see cref="DSIRealListXmlList"/>).
    /// </summary>
    public static class DSIMetrologyExtensions
    {
        #region MetrologicalValue ⇄ DSIReal / XElement / DSIRealListXmlList

        /// <summary>
        /// Formats the unit and SI prefix of a <see cref="MetrologicalValue"/> into PTB D-SI v2.3.0 unit notation
        /// (e.g. <c>\kilo\volt</c>, <c>\kilogram</c>, <c>\kilo\watt\hour</c>, <c>\metre\second\tothe{-2}</c>).
        /// </summary>
        public static String ToDSIUnitString(this MetrologicalValue value)
        {
            if (value.IsEmpty)
                throw new ArgumentException("Cannot format an empty MetrologicalValue without a unit of measure.", nameof(value));

            return DSIUnit.FromMetrological(value.Unit, value.Prefix).Text;
        }

        /// <summary>
        /// Converts a <see cref="MetrologicalValue"/> into a strongly-typed D-SI v2.3.0 <see cref="DSIReal"/>.
        /// </summary>
        public static DSIReal ToDSIReal(this MetrologicalValue value,
                                        String?                uniqueId         = null,
                                        String?                label            = null,
                                        DSIQuantityKindPid?    quantityKind     = null,
                                        DSIUnitPid?            unitPid          = null,
                                        Int32?                 significantDigit = null,
                                        DateTimeOffset?        dateTime         = null)
            => DSIReal.FromMetrologicalValue(value, uniqueId, label, quantityKind, unitPid, significantDigit, dateTime);

        /// <summary>
        /// Converts a <see cref="MetrologicalValue"/> directly into a schema-valid D-SI v2.3.0 <c>&lt;si:real&gt;</c> <see cref="XElement"/>.
        /// </summary>
        public static XElement ToDSIRealElement(this MetrologicalValue value,
                                                String?                label    = null,
                                                DateTimeOffset?        dateTime = null)
            => value.ToDSIReal(label: label, dateTime: dateTime).ToXml();

        /// <summary>
        /// Encodes a D-SI v2.3.0 <see cref="DSIReal"/> directly into deterministic IANA CBOR Tag <c>44252</c> (<c>0xACDC</c>) bytes
        /// (wire-compatible with <c>encodeDSIRealToMcbor</c> in <c>DCC.TS</c>).
        /// </summary>
        public static Byte[] EncodeToMcbor(this DSIReal real,
                                           Boolean      allowStandardUncertaintyFallback = true)
        {
            ArgumentNullException.ThrowIfNull(real);
            if (!real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback))
                throw new FormatException($"D-SI real quantity with unit '{real.Unit.Text}' cannot be represented as a standard MetrologicalCBOR value.");

            return mv.ToByteArray();
        }

        /// <summary>
        /// Decodes IANA CBOR Tag <c>44252</c> (<c>0xACDC</c>) bytes directly into a PTB D-SI v2.3.0 <see cref="DSIReal"/>
        /// (wire-compatible with <c>decodeDSIRealFromMcbor</c> in <c>DCC.TS</c>).
        /// </summary>
        public static DSIReal DecodeDSIRealFromMcbor(ReadOnlySpan<Byte>  mcborBytes,
                                                     String?             uniqueId         = null,
                                                     String?             label            = null,
                                                     DSIQuantityKindPid? quantityKind     = null,
                                                     DSIUnitPid?         unitPid          = null,
                                                     Int32?              significantDigit = null,
                                                     DateTimeOffset?     dateTime         = null)
            => MetrologicalValue.Parse(mcborBytes).ToDSIReal(uniqueId, label, quantityKind, unitPid, significantDigit, dateTime);

        /// <summary>
        /// Formats a D-SI v2.3.0 <see cref="DSIReal"/> into canonical <c>MetrologicalCBOR</c> measurement text
        /// (e.g. <c>"(230.00 ±0.12) V, k=2"</c>, wire-compatible with <c>formatDSIRealAsMcborText</c> in <c>DCC.TS</c>).
        /// </summary>
        public static String FormatAsMcborText(this DSIReal real,
                                               Boolean      allowStandardUncertaintyFallback = true)
        {
            ArgumentNullException.ThrowIfNull(real);
            if (!real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback))
                throw new FormatException($"D-SI real quantity with unit '{real.Unit.Text}' cannot be formatted as canonical MetrologicalCBOR text.");

            return mv.ToString();
        }

        /// <summary>
        /// Parses a canonical <c>MetrologicalCBOR</c> measurement text string directly into a PTB D-SI v2.3.0 <see cref="DSIReal"/>
        /// (wire-compatible with <c>parseDSIRealFromMcborText</c> in <c>DCC.TS</c>).
        /// </summary>
        public static DSIReal ParseDSIRealFromMcborText(String              text,
                                                        String?             uniqueId         = null,
                                                        String?             label            = null,
                                                        DSIQuantityKindPid? quantityKind     = null,
                                                        DSIUnitPid?         unitPid          = null,
                                                        Int32?              significantDigit = null,
                                                        DateTimeOffset?     dateTime         = null)
            => MetrologicalValue.Parse(text).ToDSIReal(uniqueId, label, quantityKind, unitPid, significantDigit, dateTime);

        /// <summary>
        /// Attempts to parse a D-SI v2.3.0 <c>&lt;si:real&gt;</c> <see cref="XElement"/> into a <see cref="MetrologicalValue"/>.
        /// </summary>
        public static Boolean TryParseDSIReal(XElement                                realElement,
                                              [NotNullWhen(true)] out MetrologicalValue value)
        {
            value = default;
            return DSIReal.TryParse(realElement, out var dsiReal) &&
                   dsiReal.TryToMetrologicalValue(out value);
        }

        /// <summary>
        /// Packs a sequence of <see cref="MetrologicalValue"/> calibration points into a compact D-SI v2.3.0 <see cref="DSIRealListXmlList"/>.
        /// </summary>
        public static DSIRealListXmlList ToDSIRealListXmlList(this IEnumerable<MetrologicalValue> values,
                                                              Boolean                             compactSharedUnit = true)
            => DSIRealListXmlList.FromMetrologicalValues(values, compactSharedUnit);

        /// <summary>
        /// Creates a D-SI v2.3.0 <see cref="DSIHybrid"/> pairing a coherent SI representation with a legal/customary
        /// e-mobility unit (e.g. pairing <c>kWh</c> with coherent <c>MJ</c>/<c>J</c>, or <c>Ah</c> with <c>C</c>).
        /// </summary>
        /// <remarks>
        /// In German Calibration Law (Eichrecht) and PTB DCCs for EV energy meters, energy is frequently stated as a
        /// <c>&lt;si:hybrid&gt;</c> containing both coherent SI Joules (<c>\mega\joule</c> or <c>\joule</c>) and billing
        /// kilowatt-hours (<c>\kilo\watt\hour</c>).
        /// </remarks>
        public static DSIHybrid ToDSIHybridWithCoherentSI(this MetrologicalValue value,
                                                          String?                label    = null,
                                                          DateTimeOffset?        dateTime = null)
        {
            if (value.IsEmpty)
                throw new ArgumentException("Cannot convert an empty MetrologicalValue without a unit of measure.", nameof(value));

            // WattHour -> pair coherent Joule (scaled with matching prefix where practical: kWh -> MJ, Wh -> J) + WattHour
            if (value.Unit == UnitOfMeasure.WattHour)
            {
                MetrologicalValue coherentJoule;
                if (value.Prefix == SIPrefix.Kilo)
                {
                    // 1 kWh = 3.6 MJ
                    coherentJoule = ScaleValueAndUncertainty(value, 3.6m, UnitOfMeasure.Joule, SIPrefix.Mega);
                }
                else if (value.TryToBaseUnit(out var whBase))
                {
                    // 1 Wh = 3600 J
                    coherentJoule = ScaleValueAndUncertainty(whBase, 3600m, UnitOfMeasure.Joule, SIPrefix.None);
                }
                else
                {
                    throw new OverflowException("WattHour prefix exceeds Decimal conversion range for Joule.");
                }

                return DSIHybrid.FromReals(
                    coherentJoule.ToDSIReal(label: label, quantityKind: DSIQuantityKindPid.QUDTEnergy, dateTime: dateTime),
                    value.ToDSIReal(label: label, quantityKind: DSIQuantityKindPid.QUDTEnergy, dateTime: dateTime));
            }

            // AmpereHour -> pair coherent Coulomb (1 Ah = 3.6 kC) + AmpereHour
            if (value.Unit == UnitOfMeasure.AmpereHour && value.TryToBaseUnit(out var ahBase))
            {
                var coherentCoulomb = ScaleValueAndUncertainty(ahBase, 3600m, UnitOfMeasure.Coulomb, SIPrefix.None);
                return DSIHybrid.FromReals(
                    coherentCoulomb.ToDSIReal(label: label, dateTime: dateTime),
                    value.ToDSIReal(label: label, dateTime: dateTime));
            }

            // Tonne -> pair coherent Kilogram (1 t = 1000 kg) + Tonne
            if (value.Unit == UnitOfMeasure.Tonne && value.TryToBaseUnit(out var tonneBase))
            {
                var coherentKg = ScaleValueAndUncertainty(tonneBase, 1000m, UnitOfMeasure.Gram, SIPrefix.Kilo);
                return DSIHybrid.FromReals(
                    coherentKg.ToDSIReal(label: label, unitPid: DSIUnitPid.SIDFKilogram, dateTime: dateTime),
                    value.ToDSIReal(label: label, dateTime: dateTime));
            }

            return DSIHybrid.FromReals(value.ToDSIReal(label: label, dateTime: dateTime));
        }

        #endregion

        #region Strongly-typed SI Structs & StdDev<T> ⇄ DSIReal / DSIHybrid

        /// <summary>Converts a <see cref="Volt"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Volt value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label, unitPid: prefix is null || prefix == SIPrefix.None ? DSIUnitPid.SIDFVolt : null);

        /// <summary>Converts an <see cref="Ampere"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Ampere value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label, unitPid: prefix is null || prefix == SIPrefix.None ? DSIUnitPid.SIDFAmpere : null);

        /// <summary>Converts a <see cref="Watt"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Watt value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label, quantityKind: DSIQuantityKindPid.QUDTActivePower);

        /// <summary>Converts a <see cref="WattHour"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this WattHour value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label, quantityKind: DSIQuantityKindPid.QUDTEnergy);

        /// <summary>Converts a <see cref="VoltAmpere"/> value into a <see cref="DSIReal"/> (annotated with <see cref="DSIQuantityKindPid.QUDTApparentPower"/>).</summary>
        public static DSIReal ToDSIReal(this VoltAmpere value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label, quantityKind: DSIQuantityKindPid.QUDTApparentPower);

        /// <summary>Converts a <see cref="VoltAmpereReactive"/> value into a <see cref="DSIReal"/> (annotated with <see cref="DSIQuantityKindPid.QUDTReactivePower"/>).</summary>
        public static DSIReal ToDSIReal(this VoltAmpereReactive value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label, quantityKind: DSIQuantityKindPid.QUDTReactivePower);

        /// <summary>Converts an <see cref="Ohm"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Ohm value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label);

        /// <summary>Converts a <see cref="Hertz"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Hertz value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label);

        /// <summary>Converts a <see cref="Celsius"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Celsius value, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(), uncertainty).ToDSIReal(label: label);

        /// <summary>Converts a <see cref="Kelvin"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Kelvin value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label);

        /// <summary>Converts a <see cref="Kilogram"/> value into a <see cref="DSIReal"/> (<c>\kilogram</c> by default).</summary>
        public static DSIReal ToDSIReal(this Kilogram value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label);

        /// <summary>Converts a <see cref="Meter"/> value into a <see cref="DSIReal"/>.</summary>
        public static DSIReal ToDSIReal(this Meter value, SIPrefix? prefix = null, MeasurementUncertainty? uncertainty = null, String? label = null)
            => WithUncertainty(value.AsMetrologicalValue(prefix), uncertainty).ToDSIReal(label: label);

        /// <summary>Converts a <see cref="StdDev{Volt}"/> sample summary into a <see cref="DSIReal"/> with <c>si:standardMU</c>.</summary>
        public static DSIReal ToDSIReal(this StdDev<Volt> stats, SIPrefix? prefix = null, Double? degreesOfFreedom = null, String? label = null)
            => BuildFromStdDev(stats.Mean.AsMetrologicalValue(prefix), stats.StandardDeviation.AsMetrologicalValue(prefix), degreesOfFreedom, label);

        /// <summary>Converts a <see cref="StdDev{Ampere}"/> sample summary into a <see cref="DSIReal"/> with <c>si:standardMU</c>.</summary>
        public static DSIReal ToDSIReal(this StdDev<Ampere> stats, SIPrefix? prefix = null, Double? degreesOfFreedom = null, String? label = null)
            => BuildFromStdDev(stats.Mean.AsMetrologicalValue(prefix), stats.StandardDeviation.AsMetrologicalValue(prefix), degreesOfFreedom, label);

        /// <summary>Converts a <see cref="StdDev{Watt}"/> sample summary into a <see cref="DSIReal"/> with <c>si:standardMU</c>.</summary>
        public static DSIReal ToDSIReal(this StdDev<Watt> stats, SIPrefix? prefix = null, Double? degreesOfFreedom = null, String? label = null)
            => BuildFromStdDev(stats.Mean.AsMetrologicalValue(prefix), stats.StandardDeviation.AsMetrologicalValue(prefix), degreesOfFreedom, label);

        /// <summary>Converts a <see cref="StdDev{WattHour}"/> sample summary into a <see cref="DSIReal"/> with <c>si:standardMU</c>.</summary>
        public static DSIReal ToDSIReal(this StdDev<WattHour> stats, SIPrefix? prefix = null, Double? degreesOfFreedom = null, String? label = null)
            => BuildFromStdDev(stats.Mean.AsMetrologicalValue(prefix), stats.StandardDeviation.AsMetrologicalValue(prefix), degreesOfFreedom, label);

        /// <summary>Attempts to extract a <see cref="Volt"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToVolt(this DSIReal real, out Volt volt)
        {
            volt = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToVolt(out volt);
        }

        /// <summary>Attempts to extract an <see cref="Ampere"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToAmpere(this DSIReal real, out Ampere ampere)
        {
            ampere = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToAmpere(out ampere);
        }

        /// <summary>Attempts to extract a <see cref="Watt"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToWatt(this DSIReal real, out Watt watt)
        {
            watt = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToWatt(out watt);
        }

        /// <summary>Attempts to extract a <see cref="WattHour"/> value from a <see cref="DSIReal"/> (or from Joules if converted via <see cref="DSIHybrid"/>).</summary>
        public static Boolean TryToWattHour(this DSIReal real, out WattHour wattHour)
        {
            wattHour = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToWattHour(out wattHour);
        }

        /// <summary>Attempts to extract a <see cref="WattHour"/> value from a <see cref="DSIHybrid"/> (preferring <c>Wh</c>/<c>kWh</c>, or converting from coherent <c>J</c>/<c>MJ</c>).</summary>
        public static Boolean TryToWattHour(this DSIHybrid hybrid, out WattHour wattHour)
        {
            wattHour = default;
            if (hybrid.TryGetMetrologicalValue(out var whMv, preferredUnit: UnitOfMeasure.WattHour) &&
                whMv.TryToWattHour(out wattHour))
            {
                return true;
            }

            if (hybrid.TryGetMetrologicalValue(out var jouleMv, preferredUnit: UnitOfMeasure.Joule) &&
                jouleMv.TryToBaseUnit(out var jouleBase))
            {
                wattHour = WattHour.FromWh(jouleBase.Value / 3600m);
                return true;
            }

            return false;
        }

        /// <summary>Attempts to extract a <see cref="VoltAmpere"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToVoltAmpere(this DSIReal real, out VoltAmpere voltAmpere)
        {
            voltAmpere = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToVoltAmpere(out voltAmpere);
        }

        /// <summary>Attempts to extract a <see cref="VoltAmpereReactive"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToVoltAmpereReactive(this DSIReal real, out VoltAmpereReactive varValue)
        {
            varValue = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToVoltAmpereReactive(out varValue);
        }

        /// <summary>Attempts to extract an <see cref="Ohm"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToOhm(this DSIReal real, out Ohm ohm)
        {
            ohm = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToOhm(out ohm);
        }

        /// <summary>Attempts to extract a <see cref="Celsius"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToCelsius(this DSIReal real, out Celsius celsius)
        {
            celsius = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToCelsius(out celsius);
        }

        /// <summary>Attempts to extract a <see cref="Kilogram"/> value from a <see cref="DSIReal"/>.</summary>
        public static Boolean TryToKilogram(this DSIReal real, out Kilogram kilogram)
        {
            kilogram = default;
            return real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true) && mv.TryToKilogram(out kilogram);
        }

        #endregion

        private static MetrologicalValue WithUncertainty(MetrologicalValue mv, MeasurementUncertainty? uncertainty)
            => uncertainty.HasValue
                   ? new MetrologicalValue(mv.Value, mv.Unit, mv.Prefix, uncertainty.Value)
                   : mv;

        private static DSIReal BuildFromStdDev(MetrologicalValue mean,
                                               MetrologicalValue sd,
                                               Double?           degreesOfFreedom,
                                               String?           label)
        {
            var mu = new MeasurementUncertainty(
                Value:            sd.Value,
                Distribution:     UncertaintyDistribution.Normal,
                DegreesOfFreedom: degreesOfFreedom);

            return new MetrologicalValue(mean.Value, mean.Unit, mean.Prefix, mu).ToDSIReal(label: label);
        }

        private static MetrologicalValue ScaleValueAndUncertainty(MetrologicalValue source,
                                                                  Decimal           factor,
                                                                  UnitOfMeasure     targetUnit,
                                                                  SIPrefix          targetPrefix)
        {
            MeasurementUncertainty? scaledMu = null;
            if (source.Uncertainty is { } u)
            {
                scaledMu = new MeasurementUncertainty(
                    Value:               u.Value * factor,
                    CoverageFactor:      u.HasExplicitCoverageFactor || u.CoverageFactor != 1m ? u.CoverageFactor : null,
                    CoverageProbability: u.CoverageProbability,
                    Distribution:        u.Distribution == UncertaintyDistribution.Unspecified ? null : u.Distribution,
                    DegreesOfFreedom:    u.DegreesOfFreedom);
            }

            return new MetrologicalValue(source.Value * factor, targetUnit, targetPrefix, scaledMu);
        }
    }

}
