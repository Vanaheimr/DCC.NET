using System.Globalization;
using System.Text;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Projected measurement entry within a <see cref="DCCMetrologyProjection"/>, wire-compatible with
    /// <c>@vanaheimr/dcc</c> (<c>DCC.TS</c>). Recognized SI quantities carry canonical <c>MetrologicalCBOR</c>
    /// text strings in JSON and deterministic IANA CBOR Tag <c>44252</c> (<c>0xACDC</c>) values in binary mCBOR.
    /// </summary>
    public sealed record DCCProjectedQuantity
    {
        /// <summary>Gets the optional XML <c>id</c> of the <c>&lt;dcc:quantity&gt;</c> element.</summary>
        public String? Id { get; }

        /// <summary>Gets the optional localized quantity name.</summary>
        public String? Name { get; }

        /// <summary>Gets the optional <c>refType</c> semantic tokens, or <c>null</c> when absent.</summary>
        public IReadOnlyList<String>? RefType { get; }

        /// <summary>
        /// Gets the D-SI / DCC quantity discriminator (<c>real</c>, <c>realInterval</c>, <c>hybrid</c>,
        /// <c>complex</c>, <c>constant</c>, <c>realListXMLList</c>, <c>complexListXMLList</c>, <c>list</c>,
        /// <c>noQuantity</c>, or <c>charsXMLList</c>).
        /// </summary>
        public String DsiKind { get; }

        /// <summary>
        /// Gets the canonical <c>MetrologicalCBOR</c> reading text for scalar or primary <c>si:hybrid</c> quantities
        /// (encoded as CBOR Tag <c>44252</c> in binary mCBOR).
        /// </summary>
        public String? Reading { get; }

        /// <summary>
        /// Gets the canonical <c>MetrologicalCBOR</c> reading text vector for <c>si:realListXMLList</c> or <c>si:hybrid</c>
        /// representations (each entry encoded as CBOR Tag <c>44252</c> in binary mCBOR).
        /// </summary>
        public IReadOnlyList<String>? Readings { get; }

        /// <summary>Creates a validated <see cref="DCCProjectedQuantity"/>.</summary>
        public DCCProjectedQuantity(String                 dsiKind,
                                    String?                id       = null,
                                    String?                name     = null,
                                    IEnumerable<String>?   refType  = null,
                                    String?                reading  = null,
                                    IEnumerable<String>?   readings = null)
        {
            DsiKind = DCCEnumFormatting.RequireNotEmpty(dsiKind, nameof(dsiKind));
            Id      = String.IsNullOrWhiteSpace(id) ? null : id.Trim();
            Name    = name;

            var rtArr = refType?.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToArray();
            RefType = rtArr is { Length: > 0 } ? rtArr : null;

            Reading = String.IsNullOrWhiteSpace(reading) ? null : reading.Trim();

            var rdArr = readings?.Where(s => !String.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToArray();
            Readings = rdArr is { Length: > 0 } ? rdArr : null;
        }

        /// <summary>
        /// Attempts to parse <see cref="Reading"/> back into a structured <see cref="MetrologicalValue"/>.
        /// </summary>
        public Boolean TryGetReadingValue(out MetrologicalValue value)
        {
            value = default;
            return Reading is not null && MetrologicalValue.TryParse(Reading, out value, out _);
        }

        /// <summary>
        /// Attempts to parse all <see cref="Readings"/> entries into structured <see cref="MetrologicalValue"/> items.
        /// </summary>
        public Boolean TryGetReadingValues(out IReadOnlyList<MetrologicalValue> values)
        {
            values = [];
            if (Readings is null || Readings.Count == 0)
                return false;

            var arr = new MetrologicalValue[Readings.Count];
            for (var i = 0; i < Readings.Count; i++)
            {
                if (!MetrologicalValue.TryParse(Readings[i], out arr[i], out _))
                    return false;
            }

            values = arr;
            return true;
        }

        /// <summary>
        /// Converts this projected quantity into a <see cref="CBORValue"/> map where <see cref="Reading"/>
        /// and <see cref="Readings"/> entries are encoded as CBOR Tag <c>44252</c> (<c>0xACDC</c>).
        /// </summary>
        public CBORValue ToCBOR()
        {
            var entries = new List<KeyValuePair<CBORValue, CBORValue>>(6);

            if (Id is not null)
                entries.Add(new(CBORValue.FromText("id"), CBORValue.FromText(Id)));

            if (Name is not null)
                entries.Add(new(CBORValue.FromText("name"), CBORValue.FromText(Name)));

            if (RefType is { Count: > 0 })
                entries.Add(new(CBORValue.FromText("refType"), CBORValue.FromArray(RefType.Select(CBORValue.FromText))));

            entries.Add(new(CBORValue.FromText("dsiKind"), CBORValue.FromText(DsiKind)));

            if (Reading is not null)
                entries.Add(new(CBORValue.FromText("reading"), MetrologicalValue.Parse(Reading).ToCBOR()));

            if (Readings is { Count: > 0 })
            {
                var taggedReadings = new CBORValue[Readings.Count];
                for (var i = 0; i < Readings.Count; i++)
                    taggedReadings[i] = MetrologicalValue.Parse(Readings[i]).ToCBOR();

                entries.Add(new(CBORValue.FromText("readings"), CBORValue.FromArray(taggedReadings)));
            }

            return CBORValue.FromMap(entries);
        }

        internal static DCCProjectedQuantity FromCBORMap(CBORValue item)
        {
            if (item.Kind != CBORValueKind.Map)
                throw new FormatException($"Expected a CBOR map for DCCProjectedQuantity, but found '{item.Kind}'.");

            var map     = DCCMetrologyProjection.IndexTextMap(item);
            var dsiKind = DCCMetrologyProjection.RequireTextField(map, "dsiKind");
            var id      = DCCMetrologyProjection.OptionalTextField(map, "id");
            var name    = DCCMetrologyProjection.OptionalTextField(map, "name");

            String[]? refTypes = null;
            if (map.TryGetValue("refType", out var rtVal))
            {
                if (rtVal.Kind != CBORValueKind.Array)
                    throw new FormatException("Field 'refType' in DCCProjectedQuantity must be an array of text strings.");

                var arr = rtVal.AsArray();
                refTypes = new String[arr.Count];
                for (var i = 0; i < arr.Count; i++)
                    refTypes[i] = arr[i].AsText();
            }

            String? reading = null;
            if (map.TryGetValue("reading", out var readingVal))
                reading = DecodeReadingText(readingVal, "reading");

            String[]? readings = null;
            if (map.TryGetValue("readings", out var readingsVal))
            {
                if (readingsVal.Kind != CBORValueKind.Array)
                    throw new FormatException("Field 'readings' in DCCProjectedQuantity must be an array.");

                var arr = readingsVal.AsArray();
                readings = new String[arr.Count];
                for (var i = 0; i < arr.Count; i++)
                    readings[i] = DecodeReadingText(arr[i], $"readings[{i}]");
            }

            return new DCCProjectedQuantity(dsiKind, id, name, refTypes, reading, readings);
        }

        private static String DecodeReadingText(CBORValue value, String fieldPath)
        {
            if (value.HasTag(CBORTag.MetrologicalValue))
            {
                if (!MetrologicalValue.TryParse(value, out var mv, out var err))
                    throw new FormatException($"Invalid CBOR Tag 44252 reading at '{fieldPath}': {err}");

                return mv.ToString();
            }

            if (value.Kind == CBORValueKind.TextString)
            {
                var text = value.AsText();
                if (!MetrologicalValue.TryParse(text, out var mv, out var err))
                    throw new FormatException($"Invalid metrological text reading at '{fieldPath}': {err}");

                return mv.ToString();
            }

            throw new FormatException($"Expected CBOR Tag 44252 or canonical metrological text at '{fieldPath}', but found '{value.Kind}'.");
        }
    }

    /// <summary>
    /// Whole-certificate metrological projection of a <see cref="DigitalCalibrationCertificate"/> into JSON and
    /// deterministic RFC 8949 binary CBOR (IANA Tag <c>44252</c> / <c>0xACDC</c>), wire-compatible with
    /// <c>@vanaheimr/dcc</c> (<c>DCC.TS</c>: <c>projectCertificateToJson</c>, <c>encodeCertificateProjectionToMcbor</c>,
    /// and <c>decodeCertificateProjectionFromMcbor</c>).
    /// </summary>
    public sealed record DCCMetrologyProjection
    {
        private static readonly CBORJSONOptions SchemaAwareJsonToCborOptions = new()
        {
            DetectMetrologicalValues = IsProjectedReadingPath
        };

        /// <summary>Gets the DCC <c>schemaVersion</c> string (e.g. <c>3.4.0-rc.4</c>).</summary>
        public String SchemaVersion { get; }

        /// <summary>Gets the globally unique certificate identifier (<c>coreData.uniqueIdentifier</c>).</summary>
        public String UniqueIdentifier { get; }

        /// <summary>Gets the ISO 8601 calibration start date (<c>yyyy-MM-dd</c>).</summary>
        public String BeginPerformanceDate { get; }

        /// <summary>Gets the ISO 8601 calibration end date (<c>yyyy-MM-dd</c>).</summary>
        public String EndPerformanceDate { get; }

        /// <summary>Gets the ordered projected quantities across all measurement results and nested lists.</summary>
        public IReadOnlyList<DCCProjectedQuantity> Quantities { get; }

        /// <summary>Creates a validated <see cref="DCCMetrologyProjection"/>.</summary>
        public DCCMetrologyProjection(String                            schemaVersion,
                                      String                            uniqueIdentifier,
                                      String                            beginPerformanceDate,
                                      String                            endPerformanceDate,
                                      IEnumerable<DCCProjectedQuantity> quantities)
        {
            ArgumentNullException.ThrowIfNull(quantities);

            SchemaVersion        = DCCEnumFormatting.RequireNotEmpty(schemaVersion,        nameof(schemaVersion));
            UniqueIdentifier     = DCCEnumFormatting.RequireNotEmpty(uniqueIdentifier,     nameof(uniqueIdentifier));
            BeginPerformanceDate = DCCEnumFormatting.RequireNotEmpty(beginPerformanceDate, nameof(beginPerformanceDate));
            EndPerformanceDate   = DCCEnumFormatting.RequireNotEmpty(endPerformanceDate,   nameof(endPerformanceDate));
            Quantities           = [.. quantities];
        }

        /// <summary>
        /// Schema-aware RFC 6901 JSON Pointer predicate matching <c>/quantities/&lt;index&gt;/reading</c>
        /// and <c>/quantities/&lt;index&gt;/readings/&lt;index&gt;</c> so prose strings (<c>name</c>,
        /// <c>uniqueIdentifier</c>, <c>id</c>, dates, <c>refType</c>) are never misinterpreted as CBOR Tag <c>44252</c>.
        /// </summary>
        /// <param name="jsonPointerPath">The RFC 6901 JSON Pointer path within the projection document.</param>
        /// <param name="text">The candidate JSON string value.</param>
        public static Boolean IsProjectedReadingPath(String jsonPointerPath, String text)
        {
            _ = text;
            if (String.IsNullOrEmpty(jsonPointerPath) || !jsonPointerPath.StartsWith("/quantities/", StringComparison.Ordinal))
                return false;

            var rest  = jsonPointerPath.AsSpan("/quantities/".Length);
            var slash = rest.IndexOf('/');
            if (slash <= 0 || !IsAsciiDigits(rest[..slash]))
                return false;

            var tail = rest[(slash + 1)..];
            if (tail.SequenceEqual("reading".AsSpan()))
                return true;

            if (tail.StartsWith("readings/".AsSpan(), StringComparison.Ordinal))
                return IsAsciiDigits(tail["readings/".Length..]);

            return false;
        }

        /// <summary>
        /// Projects all measurement quantities of a <see cref="DigitalCalibrationCertificate"/> into a
        /// <see cref="DCCMetrologyProjection"/> using canonical <c>MetrologicalCBOR</c> reading notation.
        /// </summary>
        /// <param name="certificate">The source DCC v3.4.0 certificate.</param>
        /// <param name="language">Optional preferred ISO 639-1 language for localized quantity names.</param>
        /// <param name="allowStandardUncertaintyFallback">
        /// Whether asymmetric <see cref="DSICoverageIntervalMU"/> and <see cref="DSIDependenciesMU"/> project their standard uncertainty <c>u</c> (<c>true</c> by default, matching <c>DCC.TS</c>).
        /// </param>
        public static DCCMetrologyProjection FromCertificate(DigitalCalibrationCertificate certificate,
                                                             ISO639LanguageCode?           language                         = null,
                                                             Boolean                       allowStandardUncertaintyFallback = true)
        {
            ArgumentNullException.ThrowIfNull(certificate);

            var projected = new List<DCCProjectedQuantity>();

            foreach (var qty in certificate.MeasurementResults.EnumerateAllQuantities())
            {
                var dsi     = qty.Value.DSIQuantityValue;
                var dsiKind = ResolveDsiKind(qty.Value);

                String?   reading  = null;
                String[]? readings = null;

                if (dsi is DSIReal real)
                {
                    if (real.TryToMetrologicalValue(out var mv, allowStandardUncertaintyFallback))
                        reading = mv.ToString();
                }
                else if (dsi is DSIConstant constant)
                {
                    if (constant.TryToMetrologicalValue(out var mv))
                        reading = mv.ToString();
                }
                else if (dsi is DSIHybrid hybrid)
                {
                    if (hybrid.TryGetMetrologicalValue(out var primaryMv))
                        reading = primaryMv.ToString();

                    var allHybridReadings = new List<String>();
                    foreach (var rep in hybrid.Representations)
                    {
                        if (rep is DSIReal repReal && repReal.TryToMetrologicalValue(out var rMv, allowStandardUncertaintyFallback))
                            allHybridReadings.Add(rMv.ToString());
                        else if (rep is DSIConstant repConst && repConst.TryToMetrologicalValue(out var cMv))
                            allHybridReadings.Add(cMv.ToString());
                    }

                    if (allHybridReadings.Count > 0)
                        readings = [.. allHybridReadings];
                }
                else if (dsi is DSIRealListXmlList realXmlList)
                {
                    if (realXmlList.TryToMetrologicalValues(out var mvs, allowStandardUncertaintyFallback))
                        readings = mvs.Select(v => v.ToString()).ToArray();
                }

                var name     = qty.Name?.GetPreferredText(language);
                var id       = qty.References?.Id;
                var refTypes = qty.References?.RefTypes;

                projected.Add(new DCCProjectedQuantity(
                    dsiKind:  dsiKind,
                    id:       id,
                    name:     name,
                    refType:  refTypes is { Count: > 0 } ? refTypes : null,
                    reading:  reading,
                    readings: readings));
            }

            var core = certificate.AdministrativeData.CoreData;
            return new DCCMetrologyProjection(
                schemaVersion:        certificate.SchemaVersion,
                uniqueIdentifier:     core.UniqueIdentifier,
                beginPerformanceDate: core.BeginPerformanceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                endPerformanceDate:   core.EndPerformanceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                quantities:           projected);
        }

        /// <summary>
        /// Converts this projection into an immutable <see cref="CBORValue"/> document where every
        /// <c>reading</c> and <c>readings[*]</c> entry is tagged with IANA CBOR Tag <c>44252</c> (<c>0xACDC</c>).
        /// </summary>
        public CBORValue ToCBOR()
            => CBORValue.FromMap(
            [
                new KeyValuePair<CBORValue, CBORValue>(CBORValue.FromText("schemaVersion"),        CBORValue.FromText(SchemaVersion)),
                new KeyValuePair<CBORValue, CBORValue>(CBORValue.FromText("uniqueIdentifier"),     CBORValue.FromText(UniqueIdentifier)),
                new KeyValuePair<CBORValue, CBORValue>(CBORValue.FromText("beginPerformanceDate"), CBORValue.FromText(BeginPerformanceDate)),
                new KeyValuePair<CBORValue, CBORValue>(CBORValue.FromText("endPerformanceDate"),   CBORValue.FromText(EndPerformanceDate)),
                new KeyValuePair<CBORValue, CBORValue>(CBORValue.FromText("quantities"),           CBORValue.FromArray(Quantities.Select(q => q.ToCBOR())))
            ]);

        /// <summary>
        /// Encodes this projection into deterministic RFC 8949 Section 4.2.1 binary mCBOR bytes
        /// (with sorted map keys and CBOR Tag <c>44252</c> measurement readings), wire-compatible with
        /// <c>encodeCertificateProjectionToMcbor</c> in <c>DCC.TS</c>.
        /// </summary>
        public Byte[] ToMcborBytes()
            => ToCBOR().ToByteArray(CBORWriterOptions.Canonical);

        /// <summary>
        /// Serializes this projection into JSON text where every CBOR Tag <c>44252</c> reading appears as a
        /// single canonical <c>MetrologicalCBOR</c> string.
        /// </summary>
        /// <param name="indented">Whether to pretty-print the JSON output.</param>
        public String ToJsonString(Boolean indented = false)
            => CBORJSON.ToJSONText(ToCBOR(), indented ? new CBORJSONOptions { Indent = true } : CBORJSONOptions.Default);

        /// <summary>
        /// Serializes this projection directly into UTF-8 JSON bytes.
        /// </summary>
        /// <param name="indented">Whether to pretty-print the JSON output.</param>
        public Byte[] ToJsonUtf8Bytes(Boolean indented = false)
            => CBORJSON.ToJSONUTF8(ToCBOR(), indented ? new CBORJSONOptions { Indent = true } : CBORJSONOptions.Default);

        /// <summary>
        /// Decodes a <see cref="DCCMetrologyProjection"/> from a <see cref="CBORValue"/> document.
        /// </summary>
        public static DCCMetrologyProjection FromCBOR(CBORValue cbor)
        {
            DCCResourceLimits.Default.CheckTree(cbor);
            if (cbor.Kind != CBORValueKind.Map)
                throw new FormatException($"Expected a top-level CBOR map for DCCMetrologyProjection, but found '{cbor.Kind}'.");

            var map          = IndexTextMap(cbor);
            var schemaVer    = RequireTextField(map, "schemaVersion");
            var uniqueId     = RequireTextField(map, "uniqueIdentifier");
            var beginDate    = RequireTextField(map, "beginPerformanceDate");
            var endDate      = RequireTextField(map, "endPerformanceDate");

            if (!map.TryGetValue("quantities", out var quantitiesVal) || quantitiesVal.Kind != CBORValueKind.Array)
                throw new FormatException("DCCMetrologyProjection requires an array field 'quantities'.");

            var arr        = quantitiesVal.AsArray();
            var quantities = new DCCProjectedQuantity[arr.Count];
            for (var i = 0; i < arr.Count; i++)
                quantities[i] = DCCProjectedQuantity.FromCBORMap(arr[i]);

            return new DCCMetrologyProjection(schemaVer, uniqueId, beginDate, endDate, quantities);
        }

        /// <summary>
        /// Decodes binary mCBOR bytes produced by <see cref="ToMcborBytes"/> (or <c>DCC.TS</c>
        /// <c>encodeCertificateProjectionToMcbor</c>) back into a <see cref="DCCMetrologyProjection"/>.
        /// </summary>
        /// <param name="mcborBytes">The encoded CBOR projection payload.</param>
        /// <param name="requireDeterministic">Whether to enforce strict RFC 8949 deterministic encoding while reading.</param>
        public static DCCMetrologyProjection DecodeFromMcbor(ReadOnlySpan<Byte> mcborBytes,
                                                             Boolean            requireDeterministic = false)
        {
            DCCResourceLimits.Default.CheckCbor(mcborBytes);
            var cbor = CBORValue.Parse(mcborBytes, new CBORReaderOptions
            {
                DuplicateKeyPolicy   = CBORDuplicateKeyPolicy.Error,
                RequireDeterministic = requireDeterministic
            });

            return FromCBOR(cbor);
        }

        /// <summary>
        /// Parses a JSON projection string into a <see cref="DCCMetrologyProjection"/> using schema-aware
        /// CBOR Tag <c>44252</c> reading detection (<see cref="IsProjectedReadingPath"/>).
        /// </summary>
        public static DCCMetrologyProjection ParseJson(String json)
        {
            ArgumentNullException.ThrowIfNull(json);
            return ParseJson(Encoding.UTF8.GetBytes(json));
        }

        /// <summary>
        /// Parses UTF-8 JSON projection bytes into a <see cref="DCCMetrologyProjection"/> using schema-aware
        /// CBOR Tag <c>44252</c> reading detection (<see cref="IsProjectedReadingPath"/>).
        /// </summary>
        public static DCCMetrologyProjection ParseJson(ReadOnlySpan<Byte> utf8Json)
        {
            var cbor = CBORJSON.ToCBOR(utf8Json, SchemaAwareJsonToCborOptions);
            return FromCBOR(cbor);
        }

        internal static Dictionary<String, CBORValue> IndexTextMap(CBORValue mapValue)
        {
            var entries = mapValue.AsMap();
            var dict    = new Dictionary<String, CBORValue>(entries.Count, StringComparer.Ordinal);
            foreach (var (key, val) in entries)
            {
                if (key.Kind != CBORValueKind.TextString)
                    throw new FormatException($"Expected text map keys in DCCMetrologyProjection, but found '{key.Kind}'.");

                var keyText = key.AsText();
                if (!dict.TryAdd(keyText, val))
                    throw new FormatException($"Duplicate map key '{keyText}' in DCCMetrologyProjection.");
            }

            return dict;
        }

        internal static String RequireTextField(Dictionary<String, CBORValue> map, String key)
        {
            if (!map.TryGetValue(key, out var val) || val.Kind != CBORValueKind.TextString)
                throw new FormatException($"Required text field '{key}' is missing or not a text string.");

            return val.AsText();
        }

        internal static String? OptionalTextField(Dictionary<String, CBORValue> map, String key)
        {
            if (!map.TryGetValue(key, out var val) || val.Kind == CBORValueKind.Null)
                return null;

            if (val.Kind != CBORValueKind.TextString)
                throw new FormatException($"Optional field '{key}' must be a text string when present.");

            return val.AsText();
        }

        private static String ResolveDsiKind(DCCQuantityValue value)
        {
            if (value.DSIQuantityValue is { } dsi)
                return dsi.ElementName.LocalName;

            if (value.NoQuantity is not null)
                return "noQuantity";

            if (value.CharsXmlList is not null)
                return "charsXMLList";

            return "unknown";
        }

        private static Boolean IsAsciiDigits(ReadOnlySpan<Char> span)
        {
            if (span.IsEmpty)
                return false;

            foreach (var c in span)
            {
                if (c is < '0' or > '9')
                    return false;
            }

            return true;
        }
    }

}
