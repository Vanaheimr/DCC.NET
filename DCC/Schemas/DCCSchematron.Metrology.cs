using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace org.GraphDefined.Vanaheimr.DCC;

public static partial class DCCSchematron
{
    // Keep the exponent separate so comparing distant orders of magnitude does
    // not require constructing a huge power of ten. Null denotes an unknown value.
    private readonly record struct Exact(BigInteger N, BigInteger Exponent)
    {
        internal static Exact? Parse(String? value, Int32 shift = 0)
        {
            if (String.IsNullOrEmpty(value))
                return null;
            var parts = value.Split(['e', 'E']);
            if (parts.Length > 2 || !DecimalPattern().IsMatch(parts[0]))
                return null;
            BigInteger power = 0;
            if (parts.Length == 2 && !BigInteger.TryParse(parts[1], NumberStyles.AllowLeadingSign,
                                                          CultureInfo.InvariantCulture, out power))
                return null;
            var dot = parts[0].IndexOf('.');
            var scale = dot < 0 ? 0 : parts[0].Length - dot - 1;
            var n = BigInteger.Parse(parts[0].Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
            return new Exact(n, power + shift - scale);
        }

        internal Exact Times(Exact other)
            => new(N * other.N, Exponent + other.Exponent);

        internal Int32 Order(Exact other)
        {
            if (N.Sign != other.N.Sign || N.IsZero)
                return N.Sign.CompareTo(other.N.Sign);
            var x = BigInteger.Abs(N).ToString(CultureInfo.InvariantCulture);
            var y = BigInteger.Abs(other.N).ToString(CultureInfo.InvariantCulture);
            var delta = Exponent + x.Length - other.Exponent - y.Length;
            return N.Sign * (delta.IsZero ? Math.Sign(String.CompareOrdinal(x.PadRight(y.Length, '0'), y.PadRight(x.Length, '0')))
                                          : delta.Sign);
        }
    }

    private static String[] Fields(XElement? el, params ReadOnlySpan<String> names)
    {
        if (el is null)
            return [];
        var values = new List<String>();
        foreach (var e in el.Elements())
        {
            if (e.Name.Namespace == S && names.Contains(e.Name.LocalName))
                values.AddRange(Tokens(e.Value));
        }
        return [.. values];
    }

    private static void Range(XElement el, Action<String> report)
    {
        var suffix = el.Name == S + "realInterval" ? "" : "XMLList";
        var lo = Fields(el, "valueLowerBoundIncluded" + suffix, "valueLowerBoundExcluded" + suffix);
        var hi = Fields(el, "valueUpperBoundIncluded" + suffix, "valueUpperBoundExcluded" + suffix);
        if (lo.Length == 0 || lo.Length != hi.Length)
            report("RANGE-COUNT");
        else
        {
            var open = el.Element(S + ("valueLowerBoundExcluded" + suffix)) is not null ||
                       el.Element(S + ("valueUpperBoundExcluded" + suffix)) is not null;
            var reversed = false;
            var empty = false;
            for (var i = 0; i < lo.Length; i++)
            {
                if (Exact.Parse(lo[i]) is not { } a || Exact.Parse(hi[i]) is not { } b) continue;
                var order = a.Order(b);
                reversed |= order > 0;
                empty |= open && order == 0;
            }
            if (reversed) report("RANGE-ORDER");
            if (empty) report("RANGE-EMPTY");
        }
        if (el.Element(S + "unitXMLList") is { } units && WrongLength(units, lo.Length))
            report("RANGE-UNITS");
    }

    private static void Coverage(XElement el, Action<String> report)
    {
        var owner = el.Ancestors().FirstOrDefault(e => e.Name.Namespace == S &&
            e.Name.LocalName is "real" or "realList" or "realListXMLList");
        var readings = owner?.Name == S + "realList"
            ? owner.Elements(S + "real").SelectMany(r => Fields(r, "value")).ToArray()
            : Fields(owner, "value", "valueXMLList");
        var low = Fields(el, "intervalMin", "intervalMinXMLList");
        var high = Fields(el, "intervalMax", "intervalMaxXMLList");
        var size = Math.Max(1, readings.Length);
        if ((low.Length != 1 && low.Length != size) || (high.Length != 1 && high.Length != size))
            return;

        var reversed = false;
        var outside = false;
        for (var i = 0; i < size; i++)
        {
            if (Exact.Parse(low[low.Length == 1 ? 0 : i]) is not { } a ||
                Exact.Parse(high[high.Length == 1 ? 0 : i]) is not { } b)
                continue;
            if (a.Order(b) > 0) reversed = true;
            else if (Exact.Parse(readings.ElementAtOrDefault(i)) is { } x && (x.Order(a) < 0 || x.Order(b) > 0))
                outside = true;
        }
        if (reversed) report("MU-ORDER");
        if (outside) report("MU-OUTSIDE");
    }

    private static void Series(XElement el, Action<String> report)
    {
        var size = Fields(el, "valueXMLList", "valueRealXMLList", "valueMagnitudeXMLList").Length;
        if (el.Elements().Any(v => v.Name.Namespace == S &&
            v.Name.LocalName is "labelXMLList" or "significantDigitXMLList" or "dateTimeXMLList" or
                "unitPidSIDFXMLList" or "unitPidQUDTXMLList" or "quantityTypeSIDFXMLList" or "quantityTypeQUDTXMLList"
            && WrongLength(v, size)))
            report("SERIES-METADATA");
        if (el.Element(S + "uniqueIDXMLList") is { } identifiers)
        {
            var ids = Tokens(identifiers.Value);
            if (ids.Length != size || ids.Distinct(StringComparer.Ordinal).Count() != size) report("SERIES-IDS");
        }
        if (el.Name != S + "complexListXMLList") return;
        if (size == 0 || Fields(el, "valueImagXMLList", "valuePhaseXMLList").Length != size) report("COMPLEX-COUNT");
        if (el.Elements().Any(v => (v.Name == S + "unitXMLList" || v.Name == S + "unitPhaseXMLList") && WrongLength(v, size)))
            report("COMPLEX-UNITS");
    }

    private readonly record struct Cell(Exact? Value, String? Unit);

    private static IEnumerable<Cell> Column(XElement column)
    {
        foreach (var chunk in column.Elements())
        {
            var units = Fields(chunk, "unit", "unitXMLList");
            var values = Fields(chunk, "value", "valueXMLList");
            for (var i = 0; i < values.Length; i++)
                yield return new Cell(Exact.Parse(values[i]), units.ElementAtOrDefault(units.Length == 1 ? 0 : i));
        }
    }

    private static void Matrix(XElement el, Action<String> report)
    {
        var columns = el.Elements().Select(c => Column(c).ToArray()).ToArray();
        var n = columns.Length;
        var owner = el.Ancestors().FirstOrDefault(e => e.Name.Namespace == S &&
            e.Name.LocalName is "complex" or "realList" or "realListXMLList");
        var dimension = owner?.Name.LocalName switch
        {
            "complex"         => 2,
            "realList"        => owner.Elements(S + "real").Count(),
            "realListXMLList" => Fields(owner, "valueXMLList").Length,
            _                 => n
        };
        if (dimension != n) report("COV-DIMENSION");
        if (n == 0 || columns.Any(c => c.Length != n))
        {
            report("COV-SQUARE");
            return;
        }

        var negative = false;
        var asymmetric = false;
        var impossible = false;
        for (var i = 0; i < n; i++)
        {
            var a = columns[i][i];
            negative |= a.Value?.N.Sign < 0;
            for (var j = 0; j < n; j++)
            {
                var cell = columns[i][j];
                if (i == j || cell.Value is not { } c) continue;
                var mirror = columns[j][i];
                if (i > j && cell.Unit == mirror.Unit && mirror.Value is { } other)
                    asymmetric |= c.Order(other) != 0;
                var b = columns[j][j];
                if (a.Unit == b.Unit && a.Unit == cell.Unit && a.Value is { } x && b.Value is { } y &&
                    x.N.Sign >= 0 && y.N.Sign >= 0)
                    impossible |= c.Times(c).Order(x.Times(y)) > 0;
            }
        }
        if (negative) report("COV-DIAGONAL");
        if (asymmetric) report("COV-SYMMETRY");
        if (impossible) report("COV-BOUND");
    }

    private static readonly Dictionary<String, Int32> PrefixShifts = new(StringComparer.Ordinal)
    {
        ["quecto"] = -30, ["ronto"] = -27, ["yocto"] = -24, ["zepto"] = -21, ["atto"] = -18, ["femto"] = -15,
        ["pico"] = -12, ["nano"] = -9, ["micro"] = -6, ["milli"] = -3, ["centi"] = -2, ["deci"] = -1,
        ["deca"] = 1, ["hecto"] = 2, ["kilo"] = 3, ["mega"] = 6, ["giga"] = 9, ["tera"] = 12,
        ["peta"] = 15, ["exa"] = 18, ["zetta"] = 21, ["yotta"] = 24, ["ronna"] = 27, ["quetta"] = 30
    };

    private static void Hybrid(XElement el, Action<String> report)
    {
        var items = el.Elements().Where(e => e.Name == S + "real" || e.Name == S + "constant").ToArray();
        if (items.Length == 0)
        {
            var sizes = el.Elements().Where(e => e.Name == S + "realList" || e.Name == S + "realListXMLList")
                          .Select(list => list.Elements(S + "real").Count() + Fields(list, "valueXMLList").Length);
            if (sizes.Distinct().Skip(1).Any()) report("HYBRID-COUNT");
            return;
        }
        var units = new HashSet<String>(StringComparer.Ordinal);
        var dimensions = new HashSet<String>(StringComparer.Ordinal);
        var values = new List<Exact>();
        foreach (var item in items)
        {
            if (item.Element(S + "unit") is not { } unit) continue;
            units.Add(unit.Value);
            var parts = unit.Value.Split('\\');
            var shift = 0;
            if (parts[0] != "" || parts.Length is not (2 or 3) ||
                (parts.Length == 3 && !PrefixShifts.TryGetValue(parts[1], out shift)) ||
                parts[^1] is not ("volt" or "ampere" or "watt" or "ohm" or "metre" or "second" or
                                  "hertz" or "gram" or "kelvin" or "pascal" or "joule" or "newton"))
                continue;
            dimensions.Add(parts[^1]);
            if (Exact.Parse(Fields(item, "value").FirstOrDefault(), shift) is { } value)
                values.Add(value);
        }
        if (!units.Any(u => u.StartsWith('\\'))) report("HYBRID-SI");
        if (units.Count != items.Length) report("HYBRID-UNITS");
        if (dimensions.Count > 1) report("HYBRID-DIMENSION");
        else if (values.Exists(v => v.Order(values[0]) != 0)) report("HYBRID-VALUE");
    }

    private static void Metrology(XElement el, HashSet<String> identifiers, Action<String> report)
    {
        var parent = el.Parent;
        switch (el.Name.LocalName)
        {
            case "realInterval" or "realIntervalXMLList":
                Range(el, report);
                break;
            case "coverageInterval" or "coverageIntervalMU" or "coverageIntervalXMLList" or "coverageIntervalMUXMLList":
                Coverage(el, report);
                break;
            case "real" when parent?.Name == S + "realList":
            case "complex" when parent?.Name == S + "complexList":
                if ((el.Element(S + "unit") is null) == (parent.Element(S + "listUnit") is null)) report("LIST-UNIT");
                if (el.Element(S + "valuePhase") is not null &&
                    (el.Element(S + "unitPhase") is null) == (parent.Element(S + "listUnitPhase") is null)) report("LIST-PHASE");
                break;
            case "realListXMLList" or "complexListXMLList":
                Series(el, report);
                break;
            case "uniqueIDXMLList" when parent?.Name == S + "complex":
                var coordinates = Tokens(el.Value);
                if (coordinates.Length != 2 || coordinates[0] == coordinates[1]) report("COMPLEX-IDS");
                break;
            case "valueMagnitude" or "valueMagnitudeXMLList":
                if (Tokens(el.Value).Any(v => Exact.Parse(v)?.N.Sign < 0)) report("POLAR-SIGN");
                break;
            case "dependenciesMU" or "correlations":
                var dependency = el.Name.LocalName == "dependenciesMU";
                var code = dependency ? "DEP-" : "CORR-";
                var ids = Fields(el, dependency ? "inputQuantityID" : "correlatedQuantityID");
                var values = Fields(el, dependency ? "valueContributionMU" : "valueCorrelation");
                if (ids.Length == 0 || ids.Length != values.Length) report(code + "COUNT");
                if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length) report(code + "DUPLICATE");
                if (ids.Any(id => !identifiers.Contains(id))) report(code + "EXTERNAL");
                if (dependency && el.Ancestors(S + "real").FirstOrDefault()?.Element(S + "uniqueID") is { } self &&
                    ids.Contains(self.Value, StringComparer.Ordinal)) report("DEP-SELF");
                break;
            case "covarianceMatrix" or "covarianceMatrixXMLList":
                Matrix(el, report);
                break;
            case "ellipsoidalRegionMUXMLList" or "rectangularRegionMUXMLList"
                when parent?.Name == S + "measurementUncertaintyMultivariateXMLList":
                if (el.Elements().Any(e => e.Name != S + "covarianceMatrixXMLList" && Tokens(e.Value).Length != 1))
                    report("REGION-PARAMETERS");
                break;
            case "hybrid":
                Hybrid(el, report);
                break;
        }
    }
}
