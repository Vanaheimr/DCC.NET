using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// A single factor within a parsed D-SI unit string, preserving its per-factor SI prefix and rational exponent
    /// (e.g. <c>\milli\volt</c> or <c>\kilo\ohm\tothe{-1}</c>).
    /// </summary>
    /// <param name="Prefix">The SI prefix attached to this factor (<see cref="SIPrefix.None"/> if unprefixed).</param>
    /// <param name="Unit">The underlying <see cref="UnitOfMeasure"/> from <c>MetrologicalCBOR.NET</c>.</param>
    /// <param name="Numerator">The numerator of the rational exponent (non-zero).</param>
    /// <param name="Denominator">The denominator of the rational exponent (positive).</param>
    public readonly record struct DSIUnitTerm(
        SIPrefix      Prefix,
        UnitOfMeasure Unit,
        Int32         Numerator   = 1,
        Int32         Denominator = 1);

    /// <summary>
    /// Represents a PTB D-SI v2.3.0 unit expression (<c>si:unitType</c>), preserving the exact XML string verbatim
    /// for signature-safe roundtrips while bridging cleanly to <see cref="UnitExpression"/> and <see cref="SIPrefix"/>
    /// from <c>MetrologicalCBOR.NET</c>.
    /// </summary>
    public sealed class DSIUnit : IEquatable<DSIUnit>
    {
        private static readonly Dictionary<UInt16, String> UnitToDSIName = new()
        {
            [UnitOfMeasure.One.Numeric]                    = @"\one",
            [UnitOfMeasure.Second.Numeric]                 = @"\second",
            [UnitOfMeasure.Meter.Numeric]                  = @"\metre",
            [UnitOfMeasure.Gram.Numeric]                   = @"\gram",
            [UnitOfMeasure.Ampere.Numeric]                 = @"\ampere",
            [UnitOfMeasure.Kelvin.Numeric]                 = @"\kelvin",
            [UnitOfMeasure.Mole.Numeric]                   = @"\mole",
            [UnitOfMeasure.Candela.Numeric]                = @"\candela",
            [UnitOfMeasure.Hertz.Numeric]                  = @"\hertz",
            [UnitOfMeasure.Newton.Numeric]                 = @"\newton",
            [UnitOfMeasure.Pascal.Numeric]                 = @"\pascal",
            [UnitOfMeasure.Joule.Numeric]                  = @"\joule",
            [UnitOfMeasure.Watt.Numeric]                   = @"\watt",
            [UnitOfMeasure.Coulomb.Numeric]                = @"\coulomb",
            [UnitOfMeasure.Volt.Numeric]                   = @"\volt",
            [UnitOfMeasure.Farad.Numeric]                  = @"\farad",
            [UnitOfMeasure.Ohm.Numeric]                    = @"\ohm",
            [UnitOfMeasure.Siemens.Numeric]                = @"\siemens",
            [UnitOfMeasure.Weber.Numeric]                  = @"\weber",
            [UnitOfMeasure.Tesla.Numeric]                  = @"\tesla",
            [UnitOfMeasure.Henry.Numeric]                  = @"\henry",
            [UnitOfMeasure.Celsius.Numeric]                = @"\degreecelsius",
            [UnitOfMeasure.Lumen.Numeric]                  = @"\lumen",
            [UnitOfMeasure.Lux.Numeric]                    = @"\lux",
            [UnitOfMeasure.Becquerel.Numeric]              = @"\becquerel",
            [UnitOfMeasure.Gray.Numeric]                   = @"\gray",
            [UnitOfMeasure.Sievert.Numeric]                = @"\sievert",
            [UnitOfMeasure.Katal.Numeric]                  = @"\katal",
            [UnitOfMeasure.Radian.Numeric]                 = @"\radian",
            [UnitOfMeasure.Steradian.Numeric]              = @"\steradian",
            [UnitOfMeasure.Minute.Numeric]                 = @"\minute",
            [UnitOfMeasure.Hour.Numeric]                   = @"\hour",
            [UnitOfMeasure.Day.Numeric]                    = @"\day",
            [UnitOfMeasure.Degree.Numeric]                 = @"\degree",
            [UnitOfMeasure.Litre.Numeric]                  = @"\litre",
            [UnitOfMeasure.Tonne.Numeric]                  = @"\tonne",
            [UnitOfMeasure.Percent.Numeric]                = @"\percent",
            [UnitOfMeasure.PartsPerMillion.Numeric]        = @"\ppm",
            [UnitOfMeasure.WattHour.Numeric]               = @"\watt\hour",
            [UnitOfMeasure.VoltAmpere.Numeric]             = @"\volt\ampere",
            [UnitOfMeasure.VoltAmpereReactive.Numeric]     = @"\volt\ampere",
            [UnitOfMeasure.VoltAmpereReactiveHour.Numeric] = @"\volt\ampere\hour",
            [UnitOfMeasure.AmpereHour.Numeric]             = @"\ampere\hour",
            [UnitOfMeasure.Bit.Numeric]                    = @"\bit",
            [UnitOfMeasure.Byte.Numeric]                   = @"\byte",
            [UnitOfMeasure.BitPerSecond.Numeric]           = @"\bit\second\tothe{-1}",
            [UnitOfMeasure.BytePerSecond.Numeric]          = @"\byte\second\tothe{-1}",
            [UnitOfMeasure.SquareMeter.Numeric]            = @"\metre\tothe{2}",
            [UnitOfMeasure.CubicMeter.Numeric]             = @"\metre\tothe{3}"
        };

        private static readonly Dictionary<String, UnitOfMeasure> DSINameToUnit = new(StringComparer.OrdinalIgnoreCase)
        {
            ["one"]             = UnitOfMeasure.One,
            ["second"]          = UnitOfMeasure.Second,
            ["metre"]           = UnitOfMeasure.Meter,
            ["meter"]           = UnitOfMeasure.Meter,
            ["gram"]            = UnitOfMeasure.Gram,
            ["ampere"]          = UnitOfMeasure.Ampere,
            ["kelvin"]          = UnitOfMeasure.Kelvin,
            ["mole"]            = UnitOfMeasure.Mole,
            ["candela"]         = UnitOfMeasure.Candela,
            ["hertz"]           = UnitOfMeasure.Hertz,
            ["newton"]          = UnitOfMeasure.Newton,
            ["pascal"]          = UnitOfMeasure.Pascal,
            ["joule"]           = UnitOfMeasure.Joule,
            ["watt"]            = UnitOfMeasure.Watt,
            ["coulomb"]         = UnitOfMeasure.Coulomb,
            ["volt"]            = UnitOfMeasure.Volt,
            ["farad"]           = UnitOfMeasure.Farad,
            ["ohm"]             = UnitOfMeasure.Ohm,
            ["siemens"]         = UnitOfMeasure.Siemens,
            ["weber"]           = UnitOfMeasure.Weber,
            ["tesla"]           = UnitOfMeasure.Tesla,
            ["henry"]           = UnitOfMeasure.Henry,
            ["degreecelsius"]   = UnitOfMeasure.Celsius,
            ["lumen"]           = UnitOfMeasure.Lumen,
            ["lux"]             = UnitOfMeasure.Lux,
            ["becquerel"]       = UnitOfMeasure.Becquerel,
            ["gray"]            = UnitOfMeasure.Gray,
            ["sievert"]         = UnitOfMeasure.Sievert,
            ["katal"]           = UnitOfMeasure.Katal,
            ["radian"]          = UnitOfMeasure.Radian,
            ["steradian"]       = UnitOfMeasure.Steradian,
            ["minute"]          = UnitOfMeasure.Minute,
            ["hour"]            = UnitOfMeasure.Hour,
            ["day"]             = UnitOfMeasure.Day,
            ["degree"]          = UnitOfMeasure.Degree,
            ["litre"]           = UnitOfMeasure.Litre,
            ["tonne"]           = UnitOfMeasure.Tonne,
            ["percent"]         = UnitOfMeasure.Percent,
            ["ppm"]             = UnitOfMeasure.PartsPerMillion,
            ["partspermillion"] = UnitOfMeasure.PartsPerMillion,
            ["var"]             = UnitOfMeasure.VoltAmpereReactive,
            ["bit"]             = UnitOfMeasure.Bit,
            ["byte"]            = UnitOfMeasure.Byte
        };

        private static readonly Dictionary<String, SIPrefix> DSINameToPrefix = new(StringComparer.OrdinalIgnoreCase)
        {
            ["quetta"] = SIPrefix.Quetta,
            ["ronna"]  = SIPrefix.Ronna,
            ["yotta"]  = SIPrefix.Yotta,
            ["zetta"]  = SIPrefix.Zetta,
            ["exa"]    = SIPrefix.Exa,
            ["peta"]   = SIPrefix.Peta,
            ["tera"]   = SIPrefix.Tera,
            ["giga"]   = SIPrefix.Giga,
            ["mega"]   = SIPrefix.Mega,
            ["kilo"]   = SIPrefix.Kilo,
            ["hecto"]  = SIPrefix.Hecto,
            ["deca"]   = SIPrefix.Deca,
            ["deci"]   = SIPrefix.Deci,
            ["centi"]  = SIPrefix.Centi,
            ["milli"]  = SIPrefix.Milli,
            ["micro"]  = SIPrefix.Micro,
            ["nano"]   = SIPrefix.Nano,
            ["pico"]   = SIPrefix.Pico,
            ["femto"]  = SIPrefix.Femto,
            ["atto"]   = SIPrefix.Atto,
            ["zepto"]  = SIPrefix.Zepto,
            ["yocto"]  = SIPrefix.Yocto,
            ["ronto"]  = SIPrefix.Ronto,
            ["quecto"] = SIPrefix.Quecto
        };

        /// <summary>
        /// Gets the raw D-SI unit string exactly as represented in XML (e.g. <c>\kilo\watt\hour</c>).
        /// </summary>
        public String Text { get; }

        /// <summary>
        /// Gets the parsed SI terms if this unit conforms to standard D-SI <c>\unit</c> syntax;
        /// empty when <see cref="Text"/> holds an unparsed custom/non-SI unit string (such as inside <c>si:hybrid</c>).
        /// </summary>
        public IReadOnlyList<DSIUnitTerm> Terms { get; }

        /// <summary>
        /// Gets a value indicating whether this unit string was successfully parsed into structured SI terms.
        /// </summary>
        public Boolean IsRecognizedSI
            => Terms.Count > 0;

        /// <summary>
        /// Creates a <see cref="DSIUnit"/> from a raw D-SI unit string.
        /// </summary>
        /// <param name="text">A non-empty D-SI unit string (e.g. <c>\volt</c>, <c>\kilo\watt\hour</c>).</param>
        public DSIUnit(String text)
        {
            if (String.IsNullOrWhiteSpace(text))
                throw new ArgumentException("A D-SI unit string must not be empty.", nameof(text));

            Text  = text.Trim();
            Terms = TryParseTerms(Text, out var parsed) ? parsed : [];
        }

        private DSIUnit(String text, IReadOnlyList<DSIUnitTerm> terms)
        {
            Text  = text;
            Terms = terms;
        }

        /// <summary>
        /// Implicitly wraps a D-SI unit string into a <see cref="DSIUnit"/>.
        /// </summary>
        public static implicit operator DSIUnit(String text)
            => new(text);

        /// <summary>
        /// Creates a <see cref="DSIUnit"/> from a <c>MetrologicalCBOR.NET</c> <see cref="UnitExpression"/> and optional <see cref="SIPrefix"/>.
        /// </summary>
        public static DSIUnit FromMetrological(UnitExpression unit, SIPrefix? prefix = null)
        {
            var factors = unit.Factors;
            if (factors.Count == 0)
                throw new ArgumentException("A UnitExpression must contain at least one factor.", nameof(unit));

            var effectivePrefix = prefix ?? SIPrefix.None;
            var sb              = new StringBuilder();

            for (var i = 0; i < factors.Count; i++)
            {
                var factor     = factors[i];
                var termPrefix = i == 0 ? effectivePrefix : SIPrefix.None;

                if (factor.Unit == UnitOfMeasure.Gram && termPrefix == SIPrefix.Kilo)
                {
                    sb.Append(@"\kilogram");
                }
                else
                {
                    if (termPrefix != SIPrefix.None)
                    {
                        sb.Append('\\');
                        sb.Append(termPrefix.Name.ToLowerInvariant());
                    }

                    if (!UnitToDSIName.TryGetValue(factor.Unit.Numeric, out var dsiUnit))
                        throw new NotSupportedException($"Unit '{factor.Unit.Name}' ('{factor.Unit.Symbol}') does not have a registered D-SI unit mapping.");

                    sb.Append(dsiUnit);
                }

                if (factor.Numerator != 1 || factor.Denominator != 1)
                {
                    sb.Append(@"\tothe{");
                    sb.Append(factor.Numerator.ToString(CultureInfo.InvariantCulture));
                    if (factor.Denominator != 1)
                    {
                        sb.Append('/');
                        sb.Append(factor.Denominator.ToString(CultureInfo.InvariantCulture));
                    }
                    sb.Append('}');
                }
            }

            var formatted = sb.ToString();
            _ = TryParseTerms(formatted, out var parsedTerms);
            return new DSIUnit(formatted, parsedTerms ?? []);
        }

        /// <summary>
        /// Attempts to map this D-SI unit directly to a <see cref="UnitExpression"/> and single top-level <see cref="SIPrefix"/>
        /// without scaling the numeric value (requires that only the leading factor carries a prefix, and its exponent is 1).
        /// </summary>
        /// <param name="unitExpression">The resulting <see cref="UnitExpression"/>.</param>
        /// <param name="prefix">The leading <see cref="SIPrefix"/>.</param>
        /// <param name="quantityKind">An optional D-SI quantity-kind PID used to disambiguate <c>\volt\ampere</c> into <c>W</c>, <c>VA</c>, or <c>var</c>.</param>
        public Boolean TryToMetrologicalUnit(out UnitExpression  unitExpression,
                                             out SIPrefix        prefix,
                                             DSIQuantityKindPid? quantityKind = null)
        {
            unitExpression = default;
            prefix         = SIPrefix.None;

            if (Terms.Count == 0)
                return false;

            // Direct unscaled mapping requires no prefix on secondary terms, and if term[0] has a prefix its exponent must be 1.
            if (Terms[0].Prefix != SIPrefix.None && (Terms[0].Numerator != 1 || Terms[0].Denominator != 1))
                return false;

            for (var i = 1; i < Terms.Count; i++)
            {
                if (Terms[i].Prefix != SIPrefix.None)
                    return false;
            }

            prefix         = Terms[0].Prefix;
            unitExpression = BuildCollapsedUnitExpression(Terms, quantityKind);
            return true;
        }

        /// <summary>
        /// Converts a scalar value (and optional standard/expanded uncertainty magnitude) with this D-SI unit into a
        /// <see cref="MetrologicalValue"/>, automatically normalizing multi-prefix compound D-SI units such as
        /// <c>\milli\volt\kilo\ohm\tothe{-1}</c> into a single coherent <see cref="SIPrefix"/> or scaled <see cref="Decimal"/>.
        /// </summary>
        public Boolean TryCreateMetrologicalValue(Decimal                                 rawValue,
                                                  MeasurementUncertainty?                 uncertainty,
                                                  [NotNullWhen(true)] out MetrologicalValue result,
                                                  DSIQuantityKindPid?                     quantityKind = null)
        {
            result = default;

            if (TryToMetrologicalUnit(out var directUnit, out var directPrefix, quantityKind))
            {
                result = new MetrologicalValue(rawValue, directUnit, directPrefix, uncertainty);
                return true;
            }

            if (Terms.Count == 0)
                return false;

            // Compute total decimal exponent sum(prefix_i * (num_i / den_i))
            var totalExponent = 0;
            foreach (var term in Terms)
            {
                if (term.Prefix == SIPrefix.None)
                    continue;

                var weighted = term.Prefix.Exponent * term.Numerator;
                if (weighted % term.Denominator != 0)
                    return false;

                totalExponent += weighted / term.Denominator;
            }

            var collapsedUnit = BuildCollapsedUnitExpression(Terms, quantityKind);

            if (totalExponent is >= SByte.MinValue and <= SByte.MaxValue &&
                SIPrefix.TryFrom((SByte) totalExponent, out var matchedPrefix))
            {
                result = new MetrologicalValue(rawValue, collapsedUnit, matchedPrefix, uncertainty);
                return true;
            }

            // Fall back to scaling Decimal by 10^totalExponent with SIPrefix.None
            if (!TryScaleDecimalByPowerOfTen(rawValue, totalExponent, out var scaledValue))
                return false;

            MeasurementUncertainty? scaledUncertainty = null;
            if (uncertainty is { } u)
            {
                if (!TryScaleDecimalByPowerOfTen(u.Value, totalExponent, out var scaledU))
                    return false;

                scaledUncertainty = new MeasurementUncertainty(
                    scaledU,
                    u.HasExplicitCoverageFactor || u.CoverageFactor != 1m ? u.CoverageFactor : null,
                    u.CoverageProbability,
                    u.Distribution == UncertaintyDistribution.Unspecified ? null : u.Distribution,
                    u.DegreesOfFreedom);
            }

            result = new MetrologicalValue(scaledValue, collapsedUnit, SIPrefix.None, scaledUncertainty);
            return true;
        }

        private static UnitExpression BuildCollapsedUnitExpression(IReadOnlyList<DSIUnitTerm> terms,
                                                                   DSIQuantityKindPid?        quantityKind)
        {
            // 2-term electrotechnical & energy idioms
            if (terms is [{ Unit: var u1, Numerator: 1, Denominator: 1 }, { Unit: var u2, Numerator: 1, Denominator: 1 }])
            {
                if (u1 == UnitOfMeasure.Watt && u2 == UnitOfMeasure.Hour)
                    return UnitOfMeasure.WattHour;

                if (u1 == UnitOfMeasure.Ampere && u2 == UnitOfMeasure.Hour)
                    return UnitOfMeasure.AmpereHour;

                if (u1 == UnitOfMeasure.Volt && u2 == UnitOfMeasure.Ampere)
                {
                    if (quantityKind is { IsReactivePower: true })
                        return UnitOfMeasure.VoltAmpereReactive;

                    if (quantityKind is { IsActivePower: true })
                        return UnitOfMeasure.Watt;

                    return UnitOfMeasure.VoltAmpere;
                }
            }

            if (terms is [
                { Unit: var va1, Numerator: 1, Denominator: 1 },
                { Unit: var va2, Numerator: 1, Denominator: 1 },
                { Unit: var va3, Numerator: 1, Denominator: 1 }]
                && va1 == UnitOfMeasure.Volt
                && va2 == UnitOfMeasure.Ampere
                && va3 == UnitOfMeasure.Hour)
            {
                return UnitOfMeasure.VoltAmpereReactiveHour;
            }

            if (terms is [{ Unit: var d1, Numerator: 1, Denominator: 1 }, { Unit: var d2, Numerator: -1, Denominator: 1 }]
                && d2 == UnitOfMeasure.Second)
            {
                if (d1 == UnitOfMeasure.Bit)
                    return UnitOfMeasure.BitPerSecond;

                if (d1 == UnitOfMeasure.Byte)
                    return UnitOfMeasure.BytePerSecond;
            }

            var factors = new List<UnitFactor>(terms.Count);
            foreach (var term in terms)
                factors.Add(new UnitFactor(term.Unit, term.Numerator, term.Denominator));

            return new UnitExpression(factors);
        }

        private static Boolean TryScaleDecimalByPowerOfTen(Decimal value, Int32 exponent, out Decimal scaled)
        {
            scaled = value;
            try
            {
                if (exponent > 0)
                {
                    for (var i = 0; i < exponent; i++)
                        scaled *= 10m;
                }
                else if (exponent < 0)
                {
                    for (var i = 0; i < -exponent; i++)
                        scaled /= 10m;
                }

                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        private static Boolean TryParseTerms(String dsiText, [NotNullWhen(true)] out List<DSIUnitTerm>? terms)
        {
            terms = null;

            var trimmed = dsiText.Trim();
            if (!trimmed.StartsWith('\\'))
                return false;

            var tokens        = trimmed.Split('\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var parsedTerms   = new List<DSIUnitTerm>();
            SIPrefix? pending = null;

            foreach (var token in tokens)
            {
                if (token.StartsWith("tothe{", StringComparison.OrdinalIgnoreCase) && token.EndsWith('}'))
                {
                    if (parsedTerms.Count == 0 || pending.HasValue)
                        return false;

                    var powerBody = token["tothe{".Length..^1];
                    var slashIdx  = powerBody.IndexOf('/');
                    Int32 num;
                    var den = 1;

                    if (slashIdx >= 0)
                    {
                        if (!Int32.TryParse(powerBody[..slashIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out num) ||
                            !Int32.TryParse(powerBody[(slashIdx + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out den) ||
                            num == 0 || den <= 0)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (!Int32.TryParse(powerBody, NumberStyles.Integer, CultureInfo.InvariantCulture, out num) ||
                            num == 0)
                        {
                            return false;
                        }
                    }

                    var last = parsedTerms[^1];
                    parsedTerms[^1] = last with { Numerator = num, Denominator = den };
                    continue;
                }

                if (String.Equals(token, "kilogram", StringComparison.OrdinalIgnoreCase))
                {
                    if (pending.HasValue)
                        return false;

                    parsedTerms.Add(new DSIUnitTerm(SIPrefix.Kilo, UnitOfMeasure.Gram));
                    continue;
                }

                if (DSINameToPrefix.TryGetValue(token, out var prefix))
                {
                    if (pending.HasValue)
                        return false;

                    pending = prefix;
                    continue;
                }

                if (!DSINameToUnit.TryGetValue(token, out var unit))
                    return false;

                parsedTerms.Add(new DSIUnitTerm(pending ?? SIPrefix.None, unit));
                pending = null;
            }

            if (pending.HasValue || parsedTerms.Count == 0)
                return false;

            terms = parsedTerms;
            return true;
        }

        /// <inheritdoc />
        public Boolean Equals(DSIUnit? other)
            => other is not null && String.Equals(Text, other.Text, StringComparison.Ordinal);

        /// <inheritdoc />
        public override Boolean Equals(Object? obj)
            => obj is DSIUnit other && Equals(other);

        /// <inheritdoc />
        public override Int32 GetHashCode()
            => StringComparer.Ordinal.GetHashCode(Text);

        /// <inheritdoc />
        public override String ToString()
            => Text;

        /// <summary>Determines whether two <see cref="DSIUnit"/> instances have identical D-SI text.</summary>
        public static Boolean operator ==(DSIUnit? left, DSIUnit? right)
            => ReferenceEquals(left, right) || (left is not null && left.Equals(right));

        /// <summary>Determines whether two <see cref="DSIUnit"/> instances differ.</summary>
        public static Boolean operator !=(DSIUnit? left, DSIUnit? right)
            => !(left == right);
    }

}
