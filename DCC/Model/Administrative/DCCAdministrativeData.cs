using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Instrument/item quantity (<c>dcc:instrumentQuantityType</c>, added in DCC v3.4.0) extending
    /// <c>dcc:primitiveQuantityGroup</c> with optional <c>&lt;dcc:metaDataList&gt;</c> entries.
    /// </summary>
    public sealed record DCCInstrumentQuantity(
        DCCQuantityValue                       Value,
        DCCText?                               Name         = null,
        DCCRichContent?                        Description  = null,
        IReadOnlyList<DCCStatementMetaData>?   MetaDataList = null,
        DCCReferenceAttributes?                References   = null,
        Int32?                                 Index        = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            el.Add(Value.ToXml(allowSIList: false));

            if (MetaDataList is { Count: > 0 })
                el.Add(new XElement(dcc + "metaDataList", MetaDataList.Select(m => m.ToXml(dcc + "metaData"))));

            References?.WriteTo(el);
            if (Index.HasValue)
                el.SetAttributeValue("index", Index.Value.ToString(CultureInfo.InvariantCulture));

            return el;
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCInstrumentQuantity? result)
        {
            result  = null;
            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            if (!DCCQuantityValue.TryExtractFromParent(element, allowSIList: false, out var val))
                return false;

            List<DCCStatementMetaData>? meta = null;
            if (element.Element(dcc + "metaDataList") is { } mListEl)
            {
                if (!DCCStatementMetaData.TryParseList(mListEl, "metaData", out meta))
                    return false;
            }

            Int32? idx = null;
            if (element.Attribute("index") is { } idxAttr)
            {
                if (!Int32.TryParse(idxAttr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIdx) || parsedIdx < 0)
                    return false;

                idx = parsedIdx;
            }

            result = new DCCInstrumentQuantity(val, name, desc, meta, DCCReferenceAttributes.ReadFrom(element), idx);
            return true;
        }
    }

    /// <summary>
    /// Semantic <c>refType</c> namespace definition (<c>dcc:refTypeDefinitionType</c>).
    /// </summary>
    public sealed record DCCRefTypeDefinition(
        DCCText               Name,
        String                Namespace,
        Uri                   Link,
        DCCRichContent?       Description = null,
        String?               Release     = null,
        String?               HashValue   = null,
        String?               Procedure   = null,
        IReadOnlyList<String>? RefTypes   = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            el.Add(new XElement(dcc + "namespace", DCCEnumFormatting.RequireNotEmpty(Namespace, nameof(Namespace))));
            el.Add(new XElement(dcc + "link",      Link.OriginalString));

            if (!String.IsNullOrWhiteSpace(Release))   el.Add(new XElement(dcc + "release",   Release.Trim()));
            if (!String.IsNullOrWhiteSpace(HashValue)) el.Add(new XElement(dcc + "value",     HashValue.Trim()));
            if (!String.IsNullOrWhiteSpace(Procedure)) el.Add(new XElement(dcc + "procedure", Procedure.Trim()));

            if (RefTypes is { Count: > 0 })
                el.SetAttributeValue("refType", DSIXmlFormatting.JoinXmlList(RefTypes));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCRefTypeDefinition? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            var ns  = element.Element(dcc + "namespace")?.Value;
            var lnk = element.Element(dcc + "link")?.Value;
            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name) ||
                String.IsNullOrWhiteSpace(ns) ||
                String.IsNullOrWhiteSpace(lnk) ||
                !Uri.TryCreate(lnk.Trim(), UriKind.RelativeOrAbsolute, out var uri))
            {
                return false;
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            var refTypes = DSIXmlFormatting.SplitXmlList(element.Attribute("refType")?.Value);

            result = new DCCRefTypeDefinition(
                name,
                ns.Trim(),
                uri,
                desc,
                element.Element(dcc + "release")?.Value.Trim(),
                element.Element(dcc + "value")?.Value.Trim(),
                element.Element(dcc + "procedure")?.Value.Trim(),
                refTypes.Length > 0 ? refTypes : null);
            return true;
        }
    }

    /// <summary>
    /// Performance location element (<c>dcc:performanceLocationType</c>).
    /// </summary>
    public sealed record DCCPerformanceLocation(
        DCCPerformanceLocationKind Kind,
        DCCReferenceAttributes?    References = null)
    {
        /// <summary>Implicitly wraps a <see cref="DCCPerformanceLocationKind"/>.</summary>
        public static implicit operator DCCPerformanceLocation(DCCPerformanceLocationKind kind)
            => new(kind);

        internal XElement ToXml(XName elementName)
        {
            var el = new XElement(elementName, DCCEnumFormatting.ToXml(Kind));
            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCPerformanceLocation? result)
        {
            result = null;
            if (element is null || !DCCEnumFormatting.TryParsePerformanceLocation(element.Value, out var kind))
                return false;

            result = new DCCPerformanceLocation(kind, DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Information about an amended or substituted predecessor DCC (<c>dcc:reportAmendedSubstitutedType</c>).
    /// </summary>
    public sealed record DCCReportAmendedSubstituted(
        DCCReportAmendmentKind  TypeOfChange,
        String                  ReplacedUniqueIdentifier,
        DCCReferenceAttributes? References = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(
                elementName,
                new XElement(dcc + "typeOfChange",             DCCEnumFormatting.ToXml(TypeOfChange)),
                new XElement(dcc + "replacedUniqueIdentifier", DCCEnumFormatting.RequireNotEmpty(ReplacedUniqueIdentifier, nameof(ReplacedUniqueIdentifier))));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCReportAmendedSubstituted? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            var rep = element.Element(dcc + "replacedUniqueIdentifier")?.Value;
            if (!DCCEnumFormatting.TryParseAmendmentKind(element.Element(dcc + "typeOfChange")?.Value, out var kind) ||
                String.IsNullOrWhiteSpace(rep))
            {
                return false;
            }

            result = new DCCReportAmendedSubstituted(kind, rep.Trim(), DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Core metadata of a Digital Calibration Certificate (<c>dcc:coreDataType</c>).
    /// </summary>
    public sealed record DCCCoreData
    {
        /// <summary>Gets the ISO 3166-1 country code of calibration (e.g. <c>DE</c>).</summary>
        public ISO3166CountryCode CountryCode { get; }

        /// <summary>Gets the ISO 639-1 language codes used in this DCC.</summary>
        public IReadOnlyList<ISO639LanguageCode> UsedLanguages { get; }

        /// <summary>Gets the mandatory ISO 639-1 language codes required to understand this DCC.</summary>
        public IReadOnlyList<ISO639LanguageCode> MandatoryLanguages { get; }

        /// <summary>Gets the globally unique identifier of this DCC.</summary>
        public String UniqueIdentifier { get; }

        /// <summary>Gets optional additional identifications.</summary>
        public IReadOnlyList<DCCIdentification>? Identifications { get; }

        /// <summary>Gets an optional receipt date of the calibration item.</summary>
        public DateOnly? ReceiptDate { get; }

        /// <summary>Gets the start date of the calibration performance.</summary>
        public DateOnly BeginPerformanceDate { get; }

        /// <summary>Gets the end date of the calibration performance.</summary>
        public DateOnly EndPerformanceDate { get; }

        /// <summary>Gets the location where the calibration was performed.</summary>
        public DCCPerformanceLocation PerformanceLocation { get; }

        /// <summary>Gets an optional issue date of the certificate.</summary>
        public DateOnly? IssueDate { get; }

        /// <summary>Gets optional replacement metadata when this DCC amends or substitutes an earlier certificate.</summary>
        public DCCReportAmendedSubstituted? ReportAmendedSubstituted { get; }

        /// <summary>Gets an optional cryptographic hash link to the previous calibration report.</summary>
        public DCCHash? PreviousReport { get; }

        /// <summary>Creates a validated <see cref="DCCCoreData"/>.</summary>
        public DCCCoreData(ISO3166CountryCode                 countryCode,
                           IEnumerable<ISO639LanguageCode>    usedLanguages,
                           IEnumerable<ISO639LanguageCode>    mandatoryLanguages,
                           String                             uniqueIdentifier,
                           DateOnly                           beginPerformanceDate,
                           DateOnly                           endPerformanceDate,
                           DCCPerformanceLocation             performanceLocation,
                           IEnumerable<DCCIdentification>?    identifications          = null,
                           DateOnly?                          receiptDate              = null,
                           DateOnly?                          issueDate                = null,
                           DCCReportAmendedSubstituted?       reportAmendedSubstituted = null,
                           DCCHash?                           previousReport           = null)
        {
            ArgumentNullException.ThrowIfNull(usedLanguages);
            ArgumentNullException.ThrowIfNull(mandatoryLanguages);
            ArgumentNullException.ThrowIfNull(performanceLocation);

            UsedLanguages      = [.. usedLanguages];
            MandatoryLanguages = [.. mandatoryLanguages];

            if (UsedLanguages.Count == 0)
                throw new ArgumentException("At least one usedLangCodeISO639_1 is required.", nameof(usedLanguages));

            if (MandatoryLanguages.Count == 0)
                throw new ArgumentException("At least one mandatoryLangCodeISO639_1 is required.", nameof(mandatoryLanguages));

            CountryCode              = countryCode;
            UniqueIdentifier         = DCCEnumFormatting.RequireNotEmpty(uniqueIdentifier, nameof(uniqueIdentifier));
            BeginPerformanceDate     = beginPerformanceDate;
            EndPerformanceDate       = endPerformanceDate;
            PerformanceLocation      = performanceLocation;
            Identifications          = identifications is not null ? [.. identifications] : null;
            ReceiptDate              = receiptDate;
            IssueDate                = issueDate;
            ReportAmendedSubstituted = reportAmendedSubstituted;
            PreviousReport           = previousReport;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(
                elementName,
                new XElement(dcc + "countryCodeISO3166_1", CountryCode.Value),
                UsedLanguages.Select(l => new XElement(dcc + "usedLangCodeISO639_1", l.Value)),
                MandatoryLanguages.Select(l => new XElement(dcc + "mandatoryLangCodeISO639_1", l.Value)),
                new XElement(dcc + "uniqueIdentifier", UniqueIdentifier));

            if (Identifications is { Count: > 0 })
                el.Add(new XElement(dcc + "identifications", Identifications.Select(i => i.ToXml(dcc + "identification"))));

            if (ReceiptDate.HasValue)
                el.Add(new XElement(dcc + "receiptDate", FormatDate(ReceiptDate.Value)));

            el.Add(new XElement(dcc + "beginPerformanceDate", FormatDate(BeginPerformanceDate)));
            el.Add(new XElement(dcc + "endPerformanceDate",   FormatDate(EndPerformanceDate)));
            el.Add(PerformanceLocation.ToXml(dcc + "performanceLocation"));

            if (IssueDate.HasValue)
                el.Add(new XElement(dcc + "issueDate", FormatDate(IssueDate.Value)));

            if (ReportAmendedSubstituted is not null)
                el.Add(ReportAmendedSubstituted.ToXml(dcc + "reportAmendedSubstituted"));

            if (PreviousReport is not null)
                el.Add(PreviousReport.ToXml(dcc + "previousReport"));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCCoreData? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            if (!ISO3166CountryCode.TryParse(element.Element(dcc + "countryCodeISO3166_1")?.Value, out var cc))
                return false;

            var usedLangs = new List<ISO639LanguageCode>();
            foreach (var lEl in element.Elements(dcc + "usedLangCodeISO639_1"))
            {
                if (!ISO639LanguageCode.TryParse(lEl.Value, out var lc))
                    return false;
                usedLangs.Add(lc);
            }

            var mandLangs = new List<ISO639LanguageCode>();
            foreach (var lEl in element.Elements(dcc + "mandatoryLangCodeISO639_1"))
            {
                if (!ISO639LanguageCode.TryParse(lEl.Value, out var lc))
                    return false;
                mandLangs.Add(lc);
            }

            var uid = element.Element(dcc + "uniqueIdentifier")?.Value;
            if (usedLangs.Count == 0 || mandLangs.Count == 0 || String.IsNullOrWhiteSpace(uid) ||
                !TryParseDate(element.Element(dcc + "beginPerformanceDate")?.Value, out var beginDate) ||
                !TryParseDate(element.Element(dcc + "endPerformanceDate")?.Value,   out var endDate)   ||
                !DCCPerformanceLocation.TryParse(element.Element(dcc + "performanceLocation"), out var perfLoc))
            {
                return false;
            }

            List<DCCIdentification>? ids = null;
            if (element.Element(dcc + "identifications") is { } idListEl)
            {
                if (!TryParseIdentificationList(idListEl, out ids))
                    return false;
            }

            DateOnly? receipt = null;
            if (element.Element(dcc + "receiptDate") is { } rEl)
            {
                if (!TryParseDate(rEl.Value, out var d))
                    return false;
                receipt = d;
            }

            DateOnly? issue = null;
            if (element.Element(dcc + "issueDate") is { } iEl)
            {
                if (!TryParseDate(iEl.Value, out var d))
                    return false;
                issue = d;
            }

            DCCReportAmendedSubstituted? amended = null;
            if (element.Element(dcc + "reportAmendedSubstituted") is { } aEl && !DCCReportAmendedSubstituted.TryParse(aEl, out amended))
                return false;

            DCCHash? prev = null;
            if (element.Element(dcc + "previousReport") is { } pEl && !DCCHash.TryParse(pEl, out prev))
                return false;

            result = new DCCCoreData(cc, usedLangs, mandLangs, uid.Trim(), beginDate, endDate, perfLoc, ids, receipt, issue, amended, prev);
            return true;
        }

        internal static String FormatDate(DateOnly date)
            => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        internal static Boolean TryParseDate(String? text, out DateOnly date)
        {
            date = default;
            return !String.IsNullOrWhiteSpace(text) &&
                   DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        internal static Boolean TryParseIdentificationList(XElement listEl, [NotNullWhen(true)] out List<DCCIdentification>? list)
        {
            list    = [];
            var dcc = DCCSchema.Namespace;
            foreach (var iEl in listEl.Elements(dcc + "identification"))
            {
                if (!DCCIdentification.TryParse(iEl, out var id))
                    return false;
                list.Add(id);
            }
            return list.Count > 0;
        }
    }

    /// <summary>
    /// A calibrated device/meter/instrument (<c>dcc:itemType</c>).
    /// </summary>
    public sealed record DCCItem
    {
        /// <summary>Gets the item name.</summary>
        public DCCText Name { get; }

        /// <summary>Gets optional equipment classifications.</summary>
        public IReadOnlyList<DCCEquipmentClass>? EquipmentClasses { get; }

        /// <summary>Gets an optional rich description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets an optional item owner contact.</summary>
        public DCCContact? Owner { get; }

        /// <summary>Gets optional installed software/firmware entries (<c>&lt;dcc:installedSoftwares&gt;</c>).</summary>
        public IReadOnlyList<DCCSoftware>? InstalledSoftwares { get; }

        /// <summary>Gets an optional manufacturer contact.</summary>
        public DCCContactNotStrict? Manufacturer { get; }

        /// <summary>Gets an optional model designation.</summary>
        public String? Model { get; }

        /// <summary>Gets the mandatory identifications (e.g. serial number) of this item.</summary>
        public IReadOnlyList<DCCIdentification> Identifications { get; }

        /// <summary>Gets optional characteristic item quantities (e.g. nominal voltage, rated current, meter constant).</summary>
        public IReadOnlyList<DCCInstrumentQuantity>? ItemQuantities { get; }

        /// <summary>Gets optional recursive sub-items (e.g. DC shunt/measurement capsule inside an EV charger).</summary>
        public DCCItemList? SubItems { get; }

        /// <summary>Gets optional XML reference attributes.</summary>
        public DCCReferenceAttributes? References { get; }

        /// <summary>Creates a validated <see cref="DCCItem"/>.</summary>
        public DCCItem(DCCText                              name,
                       IEnumerable<DCCIdentification>       identifications,
                       IEnumerable<DCCEquipmentClass>?      equipmentClasses   = null,
                       DCCRichContent?                      description        = null,
                       DCCContact?                          owner              = null,
                       IEnumerable<DCCSoftware>?            installedSoftwares = null,
                       DCCContactNotStrict?                 manufacturer       = null,
                       String?                              model              = null,
                       IEnumerable<DCCInstrumentQuantity>?  itemQuantities     = null,
                       DCCItemList?                         subItems           = null,
                       DCCReferenceAttributes?              references         = null)
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(identifications);

            var idArr = identifications.ToArray();
            if (idArr.Length == 0)
                throw new ArgumentException("A calibrated <dcc:item> requires at least one <dcc:identification>.", nameof(identifications));

            Name               = name;
            Identifications    = idArr;
            EquipmentClasses   = equipmentClasses   is not null ? [.. equipmentClasses]   : null;
            Description        = description;
            Owner              = owner;
            InstalledSoftwares = installedSoftwares is not null ? [.. installedSoftwares] : null;
            Manufacturer       = manufacturer;
            Model              = String.IsNullOrWhiteSpace(model) ? null : model.Trim();
            ItemQuantities     = itemQuantities     is not null ? [.. itemQuantities]     : null;
            SubItems           = subItems;
            References         = references;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (EquipmentClasses is { Count: > 0 })
                el.Add(EquipmentClasses.Select(ec => ec.ToXml(dcc + "equipmentClass")));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (Owner is not null)
                el.Add(Owner.ToXml(dcc + "owner"));

            if (InstalledSoftwares is { Count: > 0 })
                el.Add(new XElement(dcc + "installedSoftwares", InstalledSoftwares.Select(s => s.ToXml(dcc + "software"))));

            if (Manufacturer is not null)
                el.Add(Manufacturer.ToXml(dcc + "manufacturer"));

            if (Model is not null)
                el.Add(new XElement(dcc + "model", Model));

            el.Add(new XElement(dcc + "identifications", Identifications.Select(i => i.ToXml(dcc + "identification"))));

            if (ItemQuantities is { Count: > 0 })
                el.Add(new XElement(dcc + "itemQuantities", ItemQuantities.Select(q => q.ToXml(dcc + "itemQuantity"))));

            if (SubItems is not null)
                el.Add(SubItems.ToXml(dcc + "subItems"));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCItem? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            if (!DCCText.TryParse(element.Element(dcc + "name"), out var name) ||
                element.Element(dcc + "identifications") is not { } idListEl   ||
                !DCCCoreData.TryParseIdentificationList(idListEl, out var ids))
            {
                return false;
            }

            var eqClasses = new List<DCCEquipmentClass>();
            foreach (var ecEl in element.Elements(dcc + "equipmentClass"))
            {
                if (!DCCEquipmentClass.TryParse(ecEl, out var ec))
                    return false;
                eqClasses.Add(ec);
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DCCContact? owner = null;
            if (element.Element(dcc + "owner") is { } oEl && !DCCContact.TryParse(oEl, out owner))
                return false;

            List<DCCSoftware>? swList = null;
            if (element.Element(dcc + "installedSoftwares") is { } swListEl)
            {
                swList = [];
                foreach (var sEl in swListEl.Elements(dcc + "software"))
                {
                    if (!DCCSoftware.TryParse(sEl, out var sw))
                        return false;
                    swList.Add(sw);
                }
                if (swList.Count == 0)
                    return false;
            }

            DCCContactNotStrict? mfr = null;
            if (element.Element(dcc + "manufacturer") is { } mEl && !DCCContactNotStrict.TryParse(mEl, out mfr))
                return false;

            List<DCCInstrumentQuantity>? qList = null;
            if (element.Element(dcc + "itemQuantities") is { } qListEl)
            {
                qList = [];
                foreach (var qEl in qListEl.Elements(dcc + "itemQuantity"))
                {
                    if (!DCCInstrumentQuantity.TryParse(qEl, out var iq))
                        return false;
                    qList.Add(iq);
                }
                if (qList.Count == 0)
                    return false;
            }

            DCCItemList? subItems = null;
            if (element.Element(dcc + "subItems") is { } subEl && !DCCItemList.TryParse(subEl, out subItems))
                return false;

            result = new DCCItem(
                name,
                ids,
                eqClasses.Count > 0 ? eqClasses : null,
                desc,
                owner,
                swList,
                mfr,
                element.Element(dcc + "model")?.Value,
                qList,
                subItems,
                DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Collection of calibrated items (<c>dcc:itemListType</c>).
    /// </summary>
    public sealed record DCCItemList
    {
        /// <summary>Gets the non-empty list of calibrated items.</summary>
        public IReadOnlyList<DCCItem> Items { get; }

        /// <summary>Gets an optional system/group name.</summary>
        public DCCText? Name { get; }

        /// <summary>Gets optional system-level equipment classifications.</summary>
        public IReadOnlyList<DCCEquipmentClass>? EquipmentClasses { get; }

        /// <summary>Gets an optional system-level description.</summary>
        public DCCRichContent? Description { get; }

        /// <summary>Gets an optional system-level owner.</summary>
        public DCCContact? Owner { get; }

        /// <summary>Gets an optional system-level manufacturer.</summary>
        public DCCContactNotStrict? Manufacturer { get; }

        /// <summary>Gets optional system-level identifications.</summary>
        public IReadOnlyList<DCCIdentification>? Identifications { get; }

        /// <summary>Gets an optional XML <c>id</c>.</summary>
        public String? Id { get; }

        /// <summary>Gets optional <c>refId</c> references.</summary>
        public IReadOnlyList<String> RefIds { get; }

        /// <summary>Creates a validated <see cref="DCCItemList"/>.</summary>
        public DCCItemList(IEnumerable<DCCItem>            items,
                           DCCText?                        name             = null,
                           IEnumerable<DCCEquipmentClass>? equipmentClasses = null,
                           DCCRichContent?                 description      = null,
                           DCCContact?                     owner            = null,
                           DCCContactNotStrict?            manufacturer     = null,
                           IEnumerable<DCCIdentification>? identifications  = null,
                           String?                         id               = null,
                           IEnumerable<String>?            refIds           = null)
        {
            ArgumentNullException.ThrowIfNull(items);
            var arr = items.ToArray();
            if (arr.Length == 0)
                throw new ArgumentException("A <dcc:items> list must contain at least one <dcc:item>.", nameof(items));

            Items            = arr;
            Name             = name;
            EquipmentClasses = equipmentClasses is not null ? [.. equipmentClasses] : null;
            Description      = description;
            Owner            = owner;
            Manufacturer     = manufacturer;
            Identifications  = identifications  is not null ? [.. identifications]  : null;
            Id               = String.IsNullOrWhiteSpace(id) ? null : id.Trim();
            RefIds           = refIds is not null ? [.. refIds.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim())] : [];
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (EquipmentClasses is { Count: > 0 })
                el.Add(EquipmentClasses.Select(ec => ec.ToXml(dcc + "equipmentClass")));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (Owner is not null)
                el.Add(Owner.ToXml(dcc + "owner"));

            if (Manufacturer is not null)
                el.Add(Manufacturer.ToXml(dcc + "manufacturer"));

            if (Identifications is { Count: > 0 })
                el.Add(new XElement(dcc + "identifications", Identifications.Select(i => i.ToXml(dcc + "identification"))));

            el.Add(Items.Select(i => i.ToXml(dcc + "item")));

            if (!String.IsNullOrWhiteSpace(Id))
                el.SetAttributeValue("id", Id);

            if (RefIds.Count > 0)
                el.SetAttributeValue("refId", DSIXmlFormatting.JoinXmlList(RefIds));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCItemList? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            var eqClasses = new List<DCCEquipmentClass>();
            foreach (var ecEl in element.Elements(dcc + "equipmentClass"))
            {
                if (!DCCEquipmentClass.TryParse(ecEl, out var ec))
                    return false;
                eqClasses.Add(ec);
            }

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            DCCContact? owner = null;
            if (element.Element(dcc + "owner") is { } oEl && !DCCContact.TryParse(oEl, out owner))
                return false;

            DCCContactNotStrict? mfr = null;
            if (element.Element(dcc + "manufacturer") is { } mEl && !DCCContactNotStrict.TryParse(mEl, out mfr))
                return false;

            List<DCCIdentification>? ids = null;
            if (element.Element(dcc + "identifications") is { } idEl && !DCCCoreData.TryParseIdentificationList(idEl, out ids))
                return false;

            var itemEls = element.Elements(dcc + "item").ToArray();
            if (itemEls.Length == 0)
                return false;

            var items = new List<DCCItem>(itemEls.Length);
            foreach (var iEl in itemEls)
            {
                if (!DCCItem.TryParse(iEl, out var item))
                    return false;
                items.Add(item);
            }

            result = new DCCItemList(
                items,
                name,
                eqClasses.Count > 0 ? eqClasses : null,
                desc,
                owner,
                mfr,
                ids,
                element.Attribute("id")?.Value,
                DSIXmlFormatting.SplitXmlList(element.Attribute("refId")?.Value));
            return true;
        }
    }

    /// <summary>
    /// Information about the issuing calibration laboratory (<c>dcc:calibrationLaboratoryType</c>).
    /// </summary>
    public sealed record DCCCalibrationLaboratory(
        DCCContact Contact,
        String?    CalibrationLaboratoryCode = null,
        Boolean?   CryptElectronicSeal       = null,
        Boolean?   CryptElectronicSignature  = null,
        Boolean?   CryptElectronicTimeStamp  = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (!String.IsNullOrWhiteSpace(CalibrationLaboratoryCode))
                el.Add(new XElement(dcc + "calibrationLaboratoryCode", CalibrationLaboratoryCode.Trim()));

            el.Add(Contact.ToXml(dcc + "contact"));

            if (CryptElectronicSeal.HasValue)
                el.Add(new XElement(dcc + "cryptElectronicSeal", CryptElectronicSeal.Value ? "true" : "false"));

            if (CryptElectronicSignature.HasValue)
                el.Add(new XElement(dcc + "cryptElectronicSignature", CryptElectronicSignature.Value ? "true" : "false"));

            if (CryptElectronicTimeStamp.HasValue)
                el.Add(new XElement(dcc + "cryptElectronicTimeStamp", CryptElectronicTimeStamp.Value ? "true" : "false"));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCCalibrationLaboratory? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            if (!DCCContact.TryParse(element.Element(dcc + "contact"), out var contact))
                return false;

            if (!TryReadOptionalBool(element.Element(dcc + "cryptElectronicSeal"),      out var seal) ||
                !TryReadOptionalBool(element.Element(dcc + "cryptElectronicSignature"), out var sig)  ||
                !TryReadOptionalBool(element.Element(dcc + "cryptElectronicTimeStamp"), out var ts))
            {
                return false;
            }

            result = new DCCCalibrationLaboratory(
                contact,
                element.Element(dcc + "calibrationLaboratoryCode")?.Value.Trim(),
                seal,
                sig,
                ts);
            return true;
        }

        internal static Boolean TryReadOptionalBool(XElement? el, out Boolean? value)
        {
            value = null;
            if (el is null)
                return true;

            if (!DCCHash.TryParseXmlBoolean(el.Value, out var parsed))
                return false;

            value = parsed;
            return true;
        }
    }

    /// <summary>
    /// Person responsible for the DCC (<c>dcc:respPersonType</c>).
    /// </summary>
    public sealed record DCCResponsiblePerson(
        DCCContactNotStrict     Person,
        DCCRichContent?         Description              = null,
        String?                 Role                     = null,
        Boolean?                MainSigner               = null,
        Boolean?                CryptElectronicSeal      = null,
        Boolean?                CryptElectronicSignature = null,
        Boolean?                CryptElectronicTimeStamp = null,
        DCCReferenceAttributes? References               = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Person.ToXml(dcc + "person"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (!String.IsNullOrWhiteSpace(Role))
                el.Add(new XElement(dcc + "role", Role.Trim()));

            if (MainSigner.HasValue)
                el.Add(new XElement(dcc + "mainSigner", MainSigner.Value ? "true" : "false"));

            if (CryptElectronicSeal.HasValue)
                el.Add(new XElement(dcc + "cryptElectronicSeal", CryptElectronicSeal.Value ? "true" : "false"));

            if (CryptElectronicSignature.HasValue)
                el.Add(new XElement(dcc + "cryptElectronicSignature", CryptElectronicSignature.Value ? "true" : "false"));

            if (CryptElectronicTimeStamp.HasValue)
                el.Add(new XElement(dcc + "cryptElectronicTimeStamp", CryptElectronicTimeStamp.Value ? "true" : "false"));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCResponsiblePerson? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;
            if (!DCCContactNotStrict.TryParse(element.Element(dcc + "person"), out var person))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            if (!DCCCalibrationLaboratory.TryReadOptionalBool(element.Element(dcc + "mainSigner"),               out var main) ||
                !DCCCalibrationLaboratory.TryReadOptionalBool(element.Element(dcc + "cryptElectronicSeal"),      out var seal) ||
                !DCCCalibrationLaboratory.TryReadOptionalBool(element.Element(dcc + "cryptElectronicSignature"), out var sig)  ||
                !DCCCalibrationLaboratory.TryReadOptionalBool(element.Element(dcc + "cryptElectronicTimeStamp"), out var ts))
            {
                return false;
            }

            result = new DCCResponsiblePerson(
                person,
                desc,
                element.Element(dcc + "role")?.Value.Trim(),
                main,
                seal,
                sig,
                ts,
                DCCReferenceAttributes.ReadFrom(element));
            return true;
        }
    }

    /// <summary>
    /// Statement or conformity/traceability metadata entry (<c>dcc:statementMetaDataType</c>),
    /// used both in <c>&lt;dcc:statements&gt;</c> and in <c>&lt;dcc:measurementMetaData&gt;</c> / <c>&lt;dcc:metaDataList&gt;</c>.
    /// </summary>
    public sealed record DCCStatementMetaData(
        DCCText?                            Name              = null,
        DCCRichContent?                     Description       = null,
        IReadOnlyList<ISO3166CountryCode>?  CountryCodes      = null,
        String?                             Convention        = null,
        Boolean?                            Traceable         = null,
        IReadOnlyList<String>?              Norms             = null,
        IReadOnlyList<String>?              ReferenceTexts    = null,
        IReadOnlyList<Uri>?                 Links             = null,
        DCCRichContent?                     Declaration       = null,
        Boolean?                            Valid             = null,
        IReadOnlyList<Boolean>?             ValidXmlList      = null,
        DateOnly?                           Date              = null,
        String?                             Period            = null,
        DCCContact?                         RespAuthority     = null,
        DCCConformityStatus?                Conformity        = null,
        IReadOnlyList<DCCConformityStatus>? ConformityXmlList = null,
        DCCDataBlock?                       Data              = null,
        String?                             NonSIDefinition   = null,
        String?                             NonSIUnit         = null,
        DCCLocation?                        Location          = null,
        DCCReferenceAttributes?             References        = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName);

            if (Name is not null)
                el.Add(Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (CountryCodes is { Count: > 0 })
                el.Add(CountryCodes.Select(c => new XElement(dcc + "countryCodeISO3166_1", c.Value)));

            if (!String.IsNullOrWhiteSpace(Convention))
                el.Add(new XElement(dcc + "convention", Convention.Trim()));

            if (Traceable.HasValue)
                el.Add(new XElement(dcc + "traceable", Traceable.Value ? "true" : "false"));

            if (Norms is { Count: > 0 })
                el.Add(Norms.Select(n => new XElement(dcc + "norm", n.Trim())));

            if (ReferenceTexts is { Count: > 0 })
                el.Add(ReferenceTexts.Select(r => new XElement(dcc + "reference", r.Trim())));

            if (Links is { Count: > 0 })
                el.Add(Links.Select(l => new XElement(dcc + "link", l.OriginalString)));

            if (Declaration is not null)
                el.Add(Declaration.ToXml(dcc + "declaration"));

            if (Valid.HasValue)
                el.Add(new XElement(dcc + "valid", Valid.Value ? "true" : "false"));
            else if (ValidXmlList is { Count: > 0 })
                el.Add(new XElement(dcc + "validXMLList", DSIXmlFormatting.JoinXmlList(ValidXmlList.Select(b => b ? "true" : "false"))));

            if (Date.HasValue)
                el.Add(new XElement(dcc + "date", DCCCoreData.FormatDate(Date.Value)));

            if (!String.IsNullOrWhiteSpace(Period))
                el.Add(new XElement(dcc + "period", Period.Trim()));

            if (RespAuthority is not null)
                el.Add(RespAuthority.ToXml(dcc + "respAuthority"));

            if (Conformity.HasValue)
                el.Add(new XElement(dcc + "conformity", DCCEnumFormatting.ToXml(Conformity.Value)));
            else if (ConformityXmlList is { Count: > 0 })
                el.Add(new XElement(dcc + "conformityXMLList", DSIXmlFormatting.JoinXmlList(ConformityXmlList.Select(DCCEnumFormatting.ToXml))));

            if (Data is not null)
                el.Add(Data.ToXml(dcc + "data"));

            if (!String.IsNullOrWhiteSpace(NonSIDefinition))
                el.Add(new XElement(dcc + "nonSIDefinition", NonSIDefinition.Trim()));

            if (!String.IsNullOrWhiteSpace(NonSIUnit))
                el.Add(new XElement(dcc + "nonSIUnit", NonSIUnit.Trim()));

            if (Location is not null)
                el.Add(Location.ToXml(dcc + "location"));

            References?.WriteTo(el);
            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCStatementMetaData? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;

            DCCText? name = null;
            if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
                return false;

            DCCRichContent? desc = null;
            if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
                return false;

            var ccs = new List<ISO3166CountryCode>();
            foreach (var cEl in element.Elements(dcc + "countryCodeISO3166_1"))
            {
                if (!ISO3166CountryCode.TryParse(cEl.Value, out var cc))
                    return false;
                ccs.Add(cc);
            }

            if (!DCCCalibrationLaboratory.TryReadOptionalBool(element.Element(dcc + "traceable"), out var traceable) ||
                !DCCCalibrationLaboratory.TryReadOptionalBool(element.Element(dcc + "valid"),     out var valid))
            {
                return false;
            }

            List<Boolean>? validList = null;
            if (element.Element(dcc + "validXMLList") is { } vlEl)
            {
                validList = [];
                foreach (var tok in DSIXmlFormatting.SplitXmlList(vlEl.Value))
                {
                    if (!DCCHash.TryParseXmlBoolean(tok, out var b))
                        return false;
                    validList.Add(b);
                }
            }

            var links = new List<Uri>();
            foreach (var lEl in element.Elements(dcc + "link"))
            {
                if (!Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out var uri))
                    return false;
                links.Add(uri);
            }

            DCCRichContent? decl = null;
            if (element.Element(dcc + "declaration") is { } decEl && !DCCRichContent.TryParse(decEl, out decl))
                return false;

            DateOnly? date = null;
            if (element.Element(dcc + "date") is { } dtEl)
            {
                if (!DCCCoreData.TryParseDate(dtEl.Value, out var d))
                    return false;
                date = d;
            }

            DCCContact? auth = null;
            if (element.Element(dcc + "respAuthority") is { } aEl && !DCCContact.TryParse(aEl, out auth))
                return false;

            DCCConformityStatus? conf = null;
            if (element.Element(dcc + "conformity") is { } cfEl)
            {
                if (!DCCEnumFormatting.TryParseConformityStatus(cfEl.Value, out var parsedConf))
                    return false;
                conf = parsedConf;
            }

            List<DCCConformityStatus>? confList = null;
            if (element.Element(dcc + "conformityXMLList") is { } cflEl)
            {
                confList = [];
                foreach (var tok in DSIXmlFormatting.SplitXmlList(cflEl.Value))
                {
                    if (!DCCEnumFormatting.TryParseConformityStatus(tok, out var parsedConf))
                        return false;
                    confList.Add(parsedConf);
                }
            }

            DCCDataBlock? data = null;
            if (element.Element(dcc + "data") is { } dataEl && !DCCDataBlock.TryParse(dataEl, out data))
                return false;

            DCCLocation? loc = null;
            if (element.Element(dcc + "location") is { } locEl && !DCCLocation.TryParse(locEl, out loc))
                return false;

            var norms = element.Elements(dcc + "norm").Select(e => e.Value.Trim()).Where(s => s.Length > 0).ToArray();
            var refs  = element.Elements(dcc + "reference").Select(e => e.Value.Trim()).Where(s => s.Length > 0).ToArray();

            result = new DCCStatementMetaData(
                name,
                desc,
                ccs.Count > 0 ? ccs : null,
                element.Element(dcc + "convention")?.Value.Trim(),
                traceable,
                norms.Length > 0 ? norms : null,
                refs.Length > 0 ? refs : null,
                links.Count > 0 ? links : null,
                decl,
                valid,
                validList,
                date,
                element.Element(dcc + "period")?.Value.Trim(),
                auth,
                conf,
                confList,
                data,
                element.Element(dcc + "nonSIDefinition")?.Value.Trim(),
                element.Element(dcc + "nonSIUnit")?.Value.Trim(),
                loc,
                DCCReferenceAttributes.ReadFrom(element));
            return true;
        }

        internal static Boolean TryParseList(XElement listEl, String itemLocalName, [NotNullWhen(true)] out List<DCCStatementMetaData>? list)
        {
            list    = [];
            var dcc = DCCSchema.Namespace;
            foreach (var itemEl in listEl.Elements(dcc + itemLocalName))
            {
                if (!TryParse(itemEl, out var item))
                    return false;
                list.Add(item);
            }
            return list.Count > 0;
        }
    }

    /// <summary>
    /// Ring 1 of a PTB Digital Calibration Certificate (<c>dcc:administrativeDataType</c>),
    /// holding all regulated administrative metadata about software, calibrated items, laboratory, responsible persons, customer, and statements.
    /// </summary>
    public sealed record DCCAdministrativeData
    {
        /// <summary>Gets the software used to create/issue the DCC (<c>&lt;dcc:dccSoftware&gt;</c>).</summary>
        public IReadOnlyList<DCCSoftware> DccSoftware { get; }

        /// <summary>Gets optional <c>refType</c> namespace definitions.</summary>
        public IReadOnlyList<DCCRefTypeDefinition>? RefTypeDefinitions { get; }

        /// <summary>Gets the essential core metadata (<c>&lt;dcc:coreData&gt;</c>).</summary>
        public DCCCoreData CoreData { get; }

        /// <summary>Gets the calibrated items (<c>&lt;dcc:items&gt;</c>).</summary>
        public DCCItemList Items { get; }

        /// <summary>Gets the issuing calibration laboratory (<c>&lt;dcc:calibrationLaboratory&gt;</c>).</summary>
        public DCCCalibrationLaboratory CalibrationLaboratory { get; }

        /// <summary>Gets the responsible persons (<c>&lt;dcc:respPersons&gt;</c>).</summary>
        public IReadOnlyList<DCCResponsiblePerson> ResponsiblePersons { get; }

        /// <summary>Gets the customer contact (<c>&lt;dcc:customer&gt;</c>).</summary>
        public DCCContact Customer { get; }

        /// <summary>Gets optional conformity/regulatory statements (<c>&lt;dcc:statements&gt;</c>).</summary>
        public IReadOnlyList<DCCStatementMetaData>? Statements { get; }

        /// <summary>Creates a validated <see cref="DCCAdministrativeData"/>.</summary>
        public DCCAdministrativeData(IEnumerable<DCCSoftware>             dccSoftware,
                                     DCCCoreData                          coreData,
                                     DCCItemList                          items,
                                     DCCCalibrationLaboratory             calibrationLaboratory,
                                     IEnumerable<DCCResponsiblePerson>    responsiblePersons,
                                     DCCContact                           customer,
                                     IEnumerable<DCCRefTypeDefinition>?   refTypeDefinitions = null,
                                     IEnumerable<DCCStatementMetaData>?   statements         = null)
        {
            ArgumentNullException.ThrowIfNull(dccSoftware);
            ArgumentNullException.ThrowIfNull(coreData);
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(calibrationLaboratory);
            ArgumentNullException.ThrowIfNull(responsiblePersons);
            ArgumentNullException.ThrowIfNull(customer);

            var swArr   = dccSoftware.ToArray();
            var respArr = responsiblePersons.ToArray();

            if (swArr.Length == 0)
                throw new ArgumentException("At least one <dcc:software> entry in <dcc:dccSoftware> is required.", nameof(dccSoftware));

            if (respArr.Length == 0)
                throw new ArgumentException("At least one <dcc:respPerson> entry in <dcc:respPersons> is required.", nameof(responsiblePersons));

            DccSoftware           = swArr;
            CoreData              = coreData;
            Items                 = items;
            CalibrationLaboratory = calibrationLaboratory;
            ResponsiblePersons    = respArr;
            Customer              = customer;
            RefTypeDefinitions    = refTypeDefinitions is not null ? [.. refTypeDefinitions] : null;
            Statements            = statements         is not null ? [.. statements]         : null;
        }

        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(
                elementName,
                new XElement(dcc + "dccSoftware", DccSoftware.Select(s => s.ToXml(dcc + "software"))));

            if (RefTypeDefinitions is { Count: > 0 })
                el.Add(new XElement(dcc + "refTypeDefinitions", RefTypeDefinitions.Select(r => r.ToXml(dcc + "refTypeDefinition"))));

            el.Add(CoreData.ToXml(dcc + "coreData"));
            el.Add(Items.ToXml(dcc + "items"));
            el.Add(CalibrationLaboratory.ToXml(dcc + "calibrationLaboratory"));
            el.Add(new XElement(dcc + "respPersons", ResponsiblePersons.Select(p => p.ToXml(dcc + "respPerson"))));
            el.Add(Customer.ToXml(dcc + "customer"));

            if (Statements is { Count: > 0 })
                el.Add(new XElement(dcc + "statements", Statements.Select(s => s.ToXml(dcc + "statement"))));

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCAdministrativeData? result)
        {
            result = null;
            if (element is null)
                return false;

            var dcc = DCCSchema.Namespace;

            if (element.Element(dcc + "dccSoftware") is not { } swListEl)
                return false;

            var swList = new List<DCCSoftware>();
            foreach (var sEl in swListEl.Elements(dcc + "software"))
            {
                if (!DCCSoftware.TryParse(sEl, out var sw))
                    return false;
                swList.Add(sw);
            }

            List<DCCRefTypeDefinition>? refDefs = null;
            if (element.Element(dcc + "refTypeDefinitions") is { } rdListEl)
            {
                refDefs = [];
                foreach (var rEl in rdListEl.Elements(dcc + "refTypeDefinition"))
                {
                    if (!DCCRefTypeDefinition.TryParse(rEl, out var rd))
                        return false;
                    refDefs.Add(rd);
                }
                if (refDefs.Count == 0)
                    return false;
            }

            if (swList.Count == 0 ||
                !DCCCoreData.TryParse(element.Element(dcc + "coreData"), out var coreData)                     ||
                !DCCItemList.TryParse(element.Element(dcc + "items"), out var items)                           ||
                !DCCCalibrationLaboratory.TryParse(element.Element(dcc + "calibrationLaboratory"), out var lab)||
                !DCCContact.TryParse(element.Element(dcc + "customer"), out var customer)                      ||
                element.Element(dcc + "respPersons") is not { } rpListEl)
            {
                return false;
            }

            var respList = new List<DCCResponsiblePerson>();
            foreach (var pEl in rpListEl.Elements(dcc + "respPerson"))
            {
                if (!DCCResponsiblePerson.TryParse(pEl, out var rp))
                    return false;
                respList.Add(rp);
            }
            if (respList.Count == 0)
                return false;

            List<DCCStatementMetaData>? stmts = null;
            if (element.Element(dcc + "statements") is { } stListEl &&
                !DCCStatementMetaData.TryParseList(stListEl, "statement", out stmts))
            {
                return false;
            }

            result = new DCCAdministrativeData(swList, coreData, items, lab, respList, customer, refDefs, stmts);
            return true;
        }
    }

}
