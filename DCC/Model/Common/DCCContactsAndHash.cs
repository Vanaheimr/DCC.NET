using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC
{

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
    /// Discriminator for a single choice entry inside <c>dcc:locationType</c>.
    /// </summary>
    public enum DCCLocationFieldKind : Byte
    {
        /// <summary><c>&lt;dcc:city&gt;</c></summary>
        City,
        /// <summary><c>&lt;dcc:countryCode&gt;</c></summary>
        CountryCode,
        /// <summary><c>&lt;dcc:postCode&gt;</c></summary>
        PostCode,
        /// <summary><c>&lt;dcc:postOfficeBox&gt;</c></summary>
        PostOfficeBox,
        /// <summary><c>&lt;dcc:state&gt;</c></summary>
        State,
        /// <summary><c>&lt;dcc:street&gt;</c></summary>
        Street,
        /// <summary><c>&lt;dcc:streetNo&gt;</c></summary>
        StreetNo,
        /// <summary><c>&lt;dcc:further&gt;</c></summary>
        Further,
        /// <summary><c>&lt;dcc:positionCoordinates&gt;</c></summary>
        PositionCoordinates
    }

    /// <summary>
    /// A single ordered choice element inside <see cref="DCCLocation"/> (<c>dcc:locationType</c>).
    /// </summary>
    public sealed record DCCLocationField
    {
        /// <summary>Gets the element kind.</summary>
        public DCCLocationFieldKind Kind { get; }

        /// <summary>Gets the string payload for text-based fields (<c>city</c>, <c>postCode</c>, <c>postOfficeBox</c>, <c>state</c>, <c>street</c>, <c>streetNo</c>).</summary>
        public String? TextValue { get; }

        /// <summary>Gets the ISO 3166-1 country code when <see cref="Kind"/> is <see cref="DCCLocationFieldKind.CountryCode"/>.</summary>
        public ISO3166CountryCode? CountryCode { get; }

        /// <summary>Gets the rich content payload when <see cref="Kind"/> is <see cref="DCCLocationFieldKind.Further"/>.</summary>
        public DCCRichContent? Further { get; }

        /// <summary>Gets the geospatial coordinates when <see cref="Kind"/> is <see cref="DCCLocationFieldKind.PositionCoordinates"/>.</summary>
        public DCCPositionCoordinates? PositionCoordinates { get; }

        private DCCLocationField(DCCLocationFieldKind    kind,
                                 String?                 textValue           = null,
                                 ISO3166CountryCode?     countryCode         = null,
                                 DCCRichContent?         further             = null,
                                 DCCPositionCoordinates? positionCoordinates = null)
        {
            Kind                = kind;
            TextValue           = textValue;
            CountryCode         = countryCode;
            Further             = further;
            PositionCoordinates = positionCoordinates;
        }

        /// <summary>Creates a <c>&lt;dcc:city&gt;</c> location field.</summary>
        public static DCCLocationField FromCity(String city)
            => new(DCCLocationFieldKind.City, textValue: RequireText(city, nameof(city)));

        /// <summary>Creates a <c>&lt;dcc:countryCode&gt;</c> location field.</summary>
        public static DCCLocationField FromCountryCode(ISO3166CountryCode countryCode)
            => new(DCCLocationFieldKind.CountryCode, countryCode: countryCode);

        /// <summary>Creates a <c>&lt;dcc:postCode&gt;</c> location field.</summary>
        public static DCCLocationField FromPostCode(String postCode)
            => new(DCCLocationFieldKind.PostCode, textValue: RequireText(postCode, nameof(postCode)));

        /// <summary>Creates a <c>&lt;dcc:postOfficeBox&gt;</c> location field.</summary>
        public static DCCLocationField FromPostOfficeBox(String postOfficeBox)
            => new(DCCLocationFieldKind.PostOfficeBox, textValue: RequireText(postOfficeBox, nameof(postOfficeBox)));

        /// <summary>Creates a <c>&lt;dcc:state&gt;</c> location field.</summary>
        public static DCCLocationField FromState(String state)
            => new(DCCLocationFieldKind.State, textValue: RequireText(state, nameof(state)));

        /// <summary>Creates a <c>&lt;dcc:street&gt;</c> location field.</summary>
        public static DCCLocationField FromStreet(String street)
            => new(DCCLocationFieldKind.Street, textValue: RequireText(street, nameof(street)));

        /// <summary>Creates a <c>&lt;dcc:streetNo&gt;</c> location field.</summary>
        public static DCCLocationField FromStreetNo(String streetNo)
            => new(DCCLocationFieldKind.StreetNo, textValue: RequireText(streetNo, nameof(streetNo)));

        /// <summary>Creates a <c>&lt;dcc:further&gt;</c> location field.</summary>
        public static DCCLocationField FromFurther(DCCRichContent further)
        {
            ArgumentNullException.ThrowIfNull(further);
            return new(DCCLocationFieldKind.Further, further: further);
        }

        /// <summary>Creates a <c>&lt;dcc:positionCoordinates&gt;</c> location field.</summary>
        public static DCCLocationField FromPositionCoordinates(DCCPositionCoordinates positionCoordinates)
        {
            ArgumentNullException.ThrowIfNull(positionCoordinates);
            return new(DCCLocationFieldKind.PositionCoordinates, positionCoordinates: positionCoordinates);
        }

        internal XElement ToXml()
        {
            var dcc = DCCSchema.Namespace;
            return Kind switch
            {
                DCCLocationFieldKind.City                => new XElement(dcc + "city",          TextValue!),
                DCCLocationFieldKind.CountryCode         => new XElement(dcc + "countryCode",   CountryCode!.Value.Value),
                DCCLocationFieldKind.PostCode            => new XElement(dcc + "postCode",      TextValue!),
                DCCLocationFieldKind.PostOfficeBox       => new XElement(dcc + "postOfficeBox", TextValue!),
                DCCLocationFieldKind.State               => new XElement(dcc + "state",         TextValue!),
                DCCLocationFieldKind.Street              => new XElement(dcc + "street",        TextValue!),
                DCCLocationFieldKind.StreetNo            => new XElement(dcc + "streetNo",      TextValue!),
                DCCLocationFieldKind.Further             => Further!.ToXml(dcc + "further"),
                DCCLocationFieldKind.PositionCoordinates => PositionCoordinates!.ToXml(dcc + "positionCoordinates"),
                _ => throw new InvalidOperationException($"Unsupported location field kind '{Kind}'.")
            };
        }

        internal static Boolean TryParse(XElement element, [NotNullWhen(true)] out DCCLocationField? result)
        {
            result = null;
            if (element.Name.Namespace != DCCSchema.Namespace)
                return false;

            switch (element.Name.LocalName)
            {
                case "city":
                    if (String.IsNullOrWhiteSpace(element.Value)) return false;
                    result = FromCity(element.Value);
                    return true;

                case "countryCode":
                    if (!ISO3166CountryCode.TryParse(element.Value, out var cc)) return false;
                    result = FromCountryCode(cc);
                    return true;

                case "postCode":
                    if (String.IsNullOrWhiteSpace(element.Value)) return false;
                    result = FromPostCode(element.Value);
                    return true;

                case "postOfficeBox":
                    if (String.IsNullOrWhiteSpace(element.Value)) return false;
                    result = FromPostOfficeBox(element.Value);
                    return true;

                case "state":
                    if (String.IsNullOrWhiteSpace(element.Value)) return false;
                    result = FromState(element.Value);
                    return true;

                case "street":
                    if (String.IsNullOrWhiteSpace(element.Value)) return false;
                    result = FromStreet(element.Value);
                    return true;

                case "streetNo":
                    if (String.IsNullOrWhiteSpace(element.Value)) return false;
                    result = FromStreetNo(element.Value);
                    return true;

                case "further":
                    if (!DCCRichContent.TryParse(element, out var further)) return false;
                    result = FromFurther(further);
                    return true;

                case "positionCoordinates":
                    if (!DCCPositionCoordinates.TryParse(element, out var coords)) return false;
                    result = FromPositionCoordinates(coords);
                    return true;

                default:
                    return false;
            }
        }

        private static String RequireText(String value, String paramName)
        {
            if (String.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Location field value must not be empty.", paramName);
            return value.Trim();
        }
    }

    /// <summary>
    /// Postal and/or geospatial address (<c>dcc:locationType</c>).
    /// </summary>
    public sealed record DCCLocation
    {
        /// <summary>Gets the ordered sequence of choice fields as permitted by PTB <c>dcc:locationType</c> (<c>xs:choice maxOccurs="unbounded"</c>).</summary>
        public IReadOnlyList<DCCLocationField> Fields { get; }

        /// <summary>Gets the first optional city name.</summary>
        public String? City
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.City)?.TextValue;

        /// <summary>Gets the first optional ISO 3166-1 country code.</summary>
        public ISO3166CountryCode? CountryCode
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.CountryCode)?.CountryCode;

        /// <summary>Gets the first optional postal code.</summary>
        public String? PostCode
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.PostCode)?.TextValue;

        /// <summary>Gets the first optional post office box.</summary>
        public String? PostOfficeBox
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.PostOfficeBox)?.TextValue;

        /// <summary>Gets the first optional state / region.</summary>
        public String? State
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.State)?.TextValue;

        /// <summary>Gets the first optional street name.</summary>
        public String? Street
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.Street)?.TextValue;

        /// <summary>Gets the first optional street / house number.</summary>
        public String? StreetNo
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.StreetNo)?.TextValue;

        /// <summary>Gets the first optional additional address details.</summary>
        public DCCRichContent? Further
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.Further)?.Further;

        /// <summary>Gets the first optional geospatial coordinates.</summary>
        public DCCPositionCoordinates? PositionCoordinates
            => Fields.FirstOrDefault(f => f.Kind == DCCLocationFieldKind.PositionCoordinates)?.PositionCoordinates;

        /// <summary>Creates a validated <see cref="DCCLocation"/> from an ordered sequence of choice fields (at least one field must be provided).</summary>
        public DCCLocation(IEnumerable<DCCLocationField> fields)
        {
            ArgumentNullException.ThrowIfNull(fields);

            var list = fields.ToArray();
            if (list.Length == 0)
                throw new ArgumentException("A DCCLocation must specify at least one location element.", nameof(fields));

            if (list.Any(f => f is null))
                throw new ArgumentException("Location fields must not contain null entries.", nameof(fields));

            Fields = list;
        }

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
            var list = new List<DCCLocationField>();

            if (NullIfWhiteSpace(street)        is { } s)  list.Add(DCCLocationField.FromStreet(s));
            if (NullIfWhiteSpace(streetNo)      is { } sn) list.Add(DCCLocationField.FromStreetNo(sn));
            if (NullIfWhiteSpace(postCode)      is { } pc) list.Add(DCCLocationField.FromPostCode(pc));
            if (NullIfWhiteSpace(postOfficeBox) is { } pb) list.Add(DCCLocationField.FromPostOfficeBox(pb));
            if (NullIfWhiteSpace(city)          is { } c)  list.Add(DCCLocationField.FromCity(c));
            if (NullIfWhiteSpace(state)         is { } st) list.Add(DCCLocationField.FromState(st));
            if (countryCode.HasValue)                      list.Add(DCCLocationField.FromCountryCode(countryCode.Value));
            if (further is not null)                       list.Add(DCCLocationField.FromFurther(further));
            if (positionCoordinates is not null)           list.Add(DCCLocationField.FromPositionCoordinates(positionCoordinates));

            if (list.Count == 0)
                throw new ArgumentException("A DCCLocation must specify at least one location element.");

            Fields = list.ToArray();
        }

        /// <inheritdoc />
        public Boolean Equals(DCCLocation? other)
            => other is not null && Fields.SequenceEqual(other.Fields);

        /// <inheritdoc />
        public override Int32 GetHashCode()
        {
            var hash = new HashCode();
            foreach (var field in Fields)
                hash.Add(field);
            return hash.ToHashCode();
        }

        internal XElement ToXml(XName elementName)
        {
            var el = new XElement(elementName);
            foreach (var field in Fields)
                el.Add(field.ToXml());

            return el;
        }

        internal static Boolean TryParse(XElement? element, [NotNullWhen(true)] out DCCLocation? result)
        {
            result = null;
            if (element is null || !element.Elements().Any())
                return false;

            var fields = new List<DCCLocationField>();
            foreach (var child in element.Elements())
            {
                if (!DCCLocationField.TryParse(child, out var field))
                    return false;
                fields.Add(field);
            }

            if (fields.Count == 0)
                return false;

            result = new DCCLocation(fields);
            return true;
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
        DCCRichContent?                            Description                  = null,
        IReadOnlyList<DCCInformationSource>?       InformationSources           = null,
        DCCReferenceAttributes?                    References                   = null,
        DCCReferenceAttributes?                    InformationSourcesReferences = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (InformationSources is { Count: > 0 })
            {
                var srcListEl = new XElement(dcc + "informationSources", InformationSources.Select(s => s.ToXml(dcc + "informationSource")));
                InformationSourcesReferences?.WriteTo(srcListEl);
                el.Add(srcListEl);
            }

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

            List<DCCInformationSource>? sources     = null;
            DCCReferenceAttributes?     sourcesRefs = null;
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

                sourcesRefs = DCCReferenceAttributes.ReadFrom(sListEl);
            }

            result = new DCCMeasurandSpecification(name, desc, sources, DCCReferenceAttributes.ReadFrom(element), sourcesRefs);
            return true;
        }
    }

    /// <summary>
    /// Measurand specification (<c>dcc:measurandType</c>) describing what physical quantity/property is calibrated.
    /// </summary>
    public sealed record DCCMeasurand(
        DCCText                                        Name,
        DCCRichContent?                                Description                       = null,
        IReadOnlyList<DCCInformationSource>?           InformationSources                = null,
        IReadOnlyList<DCCMeasurandSpecification>?      MeasurandSpecifications           = null,
        DCCReferenceAttributes?                        References                        = null,
        DCCReferenceAttributes?                        InformationSourcesReferences      = null,
        DCCReferenceAttributes?                        MeasurandSpecificationsReferences = null)
    {
        internal XElement ToXml(XName elementName)
        {
            var dcc = DCCSchema.Namespace;
            var el  = new XElement(elementName, Name.ToXml(dcc + "name"));

            if (Description is not null)
                el.Add(Description.ToXml(dcc + "description"));

            if (InformationSources is { Count: > 0 })
            {
                var srcListEl = new XElement(dcc + "informationSources", InformationSources.Select(s => s.ToXml(dcc + "informationSource")));
                InformationSourcesReferences?.WriteTo(srcListEl);
                el.Add(srcListEl);
            }

            if (MeasurandSpecifications is { Count: > 0 })
            {
                var msListEl = new XElement(dcc + "measurandSpecifications", MeasurandSpecifications.Select(s => s.ToXml(dcc + "measurandSpecification")));
                MeasurandSpecificationsReferences?.WriteTo(msListEl);
                el.Add(msListEl);
            }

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

            List<DCCInformationSource>? sources     = null;
            DCCReferenceAttributes?     sourcesRefs = null;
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

                sourcesRefs = DCCReferenceAttributes.ReadFrom(sListEl);
            }

            List<DCCMeasurandSpecification>? specs     = null;
            DCCReferenceAttributes?          specsRefs = null;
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

                specsRefs = DCCReferenceAttributes.ReadFrom(msListEl);
            }

            result = new DCCMeasurand(name, desc, sources, specs, DCCReferenceAttributes.ReadFrom(element), sourcesRefs, specsRefs);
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

}
