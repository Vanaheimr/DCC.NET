using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace cloud.charging.open.protocols.DCC;

/// <summary>
/// Spatial position coordinates (<c>dcc:positionCoordinatesType</c>) expressed via D-SI v2.3.0 <see cref="DSIReal"/> quantities.
/// </summary>
public sealed record DCCPositionCoordinates(
    String                  CoordinateSystem,
    DSIReal                 Coordinate1,
    DSIReal                 Coordinate2,
    DSIReal?                Coordinate3 = null,
    String?                 Reference   = null,
    DCCRichContent?         Declaration = null,
    Uri?                    Link        = null,
    DCCReferenceAttributes? References  = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(
            elementName,
            new XElement(dcc + "positionCoordinateSystem", DCCEnumFormatting.RequireNotEmpty(CoordinateSystem, nameof(CoordinateSystem))));

        if (!String.IsNullOrWhiteSpace(Reference))
            el.Add(new XElement(dcc + "reference", Reference.Trim()));

        if (Declaration is not null)
            el.Add(Declaration.ToXml(dcc + "declaration"));

        // positionCoordinate1..3 have type="si:realQuantityType" (children of <si:real> placed under <dcc:positionCoordinateN>)
        el.Add(new XElement(dcc + "positionCoordinate1", Coordinate1.ToXml().Elements()));
        el.Add(new XElement(dcc + "positionCoordinate2", Coordinate2.ToXml().Elements()));

        if (Coordinate3 is not null)
            el.Add(new XElement(dcc + "positionCoordinate3", Coordinate3.ToXml().Elements()));

        if (Link is not null)
            el.Add(new XElement(dcc + "link", Link.OriginalString));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCPositionCoordinates? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        var sys = element.Element(dcc + "positionCoordinateSystem")?.Value;
        var c1  = element.Element(dcc + "positionCoordinate1");
        var c2  = element.Element(dcc + "positionCoordinate2");
        if (String.IsNullOrWhiteSpace(sys) || c1 is null || c2 is null)
            return false;

        if (!DSIReal.TryParse(new XElement(DSIReal.XmlName, c1.Elements()), out var r1) ||
            !DSIReal.TryParse(new XElement(DSIReal.XmlName, c2.Elements()), out var r2))
        {
            return false;
        }

        DSIReal? r3 = null;
        if (element.Element(dcc + "positionCoordinate3") is { } c3)
        {
            if (!DSIReal.TryParse(new XElement(DSIReal.XmlName, c3.Elements()), out r3))
                return false;
        }

        DCCRichContent? decl = null;
        if (element.Element(dcc + "declaration") is { } dEl && !DCCRichContent.TryParse(dEl, out decl))
            return false;

        Uri? link = null;
        if (element.Element(dcc + "link") is { } lEl && !Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out link))
            return false;

        result = new DCCPositionCoordinates(
            sys.Trim(),
            r1,
            r2,
            r3,
            element.Element(dcc + "reference")?.Value.Trim(),
            decl,
            link,
            DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Postal and/or geospatial address (<c>dcc:locationType</c>).
/// </summary>
public sealed record DCCLocation
{
    /// <summary>Gets an optional city name.</summary>
    public String? City { get; }

    /// <summary>Gets an optional ISO 3166-1 country code.</summary>
    public ISO3166CountryCode? CountryCode { get; }

    /// <summary>Gets an optional postal code.</summary>
    public String? PostCode { get; }

    /// <summary>Gets an optional post office box.</summary>
    public String? PostOfficeBox { get; }

    /// <summary>Gets an optional state / region.</summary>
    public String? State { get; }

    /// <summary>Gets an optional street name.</summary>
    public String? Street { get; }

    /// <summary>Gets an optional street / house number.</summary>
    public String? StreetNo { get; }

    /// <summary>Gets optional additional address details.</summary>
    public DCCRichContent? Further { get; }

    /// <summary>Gets optional geospatial coordinates.</summary>
    public DCCPositionCoordinates? PositionCoordinates { get; }

    /// <summary>Creates a validated <see cref="DCCLocation"/> (at least one component must be provided).</summary>
    public DCCLocation(String?                 city                = null,
                       ISO3166CountryCode?     countryCode         = null,
                       String?                 postCode            = null,
                       String?                 postOfficeBox       = null,
                       String?                 state               = null,
                       String?                 street              = null,
                       String?                 streetNo            = null,
                       DCCRichContent?         further             = null,
                       DCCPositionCoordinates? positionCoordinates = null)
    {
        City                = NullIfWhiteSpace(city);
        CountryCode         = countryCode;
        PostCode            = NullIfWhiteSpace(postCode);
        PostOfficeBox       = NullIfWhiteSpace(postOfficeBox);
        State               = NullIfWhiteSpace(state);
        Street              = NullIfWhiteSpace(street);
        StreetNo            = NullIfWhiteSpace(streetNo);
        Further             = further;
        PositionCoordinates = positionCoordinates;

        if (City is null && !CountryCode.HasValue && PostCode is null && PostOfficeBox is null &&
            State is null && Street is null && StreetNo is null && Further is null && PositionCoordinates is null)
        {
            throw new ArgumentException("A DCCLocation must specify at least one location element.");
        }
    }

    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(elementName);

        if (Street is not null)              el.Add(new XElement(dcc + "street",        Street));
        if (StreetNo is not null)            el.Add(new XElement(dcc + "streetNo",      StreetNo));
        if (PostCode is not null)            el.Add(new XElement(dcc + "postCode",      PostCode));
        if (PostOfficeBox is not null)       el.Add(new XElement(dcc + "postOfficeBox", PostOfficeBox));
        if (City is not null)                el.Add(new XElement(dcc + "city",          City));
        if (State is not null)               el.Add(new XElement(dcc + "state",         State));
        if (CountryCode.HasValue)            el.Add(new XElement(dcc + "countryCode",   CountryCode.Value.Value));
        if (Further is not null)             el.Add(Further.ToXml(dcc + "further"));
        if (PositionCoordinates is not null) el.Add(PositionCoordinates.ToXml(dcc + "positionCoordinates"));

        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCLocation? result)
    {
        result = null;
        if (element is null || !element.Elements().Any())
            return false;

        var dcc = DCCSchema.Namespace;

        ISO3166CountryCode? cc = null;
        if (element.Element(dcc + "countryCode") is { } ccEl)
        {
            if (!ISO3166CountryCode.TryParse(ccEl.Value, out var parsedCc))
                return false;
            cc = parsedCc;
        }

        DCCRichContent? further = null;
        if (element.Element(dcc + "further") is { } fEl && !DCCRichContent.TryParse(fEl, out further))
            return false;

        DCCPositionCoordinates? coords = null;
        if (element.Element(dcc + "positionCoordinates") is { } cEl && !DCCPositionCoordinates.TryParse(cEl, out coords))
            return false;

        try
        {
            result = new DCCLocation(
                city:                element.Element(dcc + "city")?.Value,
                countryCode:         cc,
                postCode:            element.Element(dcc + "postCode")?.Value,
                postOfficeBox:       element.Element(dcc + "postOfficeBox")?.Value,
                state:               element.Element(dcc + "state")?.Value,
                street:              element.Element(dcc + "street")?.Value,
                streetNo:            element.Element(dcc + "streetNo")?.Value,
                further:             further,
                positionCoordinates: coords);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static String? NullIfWhiteSpace(String? value)
        => String.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Strict organization/laboratory/customer contact (<c>dcc:contactType</c>, requiring <see cref="Name"/> and <see cref="Location"/>).
/// </summary>
public sealed record DCCContact(
    DCCText                 Name,
    DCCLocation             Location,
    String?                 EMail           = null,
    String?                 Phone           = null,
    String?                 Fax             = null,
    Uri?                    Link            = null,
    DCCByteData?            DescriptionData = null,
    DCCReferenceAttributes? References      = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

        if (!String.IsNullOrWhiteSpace(EMail)) el.Add(new XElement(dcc + "eMail", EMail.Trim()));
        if (!String.IsNullOrWhiteSpace(Phone)) el.Add(new XElement(dcc + "phone", Phone.Trim()));
        if (!String.IsNullOrWhiteSpace(Fax))   el.Add(new XElement(dcc + "fax",   Fax.Trim()));
        if (Link is not null)                  el.Add(new XElement(dcc + "link",  Link.OriginalString));

        el.Add(Location.ToXml(dcc + "location"));

        if (DescriptionData is not null)
            el.Add(DescriptionData.ToXml(dcc + "descriptionData"));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCContact? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        if (!DCCText.TryParse(element.Element(dcc + "name"), out var name) ||
            !DCCLocation.TryParse(element.Element(dcc + "location"), out var loc))
        {
            return false;
        }

        Uri? link = null;
        if (element.Element(dcc + "link") is { } lEl && !Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out link))
            return false;

        DCCByteData? descData = null;
        if (element.Element(dcc + "descriptionData") is { } dEl && !DCCByteData.TryParse(dEl, out descData))
            return false;

        result = new DCCContact(
            name,
            loc,
            element.Element(dcc + "eMail")?.Value.Trim(),
            element.Element(dcc + "phone")?.Value.Trim(),
            element.Element(dcc + "fax")?.Value.Trim(),
            link,
            descData,
            DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Non-strict contact (<c>dcc:contactNotStrictType</c>, with optional <see cref="Location"/>) used for persons and manufacturers.
/// </summary>
public sealed record DCCContactNotStrict(
    DCCText                 Name,
    DCCLocation?            Location        = null,
    String?                 EMail           = null,
    String?                 Phone           = null,
    String?                 Fax             = null,
    Uri?                    Link            = null,
    DCCByteData?            DescriptionData = null,
    DCCReferenceAttributes? References      = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

        if (!String.IsNullOrWhiteSpace(EMail)) el.Add(new XElement(dcc + "eMail", EMail.Trim()));
        if (!String.IsNullOrWhiteSpace(Phone)) el.Add(new XElement(dcc + "phone", Phone.Trim()));
        if (!String.IsNullOrWhiteSpace(Fax))   el.Add(new XElement(dcc + "fax",   Fax.Trim()));
        if (Link is not null)                  el.Add(new XElement(dcc + "link",  Link.OriginalString));
        if (Location is not null)              el.Add(Location.ToXml(dcc + "location"));
        if (DescriptionData is not null)       el.Add(DescriptionData.ToXml(dcc + "descriptionData"));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCContactNotStrict? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        if (!DCCText.TryParse(element.Element(dcc + "name"), out var name))
            return false;

        DCCLocation? loc = null;
        if (element.Element(dcc + "location") is { } locEl && !DCCLocation.TryParse(locEl, out loc))
            return false;

        Uri? link = null;
        if (element.Element(dcc + "link") is { } lEl && !Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out link))
            return false;

        DCCByteData? descData = null;
        if (element.Element(dcc + "descriptionData") is { } dEl && !DCCByteData.TryParse(dEl, out descData))
            return false;

        result = new DCCContactNotStrict(
            name,
            loc,
            element.Element(dcc + "eMail")?.Value.Trim(),
            element.Element(dcc + "phone")?.Value.Trim(),
            element.Element(dcc + "fax")?.Value.Trim(),
            link,
            descData,
            DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Software entry (<c>dcc:softwareType</c>).
/// </summary>
public sealed record DCCSoftware(
    DCCText                 Name,
    String                  Release,
    DCCSoftwareKind?        Kind        = null,
    DCCRichContent?         Description = null,
    DCCReferenceAttributes? References  = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(
            elementName,
            Name.ToXml(dcc + "name"),
            new XElement(dcc + "release", DCCEnumFormatting.RequireNotEmpty(Release, nameof(Release))));

        if (Kind.HasValue)
            el.Add(new XElement(dcc + "type", DCCEnumFormatting.ToXml(Kind.Value)));

        if (Description is not null)
            el.Add(Description.ToXml(dcc + "description"));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCSoftware? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc     = DCCSchema.Namespace;
        var release = element.Element(dcc + "release")?.Value;
        if (!DCCText.TryParse(element.Element(dcc + "name"), out var name) || String.IsNullOrWhiteSpace(release))
            return false;

        DCCSoftwareKind? kind = null;
        if (element.Element(dcc + "type") is { } tEl)
        {
            if (!DCCEnumFormatting.TryParseSoftwareKind(tEl.Value, out var parsedKind))
                return false;
            kind = parsedKind;
        }

        DCCRichContent? desc = null;
        if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
            return false;

        result = new DCCSoftware(name, release.Trim(), kind, desc, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Additional identification (<c>dcc:identificationType</c>), such as a serial number, order number, or meter ID.
/// </summary>
public sealed record DCCIdentification(
    DCCIdentificationIssuer Issuer,
    String                  Value,
    DCCText?                Name       = null,
    DCCReferenceAttributes? References = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(
            elementName,
            new XElement(dcc + "issuer", DCCEnumFormatting.ToXml(Issuer)),
            new XElement(dcc + "value",  DCCEnumFormatting.RequireNotEmpty(Value, nameof(Value))));

        if (Name is not null)
            el.Add(Name.ToXml(dcc + "name"));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCIdentification? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        var val = element.Element(dcc + "value")?.Value;
        if (!DCCEnumFormatting.TryParseIssuer(element.Element(dcc + "issuer")?.Value, out var issuer) ||
            String.IsNullOrWhiteSpace(val))
        {
            return false;
        }

        DCCText? name = null;
        if (element.Element(dcc + "name") is { } nEl && !DCCText.TryParse(nEl, out name))
            return false;

        result = new DCCIdentification(issuer, val.Trim(), name, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Equipment classification entry (<c>dcc:equipmentClassType</c>).
/// </summary>
public sealed record DCCEquipmentClass(
    String                  Reference,
    String                  ClassId,
    Uri?                    Link       = null,
    DCCReferenceAttributes? References = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(
            elementName,
            new XElement(dcc + "reference", DCCEnumFormatting.RequireNotEmpty(Reference, nameof(Reference))),
            new XElement(dcc + "classID",   DCCEnumFormatting.RequireNotEmpty(ClassId,   nameof(ClassId))));

        if (Link is not null)
            el.Add(new XElement(dcc + "link", Link.OriginalString));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCEquipmentClass? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        var r   = element.Element(dcc + "reference")?.Value;
        var cid = element.Element(dcc + "classID")?.Value;
        if (String.IsNullOrWhiteSpace(r) || String.IsNullOrWhiteSpace(cid))
            return false;

        Uri? link = null;
        if (element.Element(dcc + "link") is { } lEl && !Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out link))
            return false;

        result = new DCCEquipmentClass(r.Trim(), cid.Trim(), link, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Reference information source (<c>dcc:informationSourceType</c>) used by <see cref="DCCMeasurand"/>.
/// </summary>
public sealed record DCCInformationSource(
    String                  Reference,
    String?                 ReferenceId = null,
    Uri?                    Link        = null,
    DCCReferenceAttributes? References  = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(
            elementName,
            new XElement(dcc + "reference", DCCEnumFormatting.RequireNotEmpty(Reference, nameof(Reference))));

        if (!String.IsNullOrWhiteSpace(ReferenceId))
            el.Add(new XElement(dcc + "referenceID", ReferenceId.Trim()));

        if (Link is not null)
            el.Add(new XElement(dcc + "link", Link.OriginalString));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCInformationSource? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        var r   = element.Element(dcc + "reference")?.Value;
        if (String.IsNullOrWhiteSpace(r))
            return false;

        Uri? link = null;
        if (element.Element(dcc + "link") is { } lEl && !Uri.TryCreate(lEl.Value.Trim(), UriKind.RelativeOrAbsolute, out link))
            return false;

        result = new DCCInformationSource(r.Trim(), element.Element(dcc + "referenceID")?.Value.Trim(), link, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Measurand sub-component specification (<c>dcc:measurandSpecificationType</c>).
/// </summary>
public sealed record DCCMeasurandSpecification(
    DCCText                                    Name,
    DCCRichContent?                            Description        = null,
    IReadOnlyList<DCCInformationSource>?       InformationSources = null,
    DCCReferenceAttributes?                    References         = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

        if (Description is not null)
            el.Add(Description.ToXml(dcc + "description"));

        if (InformationSources is { Count: > 0 })
            el.Add(new XElement(dcc + "informationSources", InformationSources.Select(s => s.ToXml(dcc + "informationSource"))));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCMeasurandSpecification? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        if (!DCCText.TryParse(element.Element(dcc + "name"), out var name))
            return false;

        DCCRichContent? desc = null;
        if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
            return false;

        List<DCCInformationSource>? sources = null;
        if (element.Element(dcc + "informationSources") is { } sListEl)
        {
            sources = [];
            foreach (var sEl in sListEl.Elements(dcc + "informationSource"))
            {
                if (!DCCInformationSource.TryParse(sEl, out var src))
                    return false;
                sources.Add(src);
            }
            if (sources.Count == 0)
                return false;
        }

        result = new DCCMeasurandSpecification(name, desc, sources, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Measurand specification (<c>dcc:measurandType</c>) describing what physical quantity/property is calibrated.
/// </summary>
public sealed record DCCMeasurand(
    DCCText                                        Name,
    DCCRichContent?                                Description             = null,
    IReadOnlyList<DCCInformationSource>?           InformationSources      = null,
    IReadOnlyList<DCCMeasurandSpecification>?      MeasurandSpecifications = null,
    DCCReferenceAttributes?                        References              = null)
{
    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

        if (Description is not null)
            el.Add(Description.ToXml(dcc + "description"));

        if (InformationSources is { Count: > 0 })
            el.Add(new XElement(dcc + "informationSources", InformationSources.Select(s => s.ToXml(dcc + "informationSource"))));

        if (MeasurandSpecifications is { Count: > 0 })
            el.Add(new XElement(dcc + "measurandSpecifications", MeasurandSpecifications.Select(s => s.ToXml(dcc + "measurandSpecification"))));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCMeasurand? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc = DCCSchema.Namespace;
        if (!DCCText.TryParse(element.Element(dcc + "name"), out var name))
            return false;

        DCCRichContent? desc = null;
        if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
            return false;

        List<DCCInformationSource>? sources = null;
        if (element.Element(dcc + "informationSources") is { } sListEl)
        {
            sources = [];
            foreach (var sEl in sListEl.Elements(dcc + "informationSource"))
            {
                if (!DCCInformationSource.TryParse(sEl, out var src))
                    return false;
                sources.Add(src);
            }
            if (sources.Count == 0)
                return false;
        }

        List<DCCMeasurandSpecification>? specs = null;
        if (element.Element(dcc + "measurandSpecifications") is { } msListEl)
        {
            specs = [];
            foreach (var msEl in msListEl.Elements(dcc + "measurandSpecification"))
            {
                if (!DCCMeasurandSpecification.TryParse(msEl, out var ms))
                    return false;
                specs.Add(ms);
            }
            if (specs.Count == 0)
                return false;
        }

        result = new DCCMeasurand(name, desc, sources, specs, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }
}

/// <summary>
/// Cryptographic hash reference to another report or calibration certificate (<c>dcc:hashType</c>),
/// used for <c>previousReport</c>, <c>measuringEquipment.certificate</c>, and <c>influenceCondition.certificate</c>.
/// </summary>
public sealed record DCCHash(
    DCCText                 Referral,
    String                  ReferralId,
    String                  Procedure,
    String                  Value,
    DCCRichContent?         Description     = null,
    Boolean?                InValidityRange = null,
    Boolean?                Traceable       = null,
    DCCHash?                LinkedReport    = null,
    DCCReferenceAttributes? References      = null)
{
    /// <summary>Standard SHA-256 procedure identifier.</summary>
    public const String Sha256Procedure = "SHA-256";

    /// <summary>Standard SHA-512 procedure identifier.</summary>
    public const String Sha512Procedure = "SHA-512";

    /// <summary>
    /// Computes a lowercase hexadecimal SHA-256 <see cref="DCCHash"/> over <paramref name="documentBytes"/>.
    /// </summary>
    public static DCCHash ComputeSha256(ReadOnlySpan<Byte>      documentBytes,
                                        DCCText                 referral,
                                        String                  referralId,
                                        DCCRichContent?         description     = null,
                                        Boolean?                inValidityRange = null,
                                        Boolean?                traceable       = null,
                                        DCCHash?                linkedReport    = null,
                                        DCCReferenceAttributes? references      = null)
    {
        var digestHex = Convert.ToHexStringLower(SHA256.HashData(documentBytes));
        return new DCCHash(referral, referralId, Sha256Procedure, digestHex, description, inValidityRange, traceable, linkedReport, references);
    }

    /// <summary>
    /// Computes a lowercase hexadecimal SHA-256 <see cref="DCCHash"/> over the UTF-8 representation of an XML document.
    /// </summary>
    public static DCCHash ComputeSha256(XDocument               referencedDocument,
                                        DCCText                 referral,
                                        String                  referralId,
                                        Boolean?                inValidityRange = null,
                                        Boolean?                traceable       = null)
    {
        ArgumentNullException.ThrowIfNull(referencedDocument);
        var bytes = Encoding.UTF8.GetBytes(referencedDocument.ToString(SaveOptions.DisableFormatting));
        return ComputeSha256(bytes, referral, referralId, inValidityRange: inValidityRange, traceable: traceable);
    }

    /// <summary>
    /// Verifies <paramref name="documentBytes"/> against this hash (<c>SHA-256</c> or <c>SHA-512</c>, supporting hex or Base64 <see cref="Value"/>).
    /// </summary>
    public Boolean Verify(ReadOnlySpan<Byte> documentBytes)
    {
        var normProc = Procedure.Trim().ToUpperInvariant().Replace("-", "", StringComparison.Ordinal);
        Byte[] actualHash = normProc switch
        {
            "SHA256" => SHA256.HashData(documentBytes),
            "SHA512" => SHA512.HashData(documentBytes),
            _        => []
        };

        if (actualHash.Length == 0)
            return false;

        var expectedHex = Convert.ToHexStringLower(actualHash);
        if (String.Equals(Value.Trim(), expectedHex, StringComparison.OrdinalIgnoreCase))
            return true;

        var expectedB64 = Convert.ToBase64String(actualHash);
        return String.Equals(Value.Trim(), expectedB64, StringComparison.Ordinal);
    }

    internal XElement ToXml(XName elementName)
    {
        var dcc = DCCSchema.Namespace;
        var el  = new XElement(
            elementName,
            Referral.ToXml(dcc + "referral"),
            new XElement(dcc + "referralID", DCCEnumFormatting.RequireNotEmpty(ReferralId, nameof(ReferralId))),
            new XElement(dcc + "procedure",  DCCEnumFormatting.RequireNotEmpty(Procedure,  nameof(Procedure))),
            new XElement(dcc + "value",      DCCEnumFormatting.RequireNotEmpty(Value,      nameof(Value))));

        if (Description is not null)
            el.Add(Description.ToXml(dcc + "description"));

        if (InValidityRange.HasValue)
            el.Add(new XElement(dcc + "inValidityRange", InValidityRange.Value ? "true" : "false"));

        if (Traceable.HasValue)
            el.Add(new XElement(dcc + "traceable", Traceable.Value ? "true" : "false"));

        if (LinkedReport is not null)
            el.Add(LinkedReport.ToXml(dcc + "linkedReport"));

        References?.WriteTo(el);
        return el;
    }

    internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCHash? result)
    {
        result = null;
        if (element is null)
            return false;

        var dcc  = DCCSchema.Namespace;
        var rId  = element.Element(dcc + "referralID")?.Value;
        var proc = element.Element(dcc + "procedure")?.Value;
        var val  = element.Element(dcc + "value")?.Value;

        if (!DCCText.TryParse(element.Element(dcc + "referral"), out var referral) ||
            String.IsNullOrWhiteSpace(rId) || String.IsNullOrWhiteSpace(proc) || String.IsNullOrWhiteSpace(val))
        {
            return false;
        }

        DCCRichContent? desc = null;
        if (element.Element(dcc + "description") is { } dEl && !DCCRichContent.TryParse(dEl, out desc))
            return false;

        Boolean? inVal = null;
        if (element.Element(dcc + "inValidityRange") is { } ivEl)
        {
            if (!TryParseXmlBoolean(ivEl.Value, out var b))
                return false;
            inVal = b;
        }

        Boolean? trace = null;
        if (element.Element(dcc + "traceable") is { } trEl)
        {
            if (!TryParseXmlBoolean(trEl.Value, out var b))
                return false;
            trace = b;
        }

        DCCHash? linked = null;
        if (element.Element(dcc + "linkedReport") is { } lrEl && !TryParse(lrEl, out linked))
            return false;

        result = new DCCHash(referral, rId.Trim(), proc.Trim(), val.Trim(), desc, inVal, trace, linked, DCCReferenceAttributes.ReadFrom(element));
        return true;
    }

    internal static Boolean TryParseXmlBoolean(String? text, out Boolean value)
    {
        switch (text?.Trim())
        {
            case "true" or "1":  value = true;  return true;
            case "false" or "0": value = false; return true;
            default:             value = false; return false;
        }
    }
}
