using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 hybrid quantity (<c>si:hybrid</c> / <c>si:hybridType</c>),
    /// which expresses one and the same physical quantity simultaneously in at least one coherent SI unit
    /// and one or more additional legal/customary units (e.g. <c>\mega\joule</c> alongside <c>\kilo\watt\hour</c>).
    /// </summary>
    public sealed record DSIHybrid : IDSIQuantity
    {
        /// <summary>The XML element name <c>si:hybrid</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "hybrid";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>
        /// Gets the homogeneous representations of the measured quantity (all sharing the same element name, e.g. <c>si:real</c>).
        /// </summary>
        public IReadOnlyList<IDSIQuantity> Representations { get; }

        /// <summary>
        /// Creates a validated <see cref="DSIHybrid"/> containing one or more homogeneous D-SI representations.
        /// </summary>
        public DSIHybrid(IEnumerable<IDSIQuantity> representations)
        {
            ArgumentNullException.ThrowIfNull(representations);

            var items = representations.ToArray();
            if (items.Length == 0)
                throw new ArgumentException("A D-SI <si:hybrid> element must contain at least one representation.", nameof(representations));

            var firstElementName = items[0].ElementName;
            if (firstElementName == XmlName || items.Any(q => q.ElementName != firstElementName))
                throw new ArgumentException("All representations inside <si:hybrid> must share the exact same non-hybrid D-SI element type.", nameof(representations));

            Representations = items;
        }

        /// <summary>
        /// Creates a <see cref="DSIHybrid"/> from two or more <see cref="DSIReal"/> representations (e.g. <c>MJ</c> and <c>kWh</c>).
        /// </summary>
        public static DSIHybrid FromReals(params DSIReal[] reals)
            => new(reals);

        /// <summary>
        /// Attempts to extract a <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/> from this hybrid element,
        /// preferring <paramref name="preferredUnit"/> (e.g. <see cref="UnitOfMeasure.WattHour"/> for EV charging energy) when present.
        /// </summary>
        public Boolean TryGetMetrologicalValue([NotNullWhen(true)] out MetrologicalValue value,
                                               UnitOfMeasure?                            preferredUnit = null)
        {
            value = default;
            MetrologicalValue? fallback = null;

            foreach (var item in Representations)
            {
                if (item is not DSIReal real || !real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true))
                    continue;

                if (preferredUnit is not null && mv.Unit == preferredUnit)
                {
                    value = mv;
                    return true;
                }

                fallback ??= mv;
            }

            if (fallback.HasValue)
            {
                value = fallback.Value;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Verifies that all recognized SI/E-Mobility <see cref="DSIReal"/> entries inside this <c>&lt;si:hybrid&gt;</c>
        /// denote the same physical quantity within <paramref name="relativeTolerance"/>
        /// (e.g. verifying that <c>180.000 MJ</c> and <c>50.000 kWh</c> satisfy <c>1 kWh = 3.6 MJ</c>).
        /// </summary>
        public Boolean AreRealsPhysicallyConsistent(Decimal relativeTolerance = 0.000001m)
        {
            String?  referenceFamily    = null;
            Decimal? referenceMagnitude = null;
            var      checkedCount       = 0;

            foreach (var item in Representations)
            {
                if (item is not DSIReal real || !real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback: true))
                    continue;

                if (!DSIQuantity.TryGetCoherentSIFamilyAndMagnitude(mv, out var family, out var magnitude))
                    continue;

                checkedCount++;
                if (referenceFamily is null)
                {
                    referenceFamily    = family;
                    referenceMagnitude = magnitude;
                    continue;
                }

                if (!String.Equals(referenceFamily, family, StringComparison.Ordinal))
                    return false;

                var refMag = referenceMagnitude!.Value;
                var diff   = Math.Abs(magnitude - refMag);
                var scale  = Math.Max(Math.Abs(refMag), Math.Abs(magnitude));

                if (scale == 0m)
                {
                    if (diff != 0m)
                        return false;
                }
                else if (diff / scale > relativeTolerance)
                {
                    return false;
                }
            }

            return checkedCount >= 1;
        }

        /// <inheritdoc />
        public XElement ToXml()
            => new(XmlName, Representations.Select(r => r.ToXml()));

        /// <summary>Attempts to parse a <c>&lt;si:hybrid&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                             element,
                                       [NotNullWhen(true)] out DSIHybrid? result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var children = element.Elements().ToArray();
            if (children.Length == 0)
                return false;

            var firstName = children[0].Name;
            var parsed    = new List<IDSIQuantity>(children.Length);

            foreach (var child in children)
            {
                if (child.Name != firstName || child.Name == XmlName)
                    return false;

                if (!DSIQuantity.TryParse(child, out var item))
                    return false;

                parsed.Add(item);
            }

            result = new DSIHybrid(parsed);
            return true;
        }
    }

}
