using System.Globalization;
using System.Xml;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Internal formatting and parsing helpers matching the exact lexical patterns of PTB D-SI v2.3.0 (<c>SI_Format.xsd</c>).
    /// </summary>
    internal static class DSIXmlFormatting
    {
        private static readonly Char[] XmlWhitespace = [' ', '\t', '\r', '\n'];

        internal static String FormatDecimal(Decimal value)
            => value.ToString(CultureInfo.InvariantCulture);

        internal static String FormatDouble(Double value)
        {
            if (Double.IsNaN(value))
                return "NaN";

            if (Double.IsPositiveInfinity(value))
                return "INF";

            if (Double.IsNegativeInfinity(value))
                return "-INF";

            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Formats a coverage probability according to <c>si:probabilityValueType</c>
        /// (<c>[0,1]</c> without scientific <c>e/E</c> notation, or <c>NaN</c>).
        /// </summary>
        internal static String FormatProbability(Double? probability)
            => probability is null || Double.IsNaN(probability.Value)
                   ? "NaN"
                   : probability.Value.ToString("0.################", CultureInfo.InvariantCulture);

        /// <summary>
        /// Formats degrees of freedom according to <c>si:dofType</c> (<c>&gt;= 1</c>, <c>INF</c>, or <c>NaN</c>).
        /// </summary>
        internal static String FormatDegreesOfFreedom(Double dof)
        {
            if (Double.IsNaN(dof))
                return "NaN";

            if (Double.IsPositiveInfinity(dof))
                return "INF";

            return dof.ToString("0.################", CultureInfo.InvariantCulture);
        }

        internal static String FormatDateTime(DateTimeOffset value)
            => value.Offset == TimeSpan.Zero
                   ? value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture)
                   : value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture);

        internal static Boolean TryParseDecimal(String? text, out Decimal value)
        {
            value = default;
            if (String.IsNullOrWhiteSpace(text)) return false;
            var token = text.Trim();
            DCCSimulationLimits.NumericToken(token);
            return Decimal.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        internal static Boolean TryParseOptionalProbability(String? text, out Double? probability)
        {
            probability = null;
            if (String.IsNullOrWhiteSpace(text))
                return false;

            var trimmed = text.Trim();
            if (String.Equals(trimmed, "NaN", StringComparison.OrdinalIgnoreCase))
                return true;

            if (!Double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
                parsed < 0.0 || parsed > 1.0)
            {
                return false;
            }

            probability = parsed;
            return true;
        }

        internal static Boolean TryParseOptionalDof(String? text, out Double? dof)
        {
            dof = null;
            if (String.IsNullOrWhiteSpace(text))
                return true;

            var trimmed = text.Trim();
            if (String.Equals(trimmed, "NaN", StringComparison.OrdinalIgnoreCase))
            {
                dof = Double.NaN;
                return true;
            }

            if (String.Equals(trimmed, "INF", StringComparison.OrdinalIgnoreCase))
            {
                dof = Double.PositiveInfinity;
                return true;
            }

            if (!Double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
                parsed <= 0.0)
            {
                return false;
            }

            dof = parsed;
            return true;
        }

        internal static Boolean TryParseDateTime(String? text, out DateTimeOffset value)
        {
            value = default;
            if (String.IsNullOrWhiteSpace(text))
                return false;

            try
            {
                value = XmlConvert.ToDateTimeOffset(text.Trim());
                return true;
            }
            catch (FormatException)
            {
                return DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);
            }
        }

        internal static String[] SplitXmlList(String? xmlListText)
            => String.IsNullOrWhiteSpace(xmlListText)
                   ? []
                   : xmlListText.Split(XmlWhitespace, StringSplitOptions.RemoveEmptyEntries);

        internal static String JoinXmlList(IEnumerable<String> items)
            => String.Join(' ', items);

        internal static Boolean TryParseDecimalList(String? text, out Decimal[] values)
        {
            var tokens = SplitXmlList(text);
            values     = new Decimal[tokens.Length];

            for (var i = 0; i < tokens.Length; i++)
            {
                if (!TryParseDecimal(tokens[i], out values[i]))
                    return false;
            }

            return tokens.Length > 0;
        }

        internal static Boolean TryParseInt32List(String? text, out Int32[] values)
        {
            var tokens = SplitXmlList(text);
            values     = new Int32[tokens.Length];

            for (var i = 0; i < tokens.Length; i++)
            {
                if (!Int32.TryParse(tokens[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]))
                    return false;
            }

            return tokens.Length > 0;
        }

        internal static Boolean TryParseDateTimeList(String? text, out DateTimeOffset[] values)
        {
            var tokens = SplitXmlList(text);
            values     = new DateTimeOffset[tokens.Length];

            for (var i = 0; i < tokens.Length; i++)
            {
                if (!TryParseDateTime(tokens[i], out values[i]))
                    return false;
            }

            return tokens.Length > 0;
        }
    }

}
