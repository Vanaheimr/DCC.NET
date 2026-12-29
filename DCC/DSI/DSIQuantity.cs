using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Common interface for all PTB D-SI v2.3.0 quantity and list elements (<c>https://ptb.de/si</c>).
    /// </summary>
    public interface IDSIQuantity
    {
        /// <summary>
        /// Gets the qualified XML element name in the <c>https://ptb.de/si</c> namespace (e.g. <c>si:real</c>).
        /// </summary>
        XName ElementName { get; }

        /// <summary>
        /// Serializes this D-SI quantity into a schema-valid D-SI v2.3.0 <see cref="XElement"/>.
        /// </summary>
        XElement ToXml();
    }

    /// <summary>
    /// Polymorphic parser and helpers for PTB D-SI v2.3.0 quantity elements.
    /// </summary>
    public static class DSIQuantity
    {
        /// <summary>
        /// Parses a D-SI v2.3.0 <see cref="XElement"/> into its strongly-typed <see cref="IDSIQuantity"/> representation.
        /// </summary>
        /// <exception cref="FormatException">Thrown if the element is not a valid D-SI v2.3.0 quantity element.</exception>
        public static IDSIQuantity Parse(XElement element)
        {
            ArgumentNullException.ThrowIfNull(element);

            if (TryParse(element, out var quantity))
                return quantity;

            throw new FormatException($"Element '{element.Name}' could not be parsed as a valid D-SI v2.3.0 quantity.");
        }

        /// <summary>
        /// Attempts to parse a D-SI v2.3.0 <see cref="XElement"/> into its strongly-typed <see cref="IDSIQuantity"/> representation.
        /// </summary>
        public static Boolean TryParse(XElement                               element,
                                       [NotNullWhen(true)] out IDSIQuantity? quantity)
        {
            quantity = null;
            if (element is null || element.Name.Namespace != DCCSchema.SINamespace)
                return false;

            switch (element.Name.LocalName)
            {
                case "real":
                    if (DSIReal.TryParse(element, out var real))
                    {
                        quantity = real;
                        return true;
                    }
                    return false;

                case "realInterval":
                    if (DSIRealInterval.TryParse(element, out var interval))
                    {
                        quantity = interval;
                        return true;
                    }
                    return false;

                case "constant":
                    if (DSIConstant.TryParse(element, out var constant))
                    {
                        quantity = constant;
                        return true;
                    }
                    return false;

                case "complex":
                    if (DSIComplex.TryParse(element, out var complex))
                    {
                        quantity = complex;
                        return true;
                    }
                    return false;

                case "hybrid":
                    if (DSIHybrid.TryParse(element, out var hybrid))
                    {
                        quantity = hybrid;
                        return true;
                    }
                    return false;

                case "realList":
                    if (DSIRealList.TryParse(element, out var realList))
                    {
                        quantity = realList;
                        return true;
                    }
                    return false;

                case "realListXMLList":
                    if (DSIRealListXmlList.TryParse(element, out var realXmlList))
                    {
                        quantity = realXmlList;
                        return true;
                    }
                    return false;

                case "realIntervalXMLList":
                    if (DSIRealIntervalXmlList.TryParse(element, out var intervalXmlList))
                    {
                        quantity = intervalXmlList;
                        return true;
                    }
                    return false;

                case "complexList":
                    if (DSIComplexList.TryParse(element, out var complexList))
                    {
                        quantity = complexList;
                        return true;
                    }
                    return false;

                case "complexListXMLList":
                    if (DSIComplexListXmlList.TryParse(element, out var complexXmlList))
                    {
                        quantity = complexXmlList;
                        return true;
                    }
                    return false;

                case "list":
                    if (DSIList.TryParse(element, out var list))
                    {
                        quantity = list;
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Converts a <c>MetrologicalCBOR.NET</c> value into a coherent SI base factor in <see cref="Decimal"/>
        /// where possible (supporting energy <c>Wh ⇄ J</c>, charge <c>Ah ⇄ C</c>, mass <c>t ⇄ g</c>, volume <c>l ⇄ m³</c>, and time <c>min/h/d ⇄ s</c>)
        /// for cross-unit equivalence checks (e.g. inside <see cref="DSIHybrid"/>).
        /// </summary>
        internal static Boolean TryGetCoherentSIFamilyAndMagnitude(org.GraphDefined.Vanaheimr.MetrologicalCBOR.MetrologicalValue mv,
                                                                   out String                                                    family,
                                                                   out Decimal                                                   coherentMagnitude)
        {
            family            = String.Empty;
            coherentMagnitude = 0m;

            if (!mv.TryToBaseUnit(out var unprefixed))
                return false;

            var u = unprefixed.Unit;
            var v = unprefixed.Value;

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Joule)
            {
                family            = "energy_J";
                coherentMagnitude = v;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.WattHour)
            {
                family            = "energy_J";
                coherentMagnitude = v * 3600m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Coulomb)
            {
                family            = "charge_C";
                coherentMagnitude = v;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.AmpereHour)
            {
                family            = "charge_C";
                coherentMagnitude = v * 3600m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Gram)
            {
                family            = "mass_kg";
                coherentMagnitude = v / 1000m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Tonne)
            {
                family            = "mass_kg";
                coherentMagnitude = v * 1000m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Second)
            {
                family            = "time_s";
                coherentMagnitude = v;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Minute)
            {
                family            = "time_s";
                coherentMagnitude = v * 60m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Hour)
            {
                family            = "time_s";
                coherentMagnitude = v * 3600m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Day)
            {
                family            = "time_s";
                coherentMagnitude = v * 86400m;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.CubicMeter ||
                u == new org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitExpression([new org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitFactor(org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Meter, 3)]))
            {
                family            = "volume_m3";
                coherentMagnitude = v;
                return true;
            }

            if (u == org.GraphDefined.Vanaheimr.MetrologicalCBOR.UnitOfMeasure.Litre)
            {
                family            = "volume_m3";
                coherentMagnitude = v / 1000m;
                return true;
            }

            family            = $"unit:{u}";
            coherentMagnitude = v;
            return true;
        }
    }

}
