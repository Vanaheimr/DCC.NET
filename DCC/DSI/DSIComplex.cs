using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Coordinate representation of a D-SI v2.3.0 complex quantity (<c>si:complex</c>).
    /// </summary>
    public enum DSIComplexForm : Byte
    {
        /// <summary>Cartesian coordinate form (<c>valueReal</c> + <c>valueImag</c>).</summary>
        Cartesian = 0,

        /// <summary>Polar coordinate form (<c>valueMagnitude</c> + <c>valuePhase</c> + <c>unitPhase</c>).</summary>
        Polar = 1
    }

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 complex measurement quantity (<c>si:complex</c> / <c>si:complexQuantityType</c>),
    /// supporting both Cartesian (e.g. AC impedance <c>R + jX</c>) and Polar (magnitude + phase angle) forms.
    /// </summary>
    public sealed record DSIComplex : IDSIQuantity
    {
        /// <summary>The XML element name <c>si:complex</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "complex";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the coordinate form (<see cref="DSIComplexForm.Cartesian"/> or <see cref="DSIComplexForm.Polar"/>).</summary>
        public DSIComplexForm Form { get; }

        /// <summary>Gets the real part (when <see cref="Form"/> is <see cref="DSIComplexForm.Cartesian"/>) or magnitude (when <see cref="DSIComplexForm.Polar"/>).</summary>
        public Decimal FirstComponent { get; }

        /// <summary>Gets the imaginary part (when <see cref="Form"/> is <see cref="DSIComplexForm.Cartesian"/>) or phase angle (when <see cref="DSIComplexForm.Polar"/>).</summary>
        public Decimal SecondComponent { get; }

        /// <summary>Gets the unit of the real/imaginary components or magnitude.</summary>
        public DSIUnit Unit { get; }

        /// <summary>Gets the angular unit of the phase component (mandatory when <see cref="Form"/> is <see cref="DSIComplexForm.Polar"/>, e.g. <c>\radian</c> or <c>\degree</c>).</summary>
        public DSIUnit? UnitPhase { get; }

        /// <summary>Gets the optional pair of unique identifiers (<c>si:uniqueIDXMLList</c>) for the two components.</summary>
        public (String FirstId, String SecondId)? ComponentUniqueIds { get; }

        /// <summary>Gets an optional label.</summary>
        public String? Label { get; }

        /// <summary>Gets an optional quantity-kind PID.</summary>
        public DSIQuantityKindPid? QuantityKind { get; }

        /// <summary>Gets an optional unit PID.</summary>
        public DSIUnitPid? UnitPid { get; }

        /// <summary>Gets an optional phase-unit PID (polar form only).</summary>
        public DSIUnitPid? UnitPhasePid { get; }

        /// <summary>Gets an optional timestamp.</summary>
        public DateTimeOffset? DateTime { get; }

        /// <summary>Gets an optional bivariate coverage region uncertainty (<c>2 × 2</c> covariance matrix).</summary>
        public DSIRegionMU? BivariateUncertainty { get; }

        /// <summary>Gets optional bivariate dependency uncertainty entries (<c>si:bivariateDependenciesMU</c>).</summary>
        public IReadOnlyList<DSIDependenciesMU>? BivariateDependencies { get; init; }

        private DSIComplex(DSIComplexForm                     form,
                           Decimal                            firstComponent,
                           Decimal                            secondComponent,
                           DSIUnit                            unit,
                           DSIUnit?                           unitPhase,
                           (String FirstId, String SecondId)? componentUniqueIds,
                           String?                            label,
                           DSIQuantityKindPid?                quantityKind,
                           DSIUnitPid?                        unitPid,
                           DSIUnitPid?                        unitPhasePid,
                           DateTimeOffset?                    dateTime,
                           DSIRegionMU?                       bivariateUncertainty)
        {
            Form                 = form;
            FirstComponent       = firstComponent;
            SecondComponent      = secondComponent;
            Unit                 = unit;
            UnitPhase            = unitPhase;
            ComponentUniqueIds   = componentUniqueIds;
            Label                = label;
            QuantityKind         = quantityKind;
            UnitPid              = unitPid;
            UnitPhasePid         = unitPhasePid;
            DateTime             = dateTime;
            BivariateUncertainty = bivariateUncertainty;
        }

        /// <summary>Creates a Cartesian <see cref="DSIComplex"/> (<c>valueReal + j · valueImag</c>).</summary>
        public static DSIComplex FromCartesian(Decimal                            valueReal,
                                               Decimal                            valueImag,
                                               DSIUnit                            unit,
                                               String?                            label                = null,
                                               (String FirstId, String SecondId)? componentUniqueIds   = null,
                                               DSIQuantityKindPid?                quantityKind         = null,
                                               DSIUnitPid?                        unitPid              = null,
                                               DateTimeOffset?                    dateTime             = null,
                                               DSIRegionMU?                       bivariateUncertainty = null)
            => new(DSIComplexForm.Cartesian, valueReal, valueImag, unit, null, componentUniqueIds, label, quantityKind, unitPid, null, dateTime, bivariateUncertainty);

        /// <summary>Creates a Polar <see cref="DSIComplex"/> (<c>valueMagnitude ∠ valuePhase</c>).</summary>
        public static DSIComplex FromPolar(Decimal                            valueMagnitude,
                                           Decimal                            valuePhase,
                                           DSIUnit                            unit,
                                           DSIUnit                            unitPhase,
                                           String?                            label                = null,
                                           (String FirstId, String SecondId)? componentUniqueIds   = null,
                                           DSIQuantityKindPid?                quantityKind         = null,
                                           DSIUnitPid?                        unitPid              = null,
                                           DSIUnitPid?                        unitPhasePid         = null,
                                           DateTimeOffset?                    dateTime             = null,
                                           DSIRegionMU?                       bivariateUncertainty = null)
        {
            ArgumentNullException.ThrowIfNull(unitPhase);
            return new(DSIComplexForm.Polar, valueMagnitude, valuePhase, unit, unitPhase, componentUniqueIds, label, quantityKind, unitPid, unitPhasePid, dateTime, bivariateUncertainty);
        }

        /// <summary>
        /// Converts this complex quantity's numerical components to a <see cref="Complex"/> value
        /// (converting degrees to radians automatically when in polar form with <c>\degree</c>).
        /// </summary>
        public Complex ToSystemComplex()
        {
            if (Form == DSIComplexForm.Cartesian)
                return new Complex((Double) FirstComponent, (Double) SecondComponent);

            var phaseRad = (Double) SecondComponent;
            if (UnitPhase is not null && String.Equals(UnitPhase.Text, @"\degree", StringComparison.OrdinalIgnoreCase))
                phaseRad = phaseRad * Math.PI / 180.0;

            return Complex.FromPolarCoordinates((Double) FirstComponent, phaseRad);
        }

        /// <inheritdoc />
        public XElement ToXml()
            => ToXml(includeUnits: true);

        internal DSIComplex WithoutBivariateUncertainty()
            => new(Form, FirstComponent, SecondComponent, Unit, UnitPhase, ComponentUniqueIds, Label, QuantityKind, UnitPid, UnitPhasePid, DateTime, null)
               { BivariateDependencies = null };

        internal XElement ToXml(Boolean includeUnits)
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (ComponentUniqueIds is { } ids)
                el.Add(new XElement(si + "uniqueIDXMLList", $"{ids.FirstId} {ids.SecondId}"));

            if (!String.IsNullOrWhiteSpace(Label))
                el.Add(new XElement(si + "label", Label));

            if (QuantityKind.HasValue)
                el.Add(QuantityKind.Value.ToXml("quantityType"));

            if (Form == DSIComplexForm.Cartesian)
            {
                el.Add(new XElement(si + "valueReal", DSIXmlFormatting.FormatDecimal(FirstComponent)));
                el.Add(new XElement(si + "valueImag", DSIXmlFormatting.FormatDecimal(SecondComponent)));
                if (includeUnits)
                    el.Add(new XElement(si + "unit", Unit.Text));
                if (UnitPid.HasValue)
                    el.Add(UnitPid.Value.ToXml("unitPid"));
            }
            else
            {
                el.Add(new XElement(si + "valueMagnitude", DSIXmlFormatting.FormatDecimal(FirstComponent)));
                el.Add(new XElement(si + "valuePhase",     DSIXmlFormatting.FormatDecimal(SecondComponent)));
                if (includeUnits)
                {
                    el.Add(new XElement(si + "unit",      Unit.Text));
                    el.Add(new XElement(si + "unitPhase", UnitPhase!.Text));
                }
                if (UnitPid.HasValue)
                    el.Add(UnitPid.Value.ToXml("unitPid"));
                if (UnitPhasePid.HasValue)
                    el.Add(UnitPhasePid.Value.ToXml("unitPhPid"));
            }

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            if (BivariateUncertainty is not null)
                el.Add(BivariateUncertainty.ToContainerXml("measurementUncertaintyBivariate"));
            else if (BivariateDependencies is { Count: > 0 })
                el.Add(new XElement(si + "measurementUncertaintyBivariate",
                    new XElement(si + "bivariateDependenciesMU", BivariateDependencies.Select(d => d.ToChoiceElement()))));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:complex&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                               element,
                                       [NotNullWhen(true)] out DSIComplex?   result,
                                       DSIUnit?                               inheritedListUnit      = null,
                                       DSIUnit?                               inheritedListUnitPhase = null,
                                       DSIRegionMU?                           inheritedBivariateUnc  = null,
                                       IReadOnlyList<DSIDependenciesMU>?      inheritedBivariateDeps = null)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si = DCCSchema.SINamespace;

            (String, String)? ids = null;
            if (element.Element(si + "uniqueIDXMLList") is { } idEl)
            {
                var tokens = DSIXmlFormatting.SplitXmlList(idEl.Value);
                if (tokens.Length != 2)
                    return false;

                ids = (tokens[0], tokens[1]);
            }

            DateTimeOffset? dt = null;
            if (element.Element(si + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;

                dt = parsedDt;
            }

            var biv     = inheritedBivariateUnc;
            var bivDeps = inheritedBivariateDeps;
            if ((element.Element(si + "measurementUncertaintyBivariate") ?? DSIRegionMU.LegacyContainer(element)) is { } bivEl)
            {
                if (bivEl.Element(si + "bivariateDependenciesMU") is { } depContainer)
                {
                    if (!DSIRealListXmlList.TryParseDependenciesList(depContainer, out var parsedDeps))
                        return false;
                    biv     = null;
                    bivDeps = parsedDeps;
                }
                else
                {
                    if (!DSIRegionMU.TryParseContainer(bivEl, out var parsedBiv))
                        return false;
                    biv     = parsedBiv;
                    bivDeps = null;
                }
            }

            var unitText = element.Element(si + "unit")?.Value;
            var unit     = !String.IsNullOrWhiteSpace(unitText) ? new DSIUnit(unitText) : inheritedListUnit;
            if (unit is null)
                return false;

            var label = element.Element(si + "label")?.Value;
            var qk    = DSIQuantityKindPid.TryReadFrom(element, "quantityType");
            var upid  = DSIUnitPid.TryReadFrom(element, "unitPid");

            if (element.Element(si + "valueReal") is { } rEl && element.Element(si + "valueImag") is { } iEl)
            {
                if (!DSIXmlFormatting.TryParseDecimal(rEl.Value, out var vr) ||
                    !DSIXmlFormatting.TryParseDecimal(iEl.Value, out var vi))
                {
                    return false;
                }

                result = FromCartesian(vr, vi, unit, label, ids, qk, upid, dt, biv) with { BivariateDependencies = bivDeps };
                return true;
            }

            if (element.Element(si + "valueMagnitude") is { } mEl && element.Element(si + "valuePhase") is { } pEl)
            {
                var phaseText = element.Element(si + "unitPhase")?.Value;
                var phaseUnit = !String.IsNullOrWhiteSpace(phaseText) ? new DSIUnit(phaseText) : inheritedListUnitPhase;

                if (phaseUnit is null ||
                    !DSIXmlFormatting.TryParseDecimal(mEl.Value, out var vm) ||
                    !DSIXmlFormatting.TryParseDecimal(pEl.Value, out var vp))
                {
                    return false;
                }

                var uphPid = DSIUnitPid.TryReadFrom(element, "unitPhPid");
                result = FromPolar(vm, vp, unit, phaseUnit, label, ids, qk, upid, uphPid, dt, biv) with { BivariateDependencies = bivDeps };
                return true;
            }

            return false;
        }
    }

}
