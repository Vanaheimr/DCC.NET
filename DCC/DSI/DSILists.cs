using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Marker interface for D-SI v2.3.0 list types allowed inside a recursive <c>&lt;si:list&gt;</c> container
    /// (<c>si:realList</c>, <c>si:realListXMLList</c>, <c>si:complexList</c>, <c>si:complexListXMLList</c>, and nested <c>si:list</c>).
    /// </summary>
    public interface IDSIListMember : IDSIQuantity;

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 structured list of <see cref="DSIReal"/> quantities (<c>si:realList</c> / <c>si:realListType</c>).
    /// </summary>
    public sealed record DSIRealList : IDSIListMember
    {
        /// <summary>The XML element name <c>si:realList</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "realList";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the non-empty list of <see cref="DSIReal"/> items.</summary>
        public IReadOnlyList<DSIReal> Items { get; }

        /// <summary>Gets an optional list-level label.</summary>
        public String? Label { get; }

        /// <summary>Gets an optional list-level timestamp.</summary>
        public DateTimeOffset? DateTime { get; }

        /// <summary>Gets an optional list-level quantity-kind PID.</summary>
        public DSIQuantityKindPid? ListQuantityKind { get; }

        /// <summary>Gets an optional list-level unit shared by items that do not override their local unit.</summary>
        public DSIUnit? ListUnit { get; }

        /// <summary>Gets an optional list-level unit PID.</summary>
        public DSIUnitPid? ListUnitPid { get; }

        /// <summary>Gets an optional list-level significant digit exponent.</summary>
        public Int32? ListSignificantDigit { get; }

        /// <summary>Gets an optional list-level univariate measurement uncertainty.</summary>
        public DSIUnivariateUncertainty? ListUnivariateUncertainty { get; }

        /// <summary>Gets an optional multivariate coverage region uncertainty across the items.</summary>
        public DSIRegionMU? MultivariateUncertainty { get; }

        /// <summary>Preserve the lowercase listsignificantDigit spelling.</summary>
        public Boolean LegacyDigit { get; init; }

        /// <summary>Preserve the listUnivariateUnc wrapper independently of its choice.</summary>
        public Boolean LegacyListUncertainty { get; init; }

        /// <summary>Creates a validated <see cref="DSIRealList"/>.</summary>
        public DSIRealList(IEnumerable<DSIReal>      items,
                           String?                   label                     = null,
                           DateTimeOffset?           dateTime                  = null,
                           DSIQuantityKindPid?       listQuantityKind          = null,
                           DSIUnit?                  listUnit                  = null,
                           DSIUnitPid?               listUnitPid               = null,
                           Int32?                    listSignificantDigit      = null,
                           DSIUnivariateUncertainty? listUnivariateUncertainty = null,
                           DSIRegionMU?              multivariateUncertainty   = null)
        {
            ArgumentNullException.ThrowIfNull(items);
            var arr = items.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A D-SI <si:realList> must contain at least one <si:real> item.", nameof(items));

            Items                     = arr;
            Label                     = label;
            DateTime                  = dateTime;
            ListQuantityKind          = listQuantityKind;
            ListUnit                  = listUnit;
            ListUnitPid               = listUnitPid;
            ListSignificantDigit      = listSignificantDigit;
            ListUnivariateUncertainty = listUnivariateUncertainty;
            MultivariateUncertainty   = multivariateUncertainty;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (!String.IsNullOrWhiteSpace(Label))
                el.Add(new XElement(si + "label", Label));

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            if (ListQuantityKind.HasValue)
                el.Add(ListQuantityKind.Value.ToXml("listQuantityType"));

            if (ListUnit is not null)
                el.Add(new XElement(si + "listUnit", ListUnit.Text));

            if (ListUnitPid.HasValue)
                el.Add(ListUnitPid.Value.ToXml("listUnitPid"));

            if (ListSignificantDigit.HasValue)
                el.Add(new XElement(si + (LegacyDigit ? "listsignificantDigit" : "listSignificantDigit"), ListSignificantDigit.Value.ToString(CultureInfo.InvariantCulture)));

            if (ListUnivariateUncertainty is not null)
                el.Add(ListUnivariateUncertainty.ToContainerElement(LegacyListUncertainty ? "listUnivariateUnc" : "listMeasurementUncertaintyUnivariate"));

            foreach (var item in Items)
            {
                var writeLocalUnit = ListUnit is null || item.Unit != ListUnit;
                var itemToWrite    = item with
                {
                    QuantityKind     = ListQuantityKind.HasValue          && item.QuantityKind     == ListQuantityKind     ? null : item.QuantityKind,
                    UnitPid          = ListUnitPid.HasValue               && item.UnitPid          == ListUnitPid          ? null : item.UnitPid,
                    SignificantDigit = ListSignificantDigit.HasValue      && item.SignificantDigit == ListSignificantDigit ? null : item.SignificantDigit,
                    Uncertainty      = ListUnivariateUncertainty is not null && Equals(item.Uncertainty, ListUnivariateUncertainty) ? null : item.Uncertainty
                };

                el.Add(itemToWrite.ToXml(includeUnit: writeLocalUnit));
            }

            if (MultivariateUncertainty is not null)
                el.Add(MultivariateUncertainty.ToContainerXml("measurementUncertaintyMultivariate"));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:realList&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                                element,
                                       [NotNullWhen(true)] out DSIRealList?   result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si = DCCSchema.SINamespace;

            DateTimeOffset? dt = null;
            if (element.Element(si + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;

                dt = parsedDt;
            }

            var listUnitText = element.Element(si + "listUnit")?.Value;
            var listUnit     = !String.IsNullOrWhiteSpace(listUnitText) ? new DSIUnit(listUnitText) : null;
            var listQk       = DSIQuantityKindPid.TryReadFrom(element, "listQuantityType");
            var listUpid     = DSIUnitPid.TryReadFrom(element, "listUnitPid");

            Int32? listSig = null;
            if ((element.Element(si + "listSignificantDigit") ?? element.Element(si + "listsignificantDigit")) is { } sigEl)
            {
                if (!Int32.TryParse(sigEl.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSig))
                    return false;

                listSig = parsedSig;
            }

            DSIUnivariateUncertainty? listUnc = null;
            if ((element.Element(si + "listMeasurementUncertaintyUnivariate") ?? element.Element(si + "listUnivariateUnc")) is { } luEl)
            {
                if (!DSIUnivariateUncertainty.TryParseContainer(luEl, out var parsedLu))
                    return false;

                listUnc = parsedLu;
            }

            DSIRegionMU? multiUnc = null;
            if ((element.Element(si + "measurementUncertaintyMultivariate") ?? DSIRegionMU.LegacyContainer(element)) is { } muEl)
            {
                if (!DSIRegionMU.TryParseContainer(muEl, out var parsedMu))
                    return false;

                multiUnc = parsedMu;
            }

            var realElements = element.Elements(si + "real").ToArray();
            if (realElements.Length == 0)
                return false;

            var items = new List<DSIReal>(realElements.Length);
            foreach (var realEl in realElements)
            {
                if (!DSIReal.TryParse(realEl, out var parsedReal, listUnit, listUnc, listQk, listUpid, listSig))
                    return false;

                items.Add(parsedReal);
            }

            result = new DSIRealList(items, element.Element(si + "label")?.Value, dt, listQk, listUnit, listUpid, listSig, listUnc, multiUnc)
            {
                LegacyDigit           = element.Element(si + "listsignificantDigit") is not null,
                LegacyListUncertainty = element.Element(si + "listUnivariateUnc") is not null
            };
            return true;
        }
    }

    /// <summary>
    /// Represents a compact space-separated PTB D-SI v2.3.0 vector/table of real measurement quantities
    /// (<c>si:realListXMLList</c> / <c>si:realListXMLListType</c>) — the primary representation for multi-point
    /// calibration curves in Digital Calibration Certificates.
    /// </summary>
    public sealed record DSIRealListXmlList : IDSIListMember
    {
        /// <summary>The XML element name <c>si:realListXMLList</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "realListXMLList";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the non-empty vector of measurement values (<c>si:valueXMLList</c>).</summary>
        public IReadOnlyList<Decimal> Values { get; }

        /// <summary>Gets the unit list (<c>si:unitXMLList</c>): either a single shared unit or <c>Values.Count</c> per-point units.</summary>
        public IReadOnlyList<DSIUnit> Units { get; }

        /// <summary>Gets optional unique identifiers (<c>si:uniqueIDXMLList</c>).</summary>
        public IReadOnlyList<String>? UniqueIds { get; }

        /// <summary>Gets optional labels (<c>si:labelXMLList</c>).</summary>
        public IReadOnlyList<String>? Labels { get; }

        /// <summary>Gets optional quantity-kind PIDs (<c>si:quantityTypeSIDFXMLList</c> or <c>si:quantityTypeQUDTXMLList</c>).</summary>
        public IReadOnlyList<DSIQuantityKindPid>? QuantityKinds { get; }

        /// <summary>Gets optional unit PIDs (<c>si:unitPidSIDFXMLList</c> or <c>si:unitPidQUDTXMLList</c>).</summary>
        public IReadOnlyList<DSIUnitPid>? UnitPids { get; }

        /// <summary>Gets optional significant digits (<c>si:significantDigitXMLList</c>).</summary>
        public IReadOnlyList<Int32>? SignificantDigits { get; }

        /// <summary>Gets optional timestamps (<c>si:dateTimeXMLList</c>).</summary>
        public IReadOnlyList<DateTimeOffset>? DateTimes { get; }

        /// <summary>
        /// Gets optional univariate uncertainties (<c>si:measurementUncertaintyUnivariateXMLList</c>):
        /// either a single shared uncertainty or <c>Values.Count</c> homogeneous uncertainties.
        /// </summary>
        public IReadOnlyList<DSIUnivariateUncertainty>? UnivariateUncertainties { get; }

        /// <summary>Gets an optional multivariate coverage region (<c>si:measurementUncertaintyMultivariateXMLList</c>).</summary>
        public DSIRegionMU? MultivariateUncertainty { get; }

        /// <summary>Gets optional multivariate dependency uncertainty entries (<c>si:multiDependenciesMUXMLList</c>).</summary>
        public IReadOnlyList<DSIDependenciesMU>? MultivariateDependencies { get; init; }

        /// <summary>Gets the number of measurement values in this list.</summary>
        public Int32 Count
            => Values.Count;

        /// <summary>Creates a validated <see cref="DSIRealListXmlList"/>.</summary>
        public DSIRealListXmlList(IEnumerable<Decimal>                    values,
                                  IEnumerable<DSIUnit>                    units,
                                  IEnumerable<String>?                    uniqueIds               = null,
                                  IEnumerable<String>?                    labels                  = null,
                                  IEnumerable<DSIQuantityKindPid>?        quantityKinds           = null,
                                  IEnumerable<DSIUnitPid>?                unitPids                = null,
                                  IEnumerable<Int32>?                     significantDigits       = null,
                                  IEnumerable<DateTimeOffset>?            dateTimes               = null,
                                  IEnumerable<DSIUnivariateUncertainty>?  univariateUncertainties = null,
                                  DSIRegionMU?                            multivariateUncertainty = null)
        {
            ArgumentNullException.ThrowIfNull(values);
            ArgumentNullException.ThrowIfNull(units);

            Values = [.. values];
            Units  = [.. units];

            if (Values.Count == 0)
                throw new ArgumentException("valueXMLList must contain at least one value.", nameof(values));

            if (Units.Count != 1 && Units.Count != Values.Count)
                throw new ArgumentException("unitXMLList must contain either 1 shared unit or Values.Count units.", nameof(units));

            UniqueIds               = NormalizeOptionalList(uniqueIds,               Values.Count, nameof(uniqueIds));
            Labels                  = NormalizeOptionalList(labels,                  Values.Count, nameof(labels));
            QuantityKinds           = NormalizeOptionalList(quantityKinds,           Values.Count, nameof(quantityKinds), allowSingleShared: true);
            UnitPids                = NormalizeOptionalList(unitPids,                Values.Count, nameof(unitPids),      allowSingleShared: true);
            SignificantDigits       = NormalizeOptionalList(significantDigits,       Values.Count, nameof(significantDigits), allowSingleShared: true);
            DateTimes               = NormalizeOptionalList(dateTimes,               Values.Count, nameof(dateTimes),     allowSingleShared: true);
            UnivariateUncertainties = NormalizeOptionalList(univariateUncertainties, Values.Count, nameof(univariateUncertainties), allowSingleShared: true);
            MultivariateUncertainty = multivariateUncertainty;

            if (UnivariateUncertainties is { Count: > 1 })
            {
                var firstType = UnivariateUncertainties[0].GetType();
                if (UnivariateUncertainties.Any(u => u.GetType() != firstType || u.IsLegacy != UnivariateUncertainties[0].IsLegacy))
                    throw new ArgumentException("All entries in measurementUncertaintyUnivariateXMLList must share the same uncertainty model type.", nameof(univariateUncertainties));
            }
        }

        /// <summary>
        /// Creates a compact <see cref="DSIRealListXmlList"/> from a sequence of <see cref="MetrologicalValue"/> points
        /// (collapsing shared units into a single <c>si:unitXMLList</c> token automatically when <paramref name="compactSharedUnit"/> is <c>true</c>).
        /// </summary>
        public static DSIRealListXmlList FromMetrologicalValues(IEnumerable<MetrologicalValue> values,
                                                                Boolean                        compactSharedUnit = true)
        {
            ArgumentNullException.ThrowIfNull(values);
            var reals = values.Select(v => DSIReal.FromMetrologicalValue(v)).ToArray();
            return FromReals(reals, compactSharedUnit);
        }

        /// <summary>
        /// Creates a compact <see cref="DSIRealListXmlList"/> from a sequence of homogeneous <see cref="DSIReal"/> points.
        /// </summary>
        public static DSIRealListXmlList FromReals(IEnumerable<DSIReal> reals,
                                                   Boolean              compactSharedUnit = true)
        {
            ArgumentNullException.ThrowIfNull(reals);
            var arr = reals.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("At least one DSIReal is required.", nameof(reals));

            var vals      = arr.Select(r => r.Value).ToArray();
            var allUnits  = arr.Select(r => r.Unit).ToArray();
            var firstUnit = allUnits[0];
            var units     = compactSharedUnit && allUnits.All(u => u == firstUnit)
                                ? [firstUnit]
                                : allUnits;

            IReadOnlyList<DSIUnivariateUncertainty>? uncertainties = null;
            if (arr.All(r => r.Uncertainty is not null))
            {
                uncertainties = arr.Select(r => r.Uncertainty!).ToArray();
            }

            IReadOnlyList<DSIQuantityKindPid>? qks = null;
            if (arr.All(r => r.QuantityKind.HasValue))
            {
                var allQks = arr.Select(r => r.QuantityKind!.Value).ToArray();
                qks = compactSharedUnit && allQks.All(q => q == allQks[0]) ? [allQks[0]] : allQks;
            }

            return new DSIRealListXmlList(
                values:                  vals,
                units:                   units,
                uniqueIds:               arr.All(r => !String.IsNullOrWhiteSpace(r.UniqueId)) ? arr.Select(r => r.UniqueId!) : null,
                labels:                  arr.All(r => !String.IsNullOrWhiteSpace(r.Label))    ? arr.Select(r => r.Label!)    : null,
                quantityKinds:           qks,
                unitPids:                arr.All(r => r.UnitPid.HasValue)          ? arr.Select(r => r.UnitPid!.Value)          : null,
                significantDigits:       arr.All(r => r.SignificantDigit.HasValue) ? arr.Select(r => r.SignificantDigit!.Value) : null,
                dateTimes:               arr.All(r => r.DateTime.HasValue)         ? arr.Select(r => r.DateTime!.Value)         : null,
                univariateUncertainties: uncertainties);
        }

        /// <summary>
        /// Expands this vector into <see cref="Count"/> individual <see cref="DSIReal"/> items.
        /// </summary>
        public IReadOnlyList<DSIReal> ExpandToReals()
        {
            var list = new DSIReal[Values.Count];
            for (var i = 0; i < Values.Count; i++)
            {
                list[i] = new DSIReal(
                    Value:            Values[i],
                    Unit:             Pick(Units, i),
                    UniqueId:         UniqueIds is not null ? Pick(UniqueIds, i) : null,
                    Label:            Labels is not null ? Pick(Labels, i) : null,
                    QuantityKind:     QuantityKinds is not null ? Pick(QuantityKinds, i) : null,
                    UnitPid:          UnitPids is not null ? Pick(UnitPids, i) : null,
                    SignificantDigit: SignificantDigits is not null ? Pick(SignificantDigits, i) : null,
                    DateTime:         DateTimes is not null ? Pick(DateTimes, i) : null,
                    Uncertainty:      UnivariateUncertainties is not null ? Pick(UnivariateUncertainties, i) : null);
            }

            return list;
        }

        /// <summary>
        /// Attempts to project all items in this vector into <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/> points.
        /// </summary>
        public Boolean TryToMetrologicalValues([NotNullWhen(true)] out IReadOnlyList<MetrologicalValue>? values,
                                               Boolean                                                   allowStandardUncertaintyFallback = false)
        {
            values = null;
            var reals  = ExpandToReals();
            var result = new MetrologicalValue[reals.Count];

            for (var i = 0; i < reals.Count; i++)
            {
                if (!reals[i].TryToMetrologicalValue(out result[i], allowStandardUncertaintyFallback))
                    return false;
            }

            values = result;
            return true;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (UniqueIds is { Count: > 0 })
                el.Add(new XElement(si + "uniqueIDXMLList", DSIXmlFormatting.JoinXmlList(UniqueIds)));

            if (Labels is { Count: > 0 })
                el.Add(new XElement(si + "labelXMLList", DSIXmlFormatting.JoinXmlList(Labels)));

            if (QuantityKinds is { Count: > 0 })
            {
                var suffix = QuantityKinds[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                el.Add(new XElement(si + $"quantityType{suffix}", DSIXmlFormatting.JoinXmlList(QuantityKinds.Select(q => q.Pid))));
            }

            el.Add(new XElement(si + "valueXMLList", DSIXmlFormatting.JoinXmlList(Values.Select(DSIXmlFormatting.FormatDecimal))));
            el.Add(new XElement(si + "unitXMLList",  DSIXmlFormatting.JoinXmlList(Units.Select(u => u.Text))));

            if (UnitPids is { Count: > 0 })
            {
                var suffix = UnitPids[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                el.Add(new XElement(si + $"unitPid{suffix}", DSIXmlFormatting.JoinXmlList(UnitPids.Select(p => p.Pid))));
            }

            if (SignificantDigits is { Count: > 0 })
                el.Add(new XElement(si + "significantDigitXMLList", DSIXmlFormatting.JoinXmlList(SignificantDigits.Select(d => d.ToString(CultureInfo.InvariantCulture)))));

            if (DateTimes is { Count: > 0 })
                el.Add(new XElement(si + "dateTimeXMLList", DSIXmlFormatting.JoinXmlList(DateTimes.Select(DSIXmlFormatting.FormatDateTime))));

            if (UnivariateUncertainties is { Count: > 0 })
                el.Add(SerializeUnivariateUncertaintyXmlList(UnivariateUncertainties));

            if (MultivariateUncertainty is not null)
                el.Add(MultivariateUncertainty.ToXmlListContainerXml("measurementUncertaintyMultivariateXMLList"));
            else if (MultivariateDependencies is { Count: > 0 })
                el.Add(new XElement(si + "measurementUncertaintyMultivariateXMLList",
                    new XElement(si + "multiDependenciesMUXMLList", MultivariateDependencies.Select(d => d.ToChoiceElement()))));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:realListXMLList&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                                      element,
                                       [NotNullWhen(true)] out DSIRealListXmlList?   result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si = DCCSchema.SINamespace;

            if (!DSIXmlFormatting.TryParseDecimalList(element.Element(si + "valueXMLList")?.Value, out var vals))
                return false;

            var unitTokens = DSIXmlFormatting.SplitXmlList(element.Element(si + "unitXMLList")?.Value);
            if (unitTokens.Length != 1 && unitTokens.Length != vals.Length)
                return false;

            var units = unitTokens.Select(u => new DSIUnit(u)).ToArray();

            String[]? uniqueIds = null;
            if (element.Element(si + "uniqueIDXMLList") is { } idEl)
            {
                uniqueIds = DSIXmlFormatting.SplitXmlList(idEl.Value);
                if (uniqueIds.Length != vals.Length)
                    return false;
            }

            String[]? labels = null;
            if (element.Element(si + "labelXMLList") is { } lblEl)
            {
                labels = DSIXmlFormatting.SplitXmlList(lblEl.Value);
                if (labels.Length != vals.Length)
                    return false;
            }

            var qks   = TryReadQuantityKindXmlList(element, vals.Length, out var qkOk);
            var upids = TryReadUnitPidXmlList(element, "unitPid", vals.Length, out var upidOk);
            if (!qkOk || !upidOk)
                return false;

            Int32[]? sigDigits = null;
            if (element.Element(si + "significantDigitXMLList") is { } sigEl)
            {
                if (!DSIXmlFormatting.TryParseInt32List(sigEl.Value, out sigDigits) ||
                    (sigDigits.Length != 1 && sigDigits.Length != vals.Length))
                {
                    return false;
                }
            }

            DateTimeOffset[]? dts = null;
            if (element.Element(si + "dateTimeXMLList") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTimeList(dtEl.Value, out dts) ||
                    (dts.Length != 1 && dts.Length != vals.Length))
                {
                    return false;
                }
            }

            IReadOnlyList<DSIUnivariateUncertainty>? univUncs = null;
            var choices = element.Elements().Where(e => e.Name == si + "measurementUncertaintyUnivariateXMLList" ||
                                                       e.Name == si + "expandedUncXMLList" || e.Name == si + "coverageIntervalXMLList").ToArray();
            if (choices.Length > 1)
                return false;
            if (choices.Length == 1)
            {
                var uEl = choices[0];
                if (!TryParseUnivariateUncertaintyXmlList(uEl, vals.Length, out univUncs))
                    return false;
            }

            DSIRegionMU?                      multiUnc  = null;
            IReadOnlyList<DSIDependenciesMU>? multiDeps = null;
            if (element.Element(si + "measurementUncertaintyMultivariateXMLList") is { } mEl)
            {
                if (mEl.Element(si + "multiDependenciesMUXMLList") is { } mdEl)
                {
                    if (!TryParseDependenciesList(mdEl, out multiDeps))
                        return false;
                }
                else if (!DSIRegionMU.TryParseXmlListContainer(mEl, out multiUnc))
                {
                    return false;
                }
            }
            else if (DSIRegionMU.LegacyContainer(element) is not null && !DSIRegionMU.TryParseContainer(element, out multiUnc))
                return false;

            result = new DSIRealListXmlList(vals, units, uniqueIds, labels, qks, upids, sigDigits, dts, univUncs, multiUnc)
                     { MultivariateDependencies = multiDeps };
            return true;
        }

        private static XElement SerializeUnivariateUncertaintyXmlList(IReadOnlyList<DSIUnivariateUncertainty> list)
        {
            var si        = DCCSchema.SINamespace;
            var container = new XElement(si + "measurementUncertaintyUnivariateXMLList");

            switch (list[0])
            {
                case DSIExpandedMU:
                {
                    var items = list.Cast<DSIExpandedMU>().ToArray();
                    var exp   = new XElement(
                        si + (list[0].IsLegacy ? "expandedUncXMLList" : "expandedMUXMLList"),
                        new XElement(si + (list[0].IsLegacy ? "uncertaintyXMLList" : "valueExpandedMUXMLList"),     DSIXmlFormatting.JoinXmlList(items.Select(x => DSIXmlFormatting.FormatDecimal(x.ValueExpandedMU)))),
                        new XElement(si + "coverageFactorXMLList",      DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.CoverageFactor))))),
                        new XElement(si + "coverageProbabilityXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatProbability(x.CoverageProbability))))));

                    if (items.All(x => !String.IsNullOrWhiteSpace(x.Distribution)))
                        exp.Add(new XElement(si + "distributionXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => x.Distribution!)))));

                    if (items.All(x => x.DistributionParameter1.HasValue))
                        exp.Add(new XElement(si + "distrParameter1XMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.DistributionParameter1!.Value))))));

                    if (items.All(x => x.DistributionParameter2.HasValue))
                        exp.Add(new XElement(si + "distrParameter2XMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.DistributionParameter2!.Value))))));

                    if (items.All(x => x.DegreesOfFreedom.HasValue))
                        exp.Add(new XElement(si + "degreesOfFreedomXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDegreesOfFreedom(x.DegreesOfFreedom!.Value))))));

                    if (list[0].IsLegacy)
                        return exp;
                    container.Add(exp);
                    break;
                }

                case DSIStandardMU:
                {
                    var items = list.Cast<DSIStandardMU>().ToArray();
                    var std   = new XElement(
                        si + "standardMUXMLList",
                        new XElement(si + "valueStandardMUXMLList", DSIXmlFormatting.JoinXmlList(items.Select(x => DSIXmlFormatting.FormatDecimal(x.ValueStandardMU)))));

                    if (items.All(x => !String.IsNullOrWhiteSpace(x.Distribution)))
                        std.Add(new XElement(si + "distributionXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => x.Distribution!)))));

                    if (items.All(x => x.DistributionParameter1.HasValue))
                        std.Add(new XElement(si + "distrParameter1XMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.DistributionParameter1!.Value))))));

                    if (items.All(x => x.DistributionParameter2.HasValue))
                        std.Add(new XElement(si + "distrParameter2XMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.DistributionParameter2!.Value))))));

                    if (items.All(x => x.DegreesOfFreedom.HasValue))
                        std.Add(new XElement(si + "degreesOfFreedomXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDegreesOfFreedom(x.DegreesOfFreedom!.Value))))));

                    container.Add(std);
                    break;
                }

                case DSICoverageIntervalMU:
                {
                    var items = list.Cast<DSICoverageIntervalMU>().ToArray();
                    var ci    = new XElement(
                        si + (list[0].IsLegacy ? "coverageIntervalXMLList" : "coverageIntervalMUXMLList"),
                        new XElement(si + (list[0].IsLegacy ? "standardUncXMLList" : "valueStandardMUXMLList"),     DSIXmlFormatting.JoinXmlList(items.Select(x => DSIXmlFormatting.FormatDecimal(x.ValueStandardMU)))),
                        new XElement(si + "intervalMinXMLList",         DSIXmlFormatting.JoinXmlList(items.Select(x => DSIXmlFormatting.FormatDecimal(x.IntervalMin)))),
                        new XElement(si + "intervalMaxXMLList",         DSIXmlFormatting.JoinXmlList(items.Select(x => DSIXmlFormatting.FormatDecimal(x.IntervalMax)))),
                        new XElement(si + "coverageProbabilityXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatProbability(x.CoverageProbability))))));

                    if (items.All(x => !String.IsNullOrWhiteSpace(x.Distribution)))
                        ci.Add(new XElement(si + "distributionXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => x.Distribution!)))));

                    if (items.All(x => x.DistributionParameter1.HasValue))
                        ci.Add(new XElement(si + "distrParameter1XMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.DistributionParameter1!.Value))))));

                    if (items.All(x => x.DistributionParameter2.HasValue))
                        ci.Add(new XElement(si + "distrParameter2XMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDecimal(x.DistributionParameter2!.Value))))));

                    if (items.All(x => x.DegreesOfFreedom.HasValue))
                        ci.Add(new XElement(si + "degreesOfFreedomXMLList", DSIXmlFormatting.JoinXmlList(CollapseIfUniform(items.Select(x => DSIXmlFormatting.FormatDegreesOfFreedom(x.DegreesOfFreedom!.Value))))));

                    if (list[0].IsLegacy)
                        return ci;
                    container.Add(ci);
                    break;
                }

                case DSIDependenciesMU:
                {
                    var items = list.Cast<DSIDependenciesMU>().ToArray();
                    container.Add(new XElement(si + "dependenciesMUXMLList", items.Select(x => x.ToChoiceElement())));
                    break;
                }
            }

            return container;
        }

        private static Boolean TryParseUnivariateUncertaintyXmlList(XElement                                                         container,
                                                                    Int32                                                            expectedCount,
                                                                    [NotNullWhen(true)] out IReadOnlyList<DSIUnivariateUncertainty>? result)
        {
            result = null;
            var si = DCCSchema.SINamespace;

            var legacy = container.Name != si + "measurementUncertaintyUnivariateXMLList";
            var choice = legacy ? container : container.Elements().FirstOrDefault();
            if (choice is null || (!legacy && container.Elements().Skip(1).Any()))
                return false;

            var expanded = choice.Name == si + (legacy ? "expandedUncXMLList" : "expandedMUXMLList");
            var interval = choice.Name == si + (legacy ? "coverageIntervalXMLList" : "coverageIntervalMUXMLList");
            if (expanded || interval || choice.Name == si + "standardMUXMLList")
            {
                // Each column may be shared or per measurement, independently of the magnitude.
                var count = 1;
                Boolean ValidLength(Int32 length)
                {
                    if (length == expectedCount)
                        count = expectedCount;
                    return length == 1 || length == expectedCount;
                }

                Boolean ReadDecimals(String name, out Decimal[] values)
                    => DSIXmlFormatting.TryParseDecimalList(choice.Element(si + name)?.Value, out values) &&
                       ValidLength(values.Length);

                var magnitude = expanded ? (legacy ? "uncertaintyXMLList" : "valueExpandedMUXMLList")
                                         : (legacy ? "standardUncXMLList" : "valueStandardMUXMLList");
                if (!ReadDecimals(magnitude, out var u) || u.Any(value => value < 0m))
                    return false;

                Decimal[] factors = [], mins = [], maxs = [];
                if (expanded && (!ReadDecimals("coverageFactorXMLList", out factors) || factors.Any(k => k < 1m)))
                    return false;
                if (interval && (!ReadDecimals("intervalMinXMLList", out mins) || !ReadDecimals("intervalMaxXMLList", out maxs)))
                    return false;

                Double?[] probabilities = [];
                if (expanded || interval)
                {
                    var tokens = DSIXmlFormatting.SplitXmlList(choice.Element(si + "coverageProbabilityXMLList")?.Value);
                    if (!ValidLength(tokens.Length))
                        return false;
                    probabilities = new Double?[tokens.Length];
                    for (var i = 0; i < tokens.Length; i++)
                        if (!DSIXmlFormatting.TryParseOptionalProbability(tokens[i], out probabilities[i]))
                            return false;
                }

                var distribution = choice.Element(si + "distributionXMLList");
                var names = DSIXmlFormatting.SplitXmlList(distribution?.Value);
                if (distribution is not null && !ValidLength(names.Length))
                    return false;

                Decimal[] p1 = [], p2 = [];
                if (choice.Element(si + "distrParameter1XMLList") is not null && (legacy || !ReadDecimals("distrParameter1XMLList", out p1)))
                    return false;
                if (choice.Element(si + "distrParameter2XMLList") is not null && (legacy || !ReadDecimals("distrParameter2XMLList", out p2)))
                    return false;

                Double?[] dofs = [];
                if (choice.Element(si + "degreesOfFreedomXMLList") is { } degrees)
                {
                    var tokens = DSIXmlFormatting.SplitXmlList(degrees.Value);
                    if (legacy || !ValidLength(tokens.Length))
                        return false;
                    dofs = new Double?[tokens.Length];
                    for (var i = 0; i < tokens.Length; i++)
                        if (!DSIXmlFormatting.TryParseOptionalDof(tokens[i], out dofs[i]) || dofs[i] < 1)
                            return false;
                }

                var list = new DSIUnivariateUncertainty[count];
                for (var i = 0; i < count; i++)
                {
                    var value = Pick(u, i);
                    var name = names.Length > 0 ? Pick(names, i) : null;
                    Decimal? parameter1 = p1.Length > 0 ? Pick(p1, i) : null;
                    Decimal? parameter2 = p2.Length > 0 ? Pick(p2, i) : null;
                    var dof = dofs.Length > 0 ? Pick(dofs, i) : null;
                    if (expanded)
                        list[i] = new DSIExpandedMU(value, Pick(factors, i), Pick(probabilities, i),
                                                    name, parameter1, parameter2, dof) { IsLegacy = legacy };
                    else if (interval)
                        list[i] = new DSICoverageIntervalMU(value, Pick(mins, i), Pick(maxs, i), Pick(probabilities, i),
                                                            name, parameter1, parameter2, dof) { IsLegacy = legacy };
                    else
                        list[i] = new DSIStandardMU(value, name, parameter1, parameter2, dof);
                }

                result = list;
                return true;
            }

            if (container.Element(si + "dependenciesMUXMLList") is { } depList)
            {
                var depEls = depList.Elements(si + "dependenciesMU").ToArray();
                if (depEls.Length != 1 && depEls.Length != expectedCount)
                    return false;

                var list = new DSIUnivariateUncertainty[depEls.Length];
                for (var i = 0; i < depEls.Length; i++)
                {
                    if (!DSIDependenciesMU.TryParse(depEls[i], out var parsedDep))
                        return false;

                    list[i] = parsedDep;
                }

                result = list;
                return true;
            }

            return false;
        }

        internal static IReadOnlyList<DSIQuantityKindPid>? TryReadQuantityKindXmlList(XElement parent, Int32 expectedCount, out Boolean ok)
        {
            ok     = true;
            var si = DCCSchema.SINamespace;

            var sidf = parent.Element(si + "quantityTypeSIDFXMLList");
            var qudt = parent.Element(si + "quantityTypeQUDTXMLList");
            var el   = sidf ?? qudt;
            if (el is null)
                return null;

            var fw     = sidf is not null ? DSIPidFramework.SIDF : DSIPidFramework.QUDT;
            var tokens = DSIXmlFormatting.SplitXmlList(el.Value);
            if (tokens.Length != 1 && tokens.Length != expectedCount)
            {
                ok = false;
                return null;
            }

            return tokens.Select(t => new DSIQuantityKindPid(fw, t)).ToArray();
        }

        internal static IReadOnlyList<DSIUnitPid>? TryReadUnitPidXmlList(XElement parent, String baseName, Int32 expectedCount, out Boolean ok)
        {
            ok     = true;
            var si = DCCSchema.SINamespace;

            var sidf = parent.Element(si + $"{baseName}SIDFXMLList");
            var qudt = parent.Element(si + $"{baseName}QUDTXMLList");
            var el   = sidf ?? qudt;
            if (el is null)
                return null;

            var fw     = sidf is not null ? DSIPidFramework.SIDF : DSIPidFramework.QUDT;
            var tokens = DSIXmlFormatting.SplitXmlList(el.Value);
            if (tokens.Length != 1 && tokens.Length != expectedCount)
            {
                ok = false;
                return null;
            }

            return tokens.Select(t => new DSIUnitPid(fw, t)).ToArray();
        }

        internal static IReadOnlyList<T>? NormalizeOptionalList<T>(IEnumerable<T>? source,
                                                                   Int32           expectedCount,
                                                                   String          paramName,
                                                                   Boolean         allowSingleShared = false)
        {
            if (source is null)
                return null;

            var arr = source.ToArray();
            if (arr.Length == 0)
                return null;

            if (arr.Length != expectedCount && (!allowSingleShared || arr.Length != 1))
                throw new ArgumentException($"List '{paramName}' must have count {expectedCount}{(allowSingleShared ? " or 1" : "")}.", paramName);

            return arr;
        }

        internal static T Pick<T>(IReadOnlyList<T> list, Int32 index)
            => list.Count == 1 ? list[0] : list[index];

        internal static Boolean TryParseDependenciesList(XElement                                                 container,
                                                         [NotNullWhen(true)] out IReadOnlyList<DSIDependenciesMU>? result)
        {
            result = null;
            var si     = DCCSchema.SINamespace;
            var depEls = container.Elements(si + "dependenciesMU").ToArray();
            if (depEls.Length == 0)
                return false;

            var list = new DSIDependenciesMU[depEls.Length];
            for (var i = 0; i < depEls.Length; i++)
            {
                if (!DSIDependenciesMU.TryParse(depEls[i], out var parsedDep))
                    return false;
                list[i] = parsedDep;
            }

            result = list;
            return true;
        }

        internal static IReadOnlyList<String> CollapseIfUniform(IEnumerable<String> items)
        {
            var arr = items.ToArray();
            return arr.Length > 1 && arr.All(x => String.Equals(x, arr[0], StringComparison.Ordinal))
                       ? [arr[0]]
                       : arr;
        }
    }

    /// <summary>
    /// Represents a space-separated PTB D-SI v2.3.0 list of real intervals (<c>si:realIntervalXMLList</c>).
    /// </summary>
    public sealed record DSIRealIntervalXmlList : IDSIQuantity
    {
        /// <summary>The XML element name <c>si:realIntervalXMLList</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "realIntervalXMLList";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the lower bounds.</summary>
        public IReadOnlyList<Decimal> LowerBounds { get; }

        /// <summary>Gets the upper bounds.</summary>
        public IReadOnlyList<Decimal> UpperBounds { get; }

        /// <summary>Gets a value indicating whether the lower bounds are inclusive.</summary>
        public Boolean LowerBoundsInclusive { get; }

        /// <summary>Gets a value indicating whether the upper bounds are inclusive.</summary>
        public Boolean UpperBoundsInclusive { get; }

        /// <summary>Gets the units (1 shared unit or <c>LowerBounds.Count</c> units).</summary>
        public IReadOnlyList<DSIUnit> Units { get; }

        /// <summary>Gets optional labels.</summary>
        public IReadOnlyList<String>? Labels { get; }

        /// <summary>Gets optional unit PIDs.</summary>
        public IReadOnlyList<DSIUnitPid>? UnitPids { get; }

        /// <summary>Gets optional quantity-kind PIDs.</summary>
        public IReadOnlyList<DSIQuantityKindPid>? QuantityKinds { get; }

        /// <summary>Gets optional timestamps.</summary>
        public IReadOnlyList<DateTimeOffset>? DateTimes { get; }

        /// <summary>Creates a validated <see cref="DSIRealIntervalXmlList"/>.</summary>
        public DSIRealIntervalXmlList(IEnumerable<Decimal>             lowerBounds,
                                      IEnumerable<Decimal>             upperBounds,
                                      IEnumerable<DSIUnit>             units,
                                      Boolean                          lowerBoundsInclusive = true,
                                      Boolean                          upperBoundsInclusive = true,
                                      IEnumerable<String>?             labels               = null,
                                      IEnumerable<DSIUnitPid>?         unitPids             = null,
                                      IEnumerable<DSIQuantityKindPid>? quantityKinds        = null,
                                      IEnumerable<DateTimeOffset>?     dateTimes            = null)
        {
            LowerBounds          = [.. lowerBounds];
            UpperBounds          = [.. upperBounds];
            Units                = [.. units];
            LowerBoundsInclusive = lowerBoundsInclusive;
            UpperBoundsInclusive = upperBoundsInclusive;

            if (LowerBounds.Count == 0 || LowerBounds.Count != UpperBounds.Count)
                throw new ArgumentException("LowerBounds and UpperBounds must be non-empty and have matching counts.");

            if (Units.Count != 1 && Units.Count != LowerBounds.Count)
                throw new ArgumentException("Units must contain 1 shared unit or LowerBounds.Count units.");

            Labels        = DSIRealListXmlList.NormalizeOptionalList(labels,        LowerBounds.Count, nameof(labels));
            UnitPids      = DSIRealListXmlList.NormalizeOptionalList(unitPids,      LowerBounds.Count, nameof(unitPids),      allowSingleShared: true);
            QuantityKinds = DSIRealListXmlList.NormalizeOptionalList(quantityKinds, LowerBounds.Count, nameof(quantityKinds), allowSingleShared: true);
            DateTimes     = DSIRealListXmlList.NormalizeOptionalList(dateTimes,     LowerBounds.Count, nameof(dateTimes),     allowSingleShared: true);
        }

        /// <summary>Expands this list into individual <see cref="DSIRealInterval"/> instances.</summary>
        public IReadOnlyList<DSIRealInterval> ExpandToIntervals()
        {
            var arr = new DSIRealInterval[LowerBounds.Count];
            for (var i = 0; i < arr.Length; i++)
            {
                arr[i] = new DSIRealInterval(
                    LowerBound:          LowerBounds[i],
                    UpperBound:          UpperBounds[i],
                    Unit:                DSIRealListXmlList.Pick(Units, i),
                    LowerBoundInclusive: LowerBoundsInclusive,
                    UpperBoundInclusive: UpperBoundsInclusive,
                    Label:               Labels is not null ? DSIRealListXmlList.Pick(Labels, i) : null,
                    UnitPid:             UnitPids is not null ? DSIRealListXmlList.Pick(UnitPids, i) : null,
                    QuantityKind:        QuantityKinds is not null ? DSIRealListXmlList.Pick(QuantityKinds, i) : null,
                    DateTime:            DateTimes is not null ? DSIRealListXmlList.Pick(DateTimes, i) : null);
            }

            return arr;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si      = DCCSchema.SINamespace;
            var el      = new XElement(XmlName);
            var minName = LowerBoundsInclusive ? "valueLowerBoundIncludedXMLList" : "valueLowerBoundExcludedXMLList";
            var maxName = UpperBoundsInclusive ? "valueUpperBoundIncludedXMLList" : "valueUpperBoundExcludedXMLList";

            if (Labels is { Count: > 0 })
                el.Add(new XElement(si + "labelXMLList", DSIXmlFormatting.JoinXmlList(Labels)));

            el.Add(new XElement(si + minName,      DSIXmlFormatting.JoinXmlList(LowerBounds.Select(DSIXmlFormatting.FormatDecimal))));
            el.Add(new XElement(si + maxName,      DSIXmlFormatting.JoinXmlList(UpperBounds.Select(DSIXmlFormatting.FormatDecimal))));
            el.Add(new XElement(si + "unitXMLList", DSIXmlFormatting.JoinXmlList(Units.Select(u => u.Text))));

            if (UnitPids is { Count: > 0 })
            {
                var suffix = UnitPids[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                el.Add(new XElement(si + $"unitPid{suffix}", DSIXmlFormatting.JoinXmlList(UnitPids.Select(p => p.Pid))));
            }

            if (QuantityKinds is { Count: > 0 })
            {
                var suffix = QuantityKinds[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                el.Add(new XElement(si + $"quantityType{suffix}", DSIXmlFormatting.JoinXmlList(QuantityKinds.Select(q => q.Pid))));
            }

            if (DateTimes is { Count: > 0 })
                el.Add(new XElement(si + "dateTimeXMLList", DSIXmlFormatting.JoinXmlList(DateTimes.Select(DSIXmlFormatting.FormatDateTime))));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:realIntervalXMLList&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                                          element,
                                       [NotNullWhen(true)] out DSIRealIntervalXmlList?   result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si     = DCCSchema.SINamespace;
            var minInc = element.Element(si + "valueLowerBoundIncludedXMLList");
            var minExc = element.Element(si + "valueLowerBoundExcludedXMLList");
            var maxInc = element.Element(si + "valueUpperBoundIncludedXMLList");
            var maxExc = element.Element(si + "valueUpperBoundExcludedXMLList");

            if ((minInc ?? minExc) is not { } minEl ||
                (maxInc ?? maxExc) is not { } maxEl ||
                !DSIXmlFormatting.TryParseDecimalList(minEl.Value, out var lowers) ||
                !DSIXmlFormatting.TryParseDecimalList(maxEl.Value, out var uppers) ||
                lowers.Length != uppers.Length)
            {
                return false;
            }

            var unitTokens = DSIXmlFormatting.SplitXmlList(element.Element(si + "unitXMLList")?.Value);
            if (unitTokens.Length != 1 && unitTokens.Length != lowers.Length)
                return false;

            var upids = DSIRealListXmlList.TryReadUnitPidXmlList(element, "unitPid", lowers.Length, out var upidOk);
            var qks   = DSIRealListXmlList.TryReadQuantityKindXmlList(element, lowers.Length, out var qkOk);
            if (!upidOk || !qkOk)
                return false;

            String[]? labels = null;
            if (element.Element(si + "labelXMLList") is { } lEl)
            {
                labels = DSIXmlFormatting.SplitXmlList(lEl.Value);
                if (labels.Length != lowers.Length)
                    return false;
            }

            DateTimeOffset[]? dts = null;
            if (element.Element(si + "dateTimeXMLList") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTimeList(dtEl.Value, out dts) ||
                    (dts.Length != 1 && dts.Length != lowers.Length))
                {
                    return false;
                }
            }

            result = new DSIRealIntervalXmlList(
                lowers,
                uppers,
                unitTokens.Select(u => new DSIUnit(u)),
                minInc is not null,
                maxInc is not null,
                labels,
                upids,
                qks,
                dts);

            return true;
        }
    }

    /// <summary>
    /// Represents a structured PTB D-SI v2.3.0 list of <see cref="DSIComplex"/> quantities (<c>si:complexList</c>).
    /// </summary>
    public sealed record DSIComplexList : IDSIListMember
    {
        /// <summary>The XML element name <c>si:complexList</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "complexList";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the non-empty list of <see cref="DSIComplex"/> items.</summary>
        public IReadOnlyList<DSIComplex> Items { get; }

        /// <summary>Gets an optional list label.</summary>
        public String? Label { get; }

        /// <summary>Gets an optional list timestamp.</summary>
        public DateTimeOffset? DateTime { get; }

        /// <summary>Gets an optional list quantity-kind PID.</summary>
        public DSIQuantityKindPid? ListQuantityKind { get; }

        /// <summary>Gets an optional shared list unit.</summary>
        public DSIUnit? ListUnit { get; }

        /// <summary>Gets an optional shared phase unit (polar items).</summary>
        public DSIUnit? ListUnitPhase { get; }

        /// <summary>Gets an optional list unit PID.</summary>
        public DSIUnitPid? ListUnitPid { get; }

        /// <summary>Gets an optional list phase-unit PID.</summary>
        public DSIUnitPid? ListUnitPhasePid { get; }

        /// <summary>Gets an optional list-level bivariate uncertainty.</summary>
        public DSIRegionMU? ListBivariateUncertainty { get; }

        /// <summary>Preserve the optional empty choice in listBivariateUncType.</summary>
        public Boolean EmptyListBivariateUnc { get; init; }

        /// <summary>Gets optional list-level bivariate dependency uncertainty entries (<c>si:bivariateDependenciesMU</c>).</summary>
        public IReadOnlyList<DSIDependenciesMU>? ListBivariateDependencies { get; init; }

        /// <summary>Gets an optional multivariate uncertainty across the complex vector.</summary>
        public DSIRegionMU? MultivariateUncertainty { get; }

        /// <summary>Creates a validated <see cref="DSIComplexList"/>.</summary>
        public DSIComplexList(IEnumerable<DSIComplex> items,
                              String?                 label                    = null,
                              DateTimeOffset?         dateTime                 = null,
                              DSIQuantityKindPid?     listQuantityKind         = null,
                              DSIUnit?                listUnit                 = null,
                              DSIUnit?                listUnitPhase            = null,
                              DSIUnitPid?             listUnitPid              = null,
                              DSIUnitPid?             listUnitPhasePid         = null,
                              DSIRegionMU?            listBivariateUncertainty = null,
                              DSIRegionMU?            multivariateUncertainty  = null)
        {
            ArgumentNullException.ThrowIfNull(items);
            var arr = items.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A <si:complexList> must contain at least one <si:complex> element.", nameof(items));

            Items                    = arr;
            Label                    = label;
            DateTime                 = dateTime;
            ListQuantityKind         = listQuantityKind;
            ListUnit                 = listUnit;
            ListUnitPhase            = listUnitPhase;
            ListUnitPid              = listUnitPid;
            ListUnitPhasePid         = listUnitPhasePid;
            ListBivariateUncertainty = listBivariateUncertainty;
            MultivariateUncertainty  = multivariateUncertainty;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (!String.IsNullOrWhiteSpace(Label))
                el.Add(new XElement(si + "label", Label));

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            if (ListQuantityKind.HasValue)
                el.Add(ListQuantityKind.Value.ToXml("listQuantityType"));

            if (ListUnit is not null)
                el.Add(new XElement(si + "listUnit", ListUnit.Text));

            if (ListUnitPhase is not null)
                el.Add(new XElement(si + "listUnitPhase", ListUnitPhase.Text));

            if (ListUnitPid.HasValue)
                el.Add(ListUnitPid.Value.ToXml("listUnitPid"));

            if (ListUnitPhasePid.HasValue)
                el.Add(ListUnitPhasePid.Value.ToXml("listUnitPhPid"));

            if (EmptyListBivariateUnc)
                el.Add(new XElement(si + "listBivariateUnc"));
            else if (ListBivariateUncertainty is not null)
                el.Add(ListBivariateUncertainty.ToContainerXml("listMeasurementUncertaintyBivariate"));
            else if (ListBivariateDependencies is { Count: > 0 })
                el.Add(new XElement(si + "listMeasurementUncertaintyBivariate",
                    new XElement(si + "bivariateDependenciesMU", ListBivariateDependencies.Select(d => d.ToChoiceElement()))));

            foreach (var item in Items)
            {
                var canOmitUnits = ListUnit is not null && item.Unit == ListUnit &&
                                   (item.Form == DSIComplexForm.Cartesian || (ListUnitPhase is not null && item.UnitPhase == ListUnitPhase));
                var sameBiv      = (ListBivariateUncertainty is not null && Equals(item.BivariateUncertainty, ListBivariateUncertainty)) ||
                                   (ListBivariateDependencies is not null && item.BivariateDependencies is not null && item.BivariateDependencies.SequenceEqual(ListBivariateDependencies));
                var itemToWrite  = sameBiv ? item.WithoutBivariateUncertainty() : item;
                el.Add(itemToWrite.ToXml(includeUnits: !canOmitUnits));
            }

            if (MultivariateUncertainty is not null)
                el.Add(MultivariateUncertainty.ToContainerXml("measurementUncertaintyMultivariate"));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:complexList&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                                  element,
                                       [NotNullWhen(true)] out DSIComplexList?   result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si = DCCSchema.SINamespace;

            DateTimeOffset? dt = null;
            if (element.Element(si + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;

                dt = parsedDt;
            }

            var listUnitText      = element.Element(si + "listUnit")?.Value;
            var listUnitPhaseText = element.Element(si + "listUnitPhase")?.Value;
            var listUnit          = !String.IsNullOrWhiteSpace(listUnitText)      ? new DSIUnit(listUnitText)      : null;
            var listUnitPhase     = !String.IsNullOrWhiteSpace(listUnitPhaseText) ? new DSIUnit(listUnitPhaseText) : null;

            DSIRegionMU?                      listBiv     = null;
            IReadOnlyList<DSIDependenciesMU>? listBivDeps = null;
            var lbEl  = element.Element(si + "listMeasurementUncertaintyBivariate") ?? element.Element(si + "listBivariateUnc");
            var empty = lbEl is { HasElements: false } && lbEl.Name == si + "listBivariateUnc";
            if (lbEl is not null && !empty)
            {
                if (lbEl.Element(si + "bivariateDependenciesMU") is { } bdEl)
                {
                    if (!DSIRealListXmlList.TryParseDependenciesList(bdEl, out listBivDeps))
                        return false;
                }
                else if (!DSIRegionMU.TryParseContainer(lbEl, out listBiv))
                {
                    return false;
                }
            }

            DSIRegionMU? multiUnc = null;
            if ((element.Element(si + "measurementUncertaintyMultivariate") ?? DSIRegionMU.LegacyContainer(element)) is { } mEl &&
                !DSIRegionMU.TryParseContainer(mEl, out multiUnc))
            {
                return false;
            }

            var complexEls = element.Elements(si + "complex").ToArray();
            if (complexEls.Length == 0)
                return false;

            var items = new List<DSIComplex>(complexEls.Length);
            foreach (var cEl in complexEls)
            {
                if (!DSIComplex.TryParse(cEl, out var parsedComplex, listUnit, listUnitPhase, listBiv, listBivDeps))
                    return false;

                items.Add(parsedComplex);
            }

            result = new DSIComplexList(
                items,
                element.Element(si + "label")?.Value,
                dt,
                DSIQuantityKindPid.TryReadFrom(element, "listQuantityType"),
                listUnit,
                listUnitPhase,
                DSIUnitPid.TryReadFrom(element, "listUnitPid"),
                DSIUnitPid.TryReadFrom(element, "listUnitPhPid"),
                listBiv,
                multiUnc)
                { ListBivariateDependencies = listBivDeps, EmptyListBivariateUnc = empty };

            return true;
        }
    }

    /// <summary>
    /// Represents a space-separated PTB D-SI v2.3.0 vector of complex quantities (<c>si:complexListXMLList</c>).
    /// </summary>
    public sealed record DSIComplexListXmlList : IDSIListMember
    {
        /// <summary>The XML element name <c>si:complexListXMLList</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "complexListXMLList";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the coordinate form (<see cref="DSIComplexForm.Cartesian"/> or <see cref="DSIComplexForm.Polar"/>).</summary>
        public DSIComplexForm Form { get; }

        /// <summary>Gets the real components (Cartesian) or magnitudes (Polar).</summary>
        public IReadOnlyList<Decimal> FirstComponents { get; }

        /// <summary>Gets the imaginary components (Cartesian) or phase angles (Polar).</summary>
        public IReadOnlyList<Decimal> SecondComponents { get; }

        /// <summary>Gets the units (1 shared unit or <c>FirstComponents.Count</c> units).</summary>
        public IReadOnlyList<DSIUnit> Units { get; }

        /// <summary>Gets the phase angular units when <see cref="Form"/> is <see cref="DSIComplexForm.Polar"/>.</summary>
        public IReadOnlyList<DSIUnit>? PhaseUnits { get; }

        /// <summary>Gets optional labels.</summary>
        public IReadOnlyList<String>? Labels { get; }

        /// <summary>Gets optional quantity-kind PIDs.</summary>
        public IReadOnlyList<DSIQuantityKindPid>? QuantityKinds { get; }

        /// <summary>Gets optional unit PIDs.</summary>
        public IReadOnlyList<DSIUnitPid>? UnitPids { get; }

        /// <summary>Gets optional phase-unit PIDs.</summary>
        public IReadOnlyList<DSIUnitPid>? PhaseUnitPids { get; }

        /// <summary>Gets optional timestamps.</summary>
        public IReadOnlyList<DateTimeOffset>? DateTimes { get; }

        /// <summary>Gets an optional bivariate coverage region.</summary>
        public DSIRegionMU? BivariateUncertainty { get; }

        /// <summary>Gets optional bivariate dependency uncertainty entries (<c>si:bivariateDependenciesMUXMLList</c>).</summary>
        public IReadOnlyList<DSIDependenciesMU>? BivariateDependencies { get; init; }

        /// <summary>Gets an optional multivariate coverage region.</summary>
        public DSIRegionMU? MultivariateUncertainty { get; }

        /// <summary>Gets optional multivariate dependency uncertainty entries (<c>si:multiDependenciesMUXMLList</c>).</summary>
        public IReadOnlyList<DSIDependenciesMU>? MultivariateDependencies { get; init; }

        private DSIComplexListXmlList(DSIComplexForm                   form,
                                      IReadOnlyList<Decimal>           firstComponents,
                                      IReadOnlyList<Decimal>           secondComponents,
                                      IReadOnlyList<DSIUnit>           units,
                                      IReadOnlyList<DSIUnit>?          phaseUnits,
                                      IReadOnlyList<String>?           labels,
                                      IReadOnlyList<DSIQuantityKindPid>? quantityKinds,
                                      IReadOnlyList<DSIUnitPid>?       unitPids,
                                      IReadOnlyList<DSIUnitPid>?       phaseUnitPids,
                                      IReadOnlyList<DateTimeOffset>?   dateTimes,
                                      DSIRegionMU?                     bivariateUncertainty,
                                      DSIRegionMU?                     multivariateUncertainty)
        {
            Form                    = form;
            FirstComponents         = firstComponents;
            SecondComponents        = secondComponents;
            Units                   = units;
            PhaseUnits              = phaseUnits;
            Labels                  = labels;
            QuantityKinds           = quantityKinds;
            UnitPids                = unitPids;
            PhaseUnitPids           = phaseUnitPids;
            DateTimes               = dateTimes;
            BivariateUncertainty    = bivariateUncertainty;
            MultivariateUncertainty = multivariateUncertainty;
        }

        /// <summary>Creates a Cartesian <see cref="DSIComplexListXmlList"/>.</summary>
        public static DSIComplexListXmlList FromCartesian(IEnumerable<Decimal>             realValues,
                                                          IEnumerable<Decimal>             imagValues,
                                                          IEnumerable<DSIUnit>             units,
                                                          IEnumerable<String>?             labels                  = null,
                                                          IEnumerable<DSIQuantityKindPid>? quantityKinds           = null,
                                                          IEnumerable<DSIUnitPid>?         unitPids                = null,
                                                          IEnumerable<DateTimeOffset>?     dateTimes               = null,
                                                          DSIRegionMU?                     bivariateUncertainty    = null,
                                                          DSIRegionMU?                     multivariateUncertainty = null)
        {
            var r = realValues.ToArray();
            var i = imagValues.ToArray();
            var u = units.ToArray();

            if (r.Length == 0 || r.Length != i.Length || (u.Length != 1 && u.Length != r.Length))
                throw new ArgumentException("Cartesian complex XMLList requires non-empty matching real/imag counts and 1 or N units.");

            return new DSIComplexListXmlList(
                DSIComplexForm.Cartesian,
                r,
                i,
                u,
                null,
                DSIRealListXmlList.NormalizeOptionalList(labels,        r.Length, nameof(labels)),
                DSIRealListXmlList.NormalizeOptionalList(quantityKinds, r.Length, nameof(quantityKinds), allowSingleShared: true),
                DSIRealListXmlList.NormalizeOptionalList(unitPids,      r.Length, nameof(unitPids),      allowSingleShared: true),
                null,
                DSIRealListXmlList.NormalizeOptionalList(dateTimes,     r.Length, nameof(dateTimes),     allowSingleShared: true),
                bivariateUncertainty,
                multivariateUncertainty);
        }

        /// <summary>Creates a Polar <see cref="DSIComplexListXmlList"/>.</summary>
        public static DSIComplexListXmlList FromPolar(IEnumerable<Decimal>             magnitudes,
                                                      IEnumerable<Decimal>             phases,
                                                      IEnumerable<DSIUnit>             units,
                                                      IEnumerable<DSIUnit>             phaseUnits,
                                                      IEnumerable<String>?             labels                  = null,
                                                      IEnumerable<DSIQuantityKindPid>? quantityKinds           = null,
                                                      IEnumerable<DSIUnitPid>?         unitPids                = null,
                                                      IEnumerable<DSIUnitPid>?         phaseUnitPids           = null,
                                                      IEnumerable<DateTimeOffset>?     dateTimes               = null,
                                                      DSIRegionMU?                     bivariateUncertainty    = null,
                                                      DSIRegionMU?                     multivariateUncertainty = null)
        {
            var m  = magnitudes.ToArray();
            var p  = phases.ToArray();
            var u  = units.ToArray();
            var pu = phaseUnits.ToArray();

            if (m.Length == 0 || m.Length != p.Length || (u.Length != 1 && u.Length != m.Length) || (pu.Length != 1 && pu.Length != m.Length))
                throw new ArgumentException("Polar complex XMLList requires non-empty matching magnitude/phase counts and 1 or N units.");

            return new DSIComplexListXmlList(
                DSIComplexForm.Polar,
                m,
                p,
                u,
                pu,
                DSIRealListXmlList.NormalizeOptionalList(labels,        m.Length, nameof(labels)),
                DSIRealListXmlList.NormalizeOptionalList(quantityKinds, m.Length, nameof(quantityKinds), allowSingleShared: true),
                DSIRealListXmlList.NormalizeOptionalList(unitPids,      m.Length, nameof(unitPids),      allowSingleShared: true),
                DSIRealListXmlList.NormalizeOptionalList(phaseUnitPids, m.Length, nameof(phaseUnitPids), allowSingleShared: true),
                DSIRealListXmlList.NormalizeOptionalList(dateTimes,     m.Length, nameof(dateTimes),     allowSingleShared: true),
                bivariateUncertainty,
                multivariateUncertainty);
        }

        /// <summary>Expands this vector into individual <see cref="DSIComplex"/> items.</summary>
        public IReadOnlyList<DSIComplex> ExpandToComplexes()
        {
            var arr = new DSIComplex[FirstComponents.Count];
            for (var i = 0; i < arr.Length; i++)
            {
                var label = Labels is not null ? DSIRealListXmlList.Pick(Labels, i) : null;
                var qk    = QuantityKinds is not null ? DSIRealListXmlList.Pick(QuantityKinds, i) : (DSIQuantityKindPid?) null;
                var upid  = UnitPids is not null ? DSIRealListXmlList.Pick(UnitPids, i) : (DSIUnitPid?) null;
                var dt    = DateTimes is not null ? DSIRealListXmlList.Pick(DateTimes, i) : (DateTimeOffset?) null;

                arr[i] = Form == DSIComplexForm.Cartesian
                             ? DSIComplex.FromCartesian(
                                 FirstComponents[i],
                                 SecondComponents[i],
                                 DSIRealListXmlList.Pick(Units, i),
                                 label,
                                 null,
                                 qk,
                                 upid,
                                 dt,
                                 BivariateUncertainty)
                             : DSIComplex.FromPolar(
                                 FirstComponents[i],
                                 SecondComponents[i],
                                 DSIRealListXmlList.Pick(Units, i),
                                 DSIRealListXmlList.Pick(PhaseUnits!, i),
                                 label,
                                 null,
                                 qk,
                                 upid,
                                 PhaseUnitPids is not null ? DSIRealListXmlList.Pick(PhaseUnitPids, i) : null,
                                 dt,
                                 BivariateUncertainty);
            }

            return arr;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (Labels is { Count: > 0 })
                el.Add(new XElement(si + "labelXMLList", DSIXmlFormatting.JoinXmlList(Labels)));

            if (QuantityKinds is { Count: > 0 })
            {
                var suffix = QuantityKinds[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                el.Add(new XElement(si + $"quantityType{suffix}", DSIXmlFormatting.JoinXmlList(QuantityKinds.Select(q => q.Pid))));
            }

            if (Form == DSIComplexForm.Cartesian)
            {
                el.Add(new XElement(si + "valueRealXMLList", DSIXmlFormatting.JoinXmlList(FirstComponents.Select(DSIXmlFormatting.FormatDecimal))));
                el.Add(new XElement(si + "valueImagXMLList", DSIXmlFormatting.JoinXmlList(SecondComponents.Select(DSIXmlFormatting.FormatDecimal))));
                el.Add(new XElement(si + "unitXMLList",      DSIXmlFormatting.JoinXmlList(Units.Select(u => u.Text))));

                if (UnitPids is { Count: > 0 })
                {
                    var suffix = UnitPids[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                    el.Add(new XElement(si + $"unitPid{suffix}", DSIXmlFormatting.JoinXmlList(UnitPids.Select(p => p.Pid))));
                }
            }
            else
            {
                el.Add(new XElement(si + "valueMagnitudeXMLList", DSIXmlFormatting.JoinXmlList(FirstComponents.Select(DSIXmlFormatting.FormatDecimal))));
                el.Add(new XElement(si + "valuePhaseXMLList",     DSIXmlFormatting.JoinXmlList(SecondComponents.Select(DSIXmlFormatting.FormatDecimal))));
                el.Add(new XElement(si + "unitXMLList",           DSIXmlFormatting.JoinXmlList(Units.Select(u => u.Text))));
                el.Add(new XElement(si + "unitPhaseXMLList",      DSIXmlFormatting.JoinXmlList(PhaseUnits!.Select(u => u.Text))));

                if (UnitPids is { Count: > 0 })
                {
                    var suffix = UnitPids[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                    el.Add(new XElement(si + $"unitPid{suffix}", DSIXmlFormatting.JoinXmlList(UnitPids.Select(p => p.Pid))));
                }

                if (PhaseUnitPids is { Count: > 0 })
                {
                    var suffix = PhaseUnitPids[0].Framework == DSIPidFramework.SIDF ? "SIDFXMLList" : "QUDTXMLList";
                    el.Add(new XElement(si + $"unitPhPid{suffix}", DSIXmlFormatting.JoinXmlList(PhaseUnitPids.Select(p => p.Pid))));
                }
            }

            if (DateTimes is { Count: > 0 })
                el.Add(new XElement(si + "dateTimeXMLList", DSIXmlFormatting.JoinXmlList(DateTimes.Select(DSIXmlFormatting.FormatDateTime))));

            if (BivariateUncertainty is not null)
                el.Add(BivariateUncertainty.ToXmlListContainerXml("measurementUncertaintyBivariateXMLList"));
            else if (BivariateDependencies is { Count: > 0 })
                el.Add(new XElement(si + "measurementUncertaintyBivariateXMLList",
                    new XElement(si + "bivariateDependenciesMUXMLList", BivariateDependencies.Select(d => d.ToChoiceElement()))));

            if (MultivariateUncertainty is not null)
                el.Add(MultivariateUncertainty.ToXmlListContainerXml("measurementUncertaintyMultivariateXMLList"));
            else if (MultivariateDependencies is { Count: > 0 })
                el.Add(new XElement(si + "measurementUncertaintyMultivariateXMLList",
                    new XElement(si + "multiDependenciesMUXMLList", MultivariateDependencies.Select(d => d.ToChoiceElement()))));

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:complexListXMLList&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                                        element,
                                       [NotNullWhen(true)] out DSIComplexListXmlList?   result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si         = DCCSchema.SINamespace;
            var unitTokens = DSIXmlFormatting.SplitXmlList(element.Element(si + "unitXMLList")?.Value);
            if (unitTokens.Length == 0)
                return false;

            DSIRegionMU?                      biv     = null;
            IReadOnlyList<DSIDependenciesMU>? bivDeps = null;
            if (element.Element(si + "measurementUncertaintyBivariateXMLList") is { } bEl)
            {
                if (bEl.Element(si + "bivariateDependenciesMUXMLList") is { } bdEl)
                {
                    if (!DSIRealListXmlList.TryParseDependenciesList(bdEl, out bivDeps))
                        return false;
                }
                else if (!DSIRegionMU.TryParseXmlListContainer(bEl, out biv))
                {
                    return false;
                }
            }

            DSIRegionMU?                      multi     = null;
            IReadOnlyList<DSIDependenciesMU>? multiDeps = null;
            if (element.Element(si + "measurementUncertaintyMultivariateXMLList") is { } mEl)
            {
                if (mEl.Element(si + "multiDependenciesMUXMLList") is { } mdEl)
                {
                    if (!DSIRealListXmlList.TryParseDependenciesList(mdEl, out multiDeps))
                        return false;
                }
                else if (!DSIRegionMU.TryParseXmlListContainer(mEl, out multi))
                {
                    return false;
                }
            }

            if (element.Element(si + "valueRealXMLList") is { } rEl && element.Element(si + "valueImagXMLList") is { } iEl)
            {
                if (!DSIXmlFormatting.TryParseDecimalList(rEl.Value, out var rVals) ||
                    !DSIXmlFormatting.TryParseDecimalList(iEl.Value, out var iVals) ||
                    rVals.Length != iVals.Length ||
                    (unitTokens.Length != 1 && unitTokens.Length != rVals.Length))
                {
                    return false;
                }

                var qks   = DSIRealListXmlList.TryReadQuantityKindXmlList(element, rVals.Length, out var qkOk);
                var upids = DSIRealListXmlList.TryReadUnitPidXmlList(element, "unitPid", rVals.Length, out var upidOk);
                if (!qkOk || !upidOk)
                    return false;

                DateTimeOffset[]? dts = null;
                if (element.Element(si + "dateTimeXMLList") is { } dtEl &&
                    (!DSIXmlFormatting.TryParseDateTimeList(dtEl.Value, out dts) || (dts.Length != 1 && dts.Length != rVals.Length)))
                {
                    return false;
                }

                var labels = element.Element(si + "labelXMLList") is { } lEl ? DSIXmlFormatting.SplitXmlList(lEl.Value) : null;
                if (labels is not null && labels.Length != rVals.Length)
                    return false;

                result = FromCartesian(rVals, iVals, unitTokens.Select(u => new DSIUnit(u)), labels, qks, upids, dts, biv, multi)
                         with { BivariateDependencies = bivDeps, MultivariateDependencies = multiDeps };
                return true;
            }

            if (element.Element(si + "valueMagnitudeXMLList") is { } magEl && element.Element(si + "valuePhaseXMLList") is { } phEl)
            {
                var phaseUnitTokens = DSIXmlFormatting.SplitXmlList(element.Element(si + "unitPhaseXMLList")?.Value);
                if (!DSIXmlFormatting.TryParseDecimalList(magEl.Value, out var mVals) ||
                    !DSIXmlFormatting.TryParseDecimalList(phEl.Value, out var pVals)  ||
                    mVals.Length != pVals.Length ||
                    (unitTokens.Length != 1 && unitTokens.Length != mVals.Length) ||
                    (phaseUnitTokens.Length != 1 && phaseUnitTokens.Length != mVals.Length))
                {
                    return false;
                }

                var qks    = DSIRealListXmlList.TryReadQuantityKindXmlList(element, mVals.Length, out var qkOk);
                var upids  = DSIRealListXmlList.TryReadUnitPidXmlList(element, "unitPid",   mVals.Length, out var upidOk);
                var phPids = DSIRealListXmlList.TryReadUnitPidXmlList(element, "unitPhPid", mVals.Length, out var phPidOk);
                if (!qkOk || !upidOk || !phPidOk)
                    return false;

                DateTimeOffset[]? dts = null;
                if (element.Element(si + "dateTimeXMLList") is { } dtEl &&
                    (!DSIXmlFormatting.TryParseDateTimeList(dtEl.Value, out dts) || (dts.Length != 1 && dts.Length != mVals.Length)))
                {
                    return false;
                }

                var labels = element.Element(si + "labelXMLList") is { } lEl ? DSIXmlFormatting.SplitXmlList(lEl.Value) : null;
                if (labels is not null && labels.Length != mVals.Length)
                    return false;

                result = FromPolar(
                    mVals,
                    pVals,
                    unitTokens.Select(u => new DSIUnit(u)),
                    phaseUnitTokens.Select(u => new DSIUnit(u)),
                    labels,
                    qks,
                    upids,
                    phPids,
                    dts,
                    biv,
                    multi) with { BivariateDependencies = bivDeps, MultivariateDependencies = multiDeps };
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Represents a recursive PTB D-SI v2.3.0 composite list (<c>si:list</c> / <c>si:listType</c>)
    /// capable of holding multi-column tables, matrices, and higher-dimensional measurement structures.
    /// </summary>
    public sealed record DSIList : IDSIListMember
    {
        /// <summary>The XML element name <c>si:list</c>.</summary>
        public static readonly XName XmlName = DCCSchema.SINamespace + "list";

        /// <inheritdoc />
        public XName ElementName
            => XmlName;

        /// <summary>Gets the non-empty child list elements.</summary>
        public IReadOnlyList<IDSIListMember> Children { get; }

        /// <summary>Gets an optional label.</summary>
        public String? Label { get; }

        /// <summary>Gets an optional timestamp.</summary>
        public DateTimeOffset? DateTime { get; }

        /// <summary>Creates a validated <see cref="DSIList"/>.</summary>
        public DSIList(IEnumerable<IDSIListMember> children,
                       String?                     label    = null,
                       DateTimeOffset?             dateTime = null)
        {
            ArgumentNullException.ThrowIfNull(children);
            var arr = children.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A D-SI <si:list> must contain at least one child list element.", nameof(children));

            Children = arr;
            Label    = label;
            DateTime = dateTime;
        }

        /// <inheritdoc />
        public XElement ToXml()
        {
            var si = DCCSchema.SINamespace;
            var el = new XElement(XmlName);

            if (!String.IsNullOrWhiteSpace(Label))
                el.Add(new XElement(si + "label", Label));

            if (DateTime.HasValue)
                el.Add(new XElement(si + "dateTime", DSIXmlFormatting.FormatDateTime(DateTime.Value)));

            foreach (var child in Children)
                el.Add(child.ToXml());

            return el;
        }

        /// <summary>Attempts to parse a <c>&lt;si:list&gt;</c> element.</summary>
        public static Boolean TryParse(XElement                            element,
                                       [NotNullWhen(true)] out DSIList?   result)
        {
            result = null;
            if (element is null || element.Name != XmlName)
                return false;

            var si    = DCCSchema.SINamespace;
            var label = element.Element(si + "label")?.Value;

            DateTimeOffset? dt = null;
            if (element.Element(si + "dateTime") is { } dtEl)
            {
                if (!DSIXmlFormatting.TryParseDateTime(dtEl.Value, out var parsedDt))
                    return false;

                dt = parsedDt;
            }

            var children = new List<IDSIListMember>();
            foreach (var childEl in element.Elements())
            {
                if (childEl.Name == si + "label" || childEl.Name == si + "dateTime")
                    continue;

                if (!DSIQuantity.TryParse(childEl, out var parsedChild) || parsedChild is not IDSIListMember member)
                    return false;

                children.Add(member);
            }

            if (children.Count == 0)
                return false;

            result = new DSIList(children, label, dt);
            return true;
        }
    }

}
