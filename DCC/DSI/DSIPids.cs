using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Identifies the ontology framework referenced by a D-SI v2.3.0 persistent identifier (PID).
    /// </summary>
    public enum DSIPidFramework : Byte
    {
        /// <summary>
        /// BIPM SI Digital Framework / SI Reference Point (<c>https://si-digital-framework.org/...</c>).
        /// </summary>
        SIDF = 0,

        /// <summary>
        /// QUDT v3 ontology (<c>http://qudt.org/vocab/...</c>).
        /// </summary>
        QUDT = 1
    }

    /// <summary>
    /// Represents a D-SI v2.3.0 unit persistent identifier (<c>si:unitPidSIDF</c> or <c>si:unitPidQUDT</c>).
    /// </summary>
    /// <param name="Framework">The ontology framework (<see cref="DSIPidFramework.SIDF"/> or <see cref="DSIPidFramework.QUDT"/>).</param>
    /// <param name="Pid">The persistent identifier URI.</param>
    public readonly record struct DSIUnitPid(DSIPidFramework Framework, String Pid)
    {
        /// <summary>BIPM SIDF PID for the volt (<c>V</c>).</summary>
        public static readonly DSIUnitPid SIDFVolt = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/volt");

        /// <summary>BIPM SIDF PID for the ampere (<c>A</c>).</summary>
        public static readonly DSIUnitPid SIDFAmpere = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/ampere");

        /// <summary>BIPM SIDF PID for the watt (<c>W</c>).</summary>
        public static readonly DSIUnitPid SIDFWatt = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/watt");

        /// <summary>BIPM SIDF PID for the joule (<c>J</c>).</summary>
        public static readonly DSIUnitPid SIDFJoule = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/joule");

        /// <summary>BIPM SIDF PID for the ohm (<c>Ω</c>).</summary>
        public static readonly DSIUnitPid SIDFOhm = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/ohm");

        /// <summary>BIPM SIDF PID for the hertz (<c>Hz</c>).</summary>
        public static readonly DSIUnitPid SIDFHertz = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/hertz");

        /// <summary>BIPM SIDF PID for the kelvin (<c>K</c>).</summary>
        public static readonly DSIUnitPid SIDFKelvin = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/kelvin");

        /// <summary>BIPM SIDF PID for the degree Celsius (<c>°C</c>).</summary>
        public static readonly DSIUnitPid SIDFDegreeCelsius = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/degreeCelsius");

        /// <summary>BIPM SIDF PID for the kilogram (<c>kg</c>).</summary>
        public static readonly DSIUnitPid SIDFKilogram = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/kilogram");

        /// <summary>BIPM SIDF PID for the metre (<c>m</c>).</summary>
        public static readonly DSIUnitPid SIDFMetre = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/metre");

        /// <summary>BIPM SIDF PID for the second (<c>s</c>).</summary>
        public static readonly DSIUnitPid SIDFSecond = new(DSIPidFramework.SIDF, "https://si-digital-framework.org/SI/units/second");

        /// <summary>QUDT v3 PID for the kilowatt-hour (<c>kWh</c>).</summary>
        public static readonly DSIUnitPid QUDTKilowattHour = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/unit/KiloW-HR");

        /// <summary>QUDT v3 PID for the watt-hour (<c>Wh</c>).</summary>
        public static readonly DSIUnitPid QUDTWattHour = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/unit/W-HR");

        internal XElement ToXml(String baseName = "unitPid")
        {
            var suffix = Framework == DSIPidFramework.SIDF ? "SIDF" : "QUDT";
            return new XElement(DCCSchema.SINamespace + $"{baseName}{suffix}", Pid);
        }

        internal static DSIUnitPid? TryReadFrom(XElement parent, String baseName = "unitPid")
        {
            var si = DCCSchema.SINamespace;

            if (parent.Element(si + $"{baseName}SIDF") is { } sidf && !String.IsNullOrWhiteSpace(sidf.Value))
                return new DSIUnitPid(DSIPidFramework.SIDF, sidf.Value.Trim());

            if (parent.Element(si + $"{baseName}QUDT") is { } qudt && !String.IsNullOrWhiteSpace(qudt.Value))
                return new DSIUnitPid(DSIPidFramework.QUDT, qudt.Value.Trim());

            return null;
        }
    }

    /// <summary>
    /// Represents a D-SI v2.3.0 quantity-kind persistent identifier (<c>si:quantityTypeSIDF</c> or <c>si:quantityTypeQUDT</c>).
    /// </summary>
    /// <param name="Framework">The ontology framework (<see cref="DSIPidFramework.SIDF"/> or <see cref="DSIPidFramework.QUDT"/>).</param>
    /// <param name="Pid">The persistent identifier URI.</param>
    public readonly record struct DSIQuantityKindPid(DSIPidFramework Framework, String Pid)
    {
        /// <summary>QUDT quantity kind for active electric power (<c>W</c>).</summary>
        public static readonly DSIQuantityKindPid QUDTActivePower = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/quantitykind/ActivePower");

        /// <summary>QUDT quantity kind for apparent electric power (<c>VA</c>).</summary>
        public static readonly DSIQuantityKindPid QUDTApparentPower = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/quantitykind/ApparentPower");

        /// <summary>QUDT quantity kind for reactive electric power (<c>var</c>).</summary>
        public static readonly DSIQuantityKindPid QUDTReactivePower = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/quantitykind/ReactivePower");

        /// <summary>QUDT quantity kind for electric potential difference / voltage (<c>V</c>).</summary>
        public static readonly DSIQuantityKindPid QUDTVoltage = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/quantitykind/Voltage");

        /// <summary>QUDT quantity kind for electric current (<c>A</c>).</summary>
        public static readonly DSIQuantityKindPid QUDTElectricCurrent = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/quantitykind/ElectricCurrent");

        /// <summary>QUDT quantity kind for energy (<c>J</c> / <c>Wh</c>).</summary>
        public static readonly DSIQuantityKindPid QUDTEnergy = new(DSIPidFramework.QUDT, "http://qudt.org/vocab/quantitykind/Energy");

        /// <summary>
        /// Determines whether this PID identifies apparent power (<c>VA</c>).
        /// </summary>
        public Boolean IsApparentPower
            => Pid.EndsWith("/ApparentPower", StringComparison.OrdinalIgnoreCase) ||
               Pid.EndsWith("#ApparentPower", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Determines whether this PID identifies reactive power (<c>var</c>).
        /// </summary>
        public Boolean IsReactivePower
            => Pid.EndsWith("/ReactivePower", StringComparison.OrdinalIgnoreCase) ||
               Pid.EndsWith("#ReactivePower", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Determines whether this PID identifies active power (<c>W</c>).
        /// </summary>
        public Boolean IsActivePower
            => Pid.EndsWith("/ActivePower", StringComparison.OrdinalIgnoreCase) ||
               Pid.EndsWith("#ActivePower", StringComparison.OrdinalIgnoreCase) ||
               Pid.EndsWith("/Power",       StringComparison.OrdinalIgnoreCase);

        internal XElement ToXml(String baseName = "quantityType")
        {
            var suffix = Framework == DSIPidFramework.SIDF ? "SIDF" : "QUDT";
            return new XElement(DCCSchema.SINamespace + $"{baseName}{suffix}", Pid);
        }

        internal static DSIQuantityKindPid? TryReadFrom(XElement parent, String baseName = "quantityType")
        {
            var si = DCCSchema.SINamespace;

            if (parent.Element(si + $"{baseName}SIDF") is { } sidf && !String.IsNullOrWhiteSpace(sidf.Value))
                return new DSIQuantityKindPid(DSIPidFramework.SIDF, sidf.Value.Trim());

            if (parent.Element(si + $"{baseName}QUDT") is { } qudt && !String.IsNullOrWhiteSpace(qudt.Value))
                return new DSIQuantityKindPid(DSIPidFramework.QUDT, qudt.Value.Trim());

            return null;
        }
    }

}
