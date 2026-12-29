using System.Buffers.Binary;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>A document or calculation exceeded a resource budget. Code is stable across DCC.NET and DCC.TS.</summary>
    public sealed class DCCLimitException : FormatException
    {
        /// <summary>Machine-readable resource category.</summary>
        public String Code { get; }

        internal DCCLimitException(String category, String resource)
            : base($"ERR_{category}_LIMIT_EXCEEDED: {resource}")
            => Code = $"ERR_{category}_LIMIT_EXCEEDED";
    }

    /// <summary>Inclusive, per-operation limits. Overrides may tighten the built-in ceilings.</summary>
    public sealed record DCCResourceLimits
    {
        /// <summary>Default offline document budgets.</summary>
        public static DCCResourceLimits Default { get; } = new();

        /// <summary>UTF-16 code units in an XML source.</summary>
        public Int32 MaxInputLength { get; init; } = 16 * 1024 * 1024;
        /// <summary>XML element depth with the root at one.</summary>
        public Int32 MaxXmlDepth { get; init; } = 128;
        /// <summary>Total XML elements.</summary>
        public Int32 MaxElements { get; init; } = 250_000;
        /// <summary>Attributes per element, including namespace declarations.</summary>
        public Int32 MaxAttributesPerElement { get; init; } = 128;
        /// <summary>Encoded input bytes, including any COSE envelope.</summary>
        public Int32 MaxInputBytes { get; init; } = 32 * 1024 * 1024;
        /// <summary>CBOR depth including tags. The outer item starts at zero.</summary>
        public Int32 MaxCborDepth { get; init; } = 64;
        /// <summary>Total CBOR items per object, including tags, keys and values.</summary>
        public Int32 MaxItems { get; init; } = 1_000_000;
        /// <summary>Encoded bytes per byte or text string.</summary>
        public Int32 MaxStringBytes { get; init; } = 16 * 1024 * 1024;
        /// <summary>Items per CBOR array.</summary>
        public Int32 MaxArrayItems { get; init; } = 1_000_000;
        /// <summary>Pairs per CBOR map.</summary>
        public Int32 MaxMapPairs { get; init; } = 1_000_000;
        /// <summary>Signatures per document or embedded signature list.</summary>
        public Int32 MaxSignatures { get; init; } = 32;
        /// <summary>Trusted-key verification attempts across all signers.</summary>
        public Int32 MaxKeyAttempts { get; init; } = 256;

        internal void Signatures(Int32 count)
        {
            if (count > MaxSignatures || MaxSignatures > Default.MaxSignatures)
                throw new DCCLimitException("SIGNATURE", "signature count");
        }

        internal static void Attempt(ref Int32 remaining)
        {
            if (remaining-- <= 0) throw new DCCLimitException("SIGNATURE", "key attempts");
        }

        internal Int32 KeyBudget()
        {
            if (MaxKeyAttempts < 0 || MaxKeyAttempts > Default.MaxKeyAttempts)
                throw new DCCLimitException("SIGNATURE", "key attempts");
            return MaxKeyAttempts;
        }

        internal void Bytes(Int32 length)
        {
            if (length > MaxInputBytes || MaxInputBytes > Default.MaxInputBytes)
                throw new DCCLimitException("MCBOR", "input bytes");
        }

        internal async Task<Byte[]> ReadAsync(Stream source, CancellationToken token)
        {
            Bytes(0);
            using var buffer = new MemoryStream();
            var chunk = new Byte[81920];
            while (true)
            {
                var remaining = MaxInputBytes - (Int32) buffer.Length;
                var count = await source.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remaining + 1)), token).ConfigureAwait(false);
                if (count == 0) return buffer.ToArray();
                Bytes((Int32) buffer.Length + count);
                buffer.Write(chunk, 0, count);
            }
        }

        internal XmlReaderSettings XmlSettings() => new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = Math.Max(1, MaxInputLength)
        };

        internal void CheckXml(String text)
        {
            if (text.Length > MaxInputLength || MaxInputLength > Default.MaxInputLength)
                throw new DCCLimitException("XML", "input length");
            using var source = new StringReader(text);
            using var reader = XmlReader.Create(source, XmlSettings());
            CheckXml(reader);
        }

        internal void CheckXml(XDocument document)
        {
            using var reader = document.CreateReader();
            CheckXml(reader);
        }

        internal void CheckXml(XmlReader reader)
        {
            var elements = 0;
            var signatures = 0;
            while (reader.Read()) CheckNode(reader, ref elements, ref signatures);
        }

        internal void CheckNode(XmlReader reader, ref Int32 elements, ref Int32 signatures)
        {
            if (reader.NodeType != XmlNodeType.Element) return;
            if (++elements > MaxElements || MaxElements > Default.MaxElements ||
                reader.Depth >= MaxXmlDepth || MaxXmlDepth > Default.MaxXmlDepth ||
                reader.AttributeCount > MaxAttributesPerElement || MaxAttributesPerElement > Default.MaxAttributesPerElement)
                throw new DCCLimitException("XML", "element count, depth or attributes");
            if (reader.Depth == 1 && reader.LocalName == "Signature" && reader.NamespaceURI == DCCSchema.XmlDSigNamespaceUri)
                signatures++;
            Signatures(signatures);
        }

        internal XElement ReadSignature(String xml)
        {
            CheckXml(xml);
            using var source = new StringReader(xml);
            using var reader = XmlReader.Create(source, XmlSettings());
            return XElement.Load(reader, LoadOptions.PreserveWhitespace);
        }

        internal CBORValue ParseCbor(ReadOnlySpan<Byte> bytes)
        {
            CheckCbor(bytes);
            return CBORValue.Parse(bytes, CBORReaderOptions.Canonical);
        }

        // Only inspect definite-length item headers and skip string contents. The canonical
        // decoder remains responsible for syntax, map order, UTF-8 and value semantics.
        internal void CheckCbor(ReadOnlySpan<Byte> bytes)
        {
            Bytes(bytes.Length);
            ValidateCborLimits();
            var remaining = MaxItems;
            Scan(ref bytes, 0, ref remaining);
        }

        private void ValidateCborLimits()
        {
            if (MaxCborDepth < 0 || MaxCborDepth > Default.MaxCborDepth || MaxItems < 0 || MaxItems > Default.MaxItems ||
                MaxStringBytes < 0 || MaxStringBytes > Default.MaxStringBytes || MaxArrayItems < 0 ||
                MaxArrayItems > Default.MaxArrayItems || MaxMapPairs < 0 || MaxMapPairs > Default.MaxMapPairs)
                throw new DCCLimitException("MCBOR", "invalid decoding budget");
        }

        // Already materialized trees have no original wire length. Bound their structure
        // before a model decoder descends into arbitrary extension elements.
        internal void CheckTree(CBORValue value)
        {
            ValidateCborLimits();
            var remaining = MaxItems;
            Visit(value, 0);

            void Visit(CBORValue item, Int32 depth)
            {
                if (depth > MaxCborDepth || remaining-- == 0)
                    throw new DCCLimitException("MCBOR", "depth or item count");
                switch (item.Kind)
                {
                    case CBORValueKind.Tagged:
                        Visit(item.UntaggedValue, depth + 1);
                        break;
                    case CBORValueKind.Map:
                        if (item.Count > MaxMapPairs) throw new DCCLimitException("MCBOR", "map length");
                        foreach (var pair in item.AsMap())
                        {
                            Visit(pair.Key, depth + 1);
                            Visit(pair.Value, depth + 1);
                        }
                        break;
                    case CBORValueKind.Array:
                        if (item.Count > MaxArrayItems) throw new DCCLimitException("MCBOR", "array length");
                        foreach (var child in item.AsArray()) Visit(child, depth + 1);
                        break;
                    case CBORValueKind.ByteString when item.AsBytes().Length > MaxStringBytes:
                    case CBORValueKind.TextString when Encoding.UTF8.GetByteCount(item.AsText()) > MaxStringBytes:
                        throw new DCCLimitException("MCBOR", "string bytes");
                }
            }
        }

        private void Scan(ref ReadOnlySpan<Byte> bytes, Int32 depth, ref Int32 remaining)
        {
            if (depth > MaxCborDepth || remaining-- == 0)
                throw new DCCLimitException("MCBOR", "depth or item count");
            if (bytes.IsEmpty) throw new CBORException("Truncated CBOR item.");
            var major = bytes[0] >> 5;
            var info = bytes[0] & 31;
            bytes = bytes[1..];
            if (info > 27) throw new CBORException("Expected a definite-length CBOR item.");
            var width = info < 24 ? 0 : 1 << (info - 24);
            if (bytes.Length < width) throw new CBORException("Truncated CBOR argument.");
            UInt64 size = width switch
            {
                0 => (UInt64) info,
                1 => bytes[0],
                2 => BinaryPrimitives.ReadUInt16BigEndian(bytes),
                4 => BinaryPrimitives.ReadUInt32BigEndian(bytes),
                _ => BinaryPrimitives.ReadUInt64BigEndian(bytes)
            };
            bytes = bytes[width..];
            switch (major)
            {
                case 2 or 3:
                    if (size > (UInt64) MaxStringBytes) throw new DCCLimitException("MCBOR", "string bytes");
                    if (size > (UInt64) bytes.Length) throw new CBORException("Truncated CBOR string.");
                    bytes = bytes[(Int32) size..];
                    break;
                case 4 or 5:
                    if (size > (UInt64) (major == 4 ? MaxArrayItems : MaxMapPairs))
                        throw new DCCLimitException("MCBOR", "container length");
                    var items = (Int32) size * (major == 4 ? 1 : 2);
                    if (items > remaining) throw new DCCLimitException("MCBOR", "item count");
                    if (items > bytes.Length) throw new CBORException("Truncated CBOR container.");
                    for (var i = 0; i < items; i++) Scan(ref bytes, depth + 1, ref remaining);
                    break;
                case 6:
                    Scan(ref bytes, depth + 1, ref remaining);
                    break;
            }
        }
    }

}
