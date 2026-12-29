using System.Globalization;
using System.Numerics;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Agreed reporting policy for an individual measurement.</summary>
    public enum DCCDecisionMode
    {
        /// <summary>Report pass inside the closed acceptance interval and fail outside.</summary>
        Binary,
        /// <summary>ILAC-G8 section 4.2.3 with two conditional regions around each guarded limit.</summary>
        NonBinary,
        /// <summary>Explicit DCC convention reporting only pass or noPass.</summary>
        PassOnly,
        /// <summary>Explicit DCC convention reporting only fail or noFail.</summary>
        FailOnly
    }

    /// <summary>Apply a JCGM 106 decision rule to D-SI readings and issue or check DCC statements.</summary>
    public sealed class DCCDecisionRule
    {
        /// <summary>Fixed limits, or simple limits before applying a reading-dependent guard.</summary>
        public DCCConformity Limits { get; }

        /// <summary>Unit in which both the tolerance and fixed acceptance limits are expressed.</summary>
        public DSIUnit Unit { get; }

        /// <summary>Selected status vocabulary and boundary convention.</summary>
        public DCCDecisionMode Mode { get; }

        /// <summary>Optional multiplier r in w = r U, where U comes from the reading's expandedMU.</summary>
        public Decimal? ExpandedMultiplier { get; }

        /// <summary>Deterministic description of the agreed parameters for dcc:convention.</summary>
        public String Convention { get; }

        /// <summary>Choose fixed limits or apply a multiplier to expanded uncertainties on simple limits.
        /// Non-binary acceptance limits must lie within tolerance.</summary>
        public DCCDecisionRule(DCCConformity limits, DSIUnit unit, DCCDecisionMode mode = DCCDecisionMode.Binary,
                               Decimal? expandedMultiplier = null)
        {
            ArgumentNullException.ThrowIfNull(limits);
            ArgumentNullException.ThrowIfNull(unit);
            var t = limits.Tolerance;
            var a = limits.Acceptance;
            if (expandedMultiplier.HasValue && t != a)
                throw new ArgumentException("Cannot combine fixed and reading-dependent guards.");
            if (mode == DCCDecisionMode.NonBinary && (a.Lower < t.Lower || a.Upper > t.Upper || expandedMultiplier < 0))
                throw new ArgumentException("Non-binary guards must be non-negative.");
            Limits = limits;
            Unit = unit;
            Mode = mode;
            ExpandedMultiplier = expandedMultiplier;
            var token = mode switch {
                DCCDecisionMode.Binary => "binary",
                DCCDecisionMode.NonBinary => "nonBinary",
                DCCDecisionMode.PassOnly => "passOnly",
                DCCDecisionMode.FailOnly => "failOnly",
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
            static String Number(Decimal? x) => x?.ToString("0.############################", CultureInfo.InvariantCulture) ?? "*";
            static String Interval(DCCConformityLimits l) => $"[{Number(l.Lower)},{Number(l.Upper)}]";
            var guard = expandedMultiplier.HasValue ? $"w={Number(expandedMultiplier)}*U" : $"AL={Interval(a)}";
            Convention = $"DCC-Decision/1 {token} TL={Interval(t)} {guard} unit={unit.Text}";
        }

        /// <summary>Resolve the binary limits for this reading, also usable for JCGM 106 risk calculations.</summary>
        public DCCConformity LimitsFor(DSIReal reading)
        {
            ArgumentNullException.ThrowIfNull(reading);
            if (reading.Unit.Text != Unit.Text) throw new ArgumentException("Reading and limit units differ.");
            if (ExpandedMultiplier is not { } r) return Limits;
            if (reading.Uncertainty is not DSIExpandedMU mu || mu.ValueExpandedMU < 0)
                throw new ArgumentException("A reading-dependent guard requires non-negative expandedMU.");
            var width = r * mu.ValueExpandedMU;
            if (DCCGum.Scaled(width) * BigInteger.Pow(10, 28) != DCCGum.Scaled(r) * DCCGum.Scaled(mu.ValueExpandedMU))
                throw new OverflowException("Guard width exceeds Decimal precision.");
            return DCCConformity.Guarded(Limits.Tolerance, width);
        }

        /// <summary>Report a DCC status. For a positive non-binary guard the inner and tolerance edges
        /// are conditionalPass and the outer edge is conditionalFail. Zero-width edges are inclusive.</summary>
        public DCCConformityStatus Decide(DSIReal reading)
        {
            var rule = LimitsFor(reading);
            var x = reading.Value;
            var a = rule.Acceptance;
            if (Mode != DCCDecisionMode.NonBinary)
                return a.Contains(x)
                    ? Mode == DCCDecisionMode.FailOnly ? DCCConformityStatus.NoFail : DCCConformityStatus.Pass
                    : Mode == DCCDecisionMode.PassOnly ? DCCConformityStatus.NoPass : DCCConformityStatus.Fail;

            var t = rule.Tolerance;
            if (t.Contains(x))
            {
                var conditional = (a.Lower > t.Lower && x <= a.Lower) || (a.Upper < t.Upper && x >= a.Upper);
                return conditional ? DCCConformityStatus.ConditionalPass : DCCConformityStatus.Pass;
            }
            // Compare distances without rounding a mirrored outer edge to Decimal.
            var lower = x < t.Lower;
            var edge = (lower ? t.Lower : t.Upper)!.Value;
            var inner = (lower ? a.Lower : a.Upper)!.Value;
            var distance = BigInteger.Abs(DCCGum.Scaled(x) - DCCGum.Scaled(edge));
            return distance <= BigInteger.Abs(DCCGum.Scaled(inner) - DCCGum.Scaled(edge))
                ? DCCConformityStatus.ConditionalFail : DCCConformityStatus.Fail;
        }

        /// <summary>Link one status per identified scalar quantity in input order. A singleton uses dcc:conformity.</summary>
        public DCCStatementMetaData CreateStatement(IEnumerable<DCCQuantity> quantities)
        {
            ArgumentNullException.ThrowIfNull(quantities);
            var ids = new List<String>();
            var seen = new HashSet<String>(StringComparer.Ordinal);
            var statuses = new List<DCCConformityStatus>();
            foreach (var q in quantities)
            {
                var id = q.References?.Id;
                if (String.IsNullOrWhiteSpace(id) || !seen.Add(id) || q.Value.DSIQuantityValue is not DSIReal reading)
                    throw new ArgumentException("Expected uniquely identified D-SI real quantities.");
                ids.Add(id);
                statuses.Add(Decide(reading));
            }
            if (ids.Count == 0) throw new ArgumentException("Expected at least one quantity.");
            return new(Convention: Convention, References: new(refIds: ids),
                       Conformity: ids.Count == 1 ? statuses[0] : null,
                       ConformityXmlList: ids.Count > 1 ? statuses.ToArray() : null);
        }

        /// <summary>Recompute the statement with the agreed rule and independently selected quantities.
        /// Invalid inputs throw. A mismatched convention, reference order, shape or decision returns false.</summary>
        public Boolean Matches(DCCStatementMetaData statement, IEnumerable<DCCQuantity> quantities)
        {
            ArgumentNullException.ThrowIfNull(statement);
            var expected = CreateStatement(quantities);
            return statement.Convention == Convention &&
                   statement.References?.RefIds.SequenceEqual(expected.References!.RefIds) == true &&
                   statement.Conformity == expected.Conformity &&
                   (expected.ConformityXmlList is null
                       ? statement.ConformityXmlList is null
                       : statement.ConformityXmlList?.SequenceEqual(expected.ConformityXmlList) == true);
        }
    }

}
