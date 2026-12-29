using System.Globalization;
using System.Numerics;
using static org.GraphDefined.Vanaheimr.DCC.DCCGum;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>A closed specification or acceptance region in at least two ordered coordinates.</summary>
    public sealed class DCCJointRegion
    {
        private readonly Func<IReadOnlyList<Decimal>, Boolean> contains;

        /// <summary>Number of coordinates per observation.</summary>
        public Int32 Dimension { get; }

        /// <summary>Canonical description for the local DCC joint decision convention.</summary>
        public String Description { get; }

        private DCCJointRegion(Int32 dimension, String description, Func<IReadOnlyList<Decimal>, Boolean> test)
        {
            Dimension = dimension;
            Description = description;
            contains = test;
        }

        private static String Number(Decimal? x) => x?.ToString("0.############################", CultureInfo.InvariantCulture) ?? "*";

        /// <summary>Cartesian product of inclusive one-sided or two-sided intervals.</summary>
        public static DCCJointRegion Box(IReadOnlyList<DCCConformityLimits> limits)
        {
            ArgumentNullException.ThrowIfNull(limits);
            DCCSimulationLimits.Dimension(limits.Count);
            if (limits.Count < 2) throw new ArgumentException("Expected at least two coordinates.");
            var axes = limits.Select(l => new DCCConformity(l).Tolerance).ToArray();
            var text = String.Join(",", axes.Select(a => $"[{Number(a.Lower)},{Number(a.Upper)}]"));
            return new(axes.Length, $"box({text})", x => {
                for (var i = 0; i < axes.Length; i++) if (!axes[i].Contains(x[i])) return false;
                return true;
            });
        }

        /// <summary>Ellipsoid about a center with PSD shape in coordinate product units and positive radius.
        /// A singular shape requires membership in the affine support as well as the distance bound.</summary>
        public static DCCJointRegion Ellipsoid(IReadOnlyList<Decimal> center, IReadOnlyList<IReadOnlyList<Decimal>> shape,
                                               Decimal radius = 1m)
        {
            ArgumentNullException.ThrowIfNull(center);
            ArgumentNullException.ThrowIfNull(shape);
            var n = center.Count;
            DCCSimulationLimits.Dimension(n);
            if (n < 2 || radius <= 0 || shape.Count != n || shape.Any(row => row is null || row.Count != n))
                throw new ArgumentException("Expected a positive radius and matching square shape.");
            var matrix = new BigInteger[n, n];
            var origin = center.Select(Scaled).ToArray();
            for (var i = 0; i < n; i++)
                for (var j = 0; j < n; j++)
                {
                    if (shape[i][j] != shape[j][i]) throw new ArgumentException("Asymmetric shape.");
                    matrix[i, j] = Scaled(shape[i][j]);
                }
            if (DCCMonteCarlo.Factor(matrix) < 0) throw new ArgumentException("Indefinite shape.");
            var scale = Scaled(1m);
            var bound = BigInteger.Pow(Scaled(radius), 2);
            static String Row(IReadOnlyList<Decimal> v) => "[" + String.Join(",", v.Select(x => Number(x))) + "]";
            var text = $"ellipsoid({Row(center)},[{String.Join(",", shape.Select(Row))}],{Number(radius)})";
            return new(n, text, x => {
                var delta = new BigInteger[n];
                for (var i = 0; i < n; i++) delta[i] = Scaled(x[i]) - origin[i];
                var q = DCCMonteCarlo.Score(delta, matrix, [], DSIRegionKind.Ellipsoidal);
                return !q.D.IsZero && q.N * scale <= q.D * bound;
            });
        }

        /// <summary>Test membership without rounding the coordinates or inverting the shape matrix.</summary>
        public Boolean Contains(IReadOnlyList<Decimal> point)
        {
            ArgumentNullException.ThrowIfNull(point);
            if (point.Count != Dimension) throw new ArgumentException("Wrong vector dimension.");
            return contains(point);
        }
    }

    /// <summary>Joint sample counts and item risks for the decision on the measured vector.</summary>
    public sealed class DCCJointAssessment
    {
        /// <summary>Number of complete posterior vectors.</summary>
        public Int64 Trials { get; }

        /// <summary>Vectors inside the entire tolerance region.</summary>
        public Int64 ConformingTrials { get; }

        /// <summary>Binary acceptance and estimated probabilities for the item.</summary>
        public DCCConformityResult Result { get; }

        internal DCCJointAssessment(Int64 trials, Int64 conforming, Boolean accepted)
        {
            if (trials == 0) throw new ArgumentException("Expected at least one posterior vector.");
            Trials = trials;
            ConformingTrials = conforming;
            Result = new(accepted, DCCConformity.Probability(conforming, trials));
        }

        /// <summary>Compare the empirical fraction before rounding. This is not a statistical confidence bound.</summary>
        public Boolean MeetsProbability(Decimal minimum)
        {
            if (minimum is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(minimum));
            return ConformingTrials * Scaled(1m) >= Trials * Scaled(minimum);
        }
    }

    /// <summary>Joint conformity of an ordered vector of properties. Each sample represents one complete realization.</summary>
    public sealed class DCCJointConformity
    {
        private readonly DSIUnit[] axes;

        /// <summary>Region for property values.</summary>
        public DCCJointRegion Tolerance { get; }

        /// <summary>Region for measured vectors.</summary>
        public DCCJointRegion Acceptance { get; }

        /// <summary>Local convention for one joint pass/fail statement.</summary>
        public String Convention { get; }

        /// <summary>Use the tolerance region for acceptance unless another region is supplied.</summary>
        public DCCJointConformity(IReadOnlyList<DSIUnit> units, DCCJointRegion tolerance, DCCJointRegion? acceptance = null)
        {
            ArgumentNullException.ThrowIfNull(units);
            ArgumentNullException.ThrowIfNull(tolerance);
            axes = units.ToArray();
            Tolerance = tolerance;
            Acceptance = acceptance ?? tolerance;
            if (axes.Length != tolerance.Dimension || axes.Length != Acceptance.Dimension || axes.Any(x => x is null))
                throw new ArgumentException("Expected one unit per coordinate and matching regions.");
            Convention = $"DCC-Joint/1 T={Tolerance.Description} A={Acceptance.Description} units=[{String.Join(",", axes.Select(u => u.Text))}]";
        }

        /// <summary>Estimate the joint posterior probability from paired samples, preserving dependence.</summary>
        public DCCJointAssessment AssessSamples(IReadOnlyList<Decimal> measured, IEnumerable<IReadOnlyList<Decimal>> samples, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(samples);
            var accepted = Acceptance.Contains(measured);
            Int64 total = 0, conforming = 0;
            foreach (var row in DCCSimulationLimits.Samples(samples, limits, axes.Length))
            {
                total++;
                if (Tolerance.Contains(row)) conforming++;
            }
            return new(total, conforming, accepted);
        }

        /// <summary>Evaluate a vector model once per trial with a reproducible simulation stream.</summary>
        public DCCJointAssessment AssessMonteCarlo(IReadOnlyList<Decimal> measured,
            Func<DCCMonteCarloSampler, IReadOnlyList<Decimal>> model, Int32 trials, UInt64 seed, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
            DCCSimulationLimits.Check(trials, limits, axes.Length);
            var rng = new DCCMonteCarloSampler(seed);
            return AssessSamples(measured, Enumerable.Range(0, trials).Select(_ => model(rng)), limits);
        }

        private Func<DCCMonteCarloSampler, Decimal[]> Normal(IReadOnlyList<Decimal> means, DSICovarianceMatrix covariance)
        {
            ArgumentNullException.ThrowIfNull(covariance);
            if (covariance.Dimension != axes.Length) throw new ArgumentException("Wrong covariance dimension.");
            for (var i = 0; i < axes.Length; i++)
            {
                if (!DCCMonteCarloJointResult.IsSimpleCoordinate(axes[i]))
                    throw new ArgumentException("Expected simple coordinate units.");
                var u = axes[i].Text;
                if (covariance.Columns[i][i].Unit?.Text != (u == @"\one" ? u : u + @"\tothe{2}"))
                    throw new ArgumentException("Covariance diagonal and coordinate units differ.");
            }
            return DCCMonteCarlo.MultivariateNormal(means, covariance);
        }

        /// <summary>Simulate a Gaussian posterior with a D-SI covariance, including singular matrices.</summary>
        public DCCJointAssessment AssessNormal(IReadOnlyList<Decimal> measured, IReadOnlyList<Decimal> means,
            DSICovarianceMatrix covariance, Int32 trials, UInt64 seed, DCCSimulationLimits? limits = null)
        {
            DCCSimulationLimits.Check(trials, limits, axes.Length);
            return AssessMonteCarlo(measured, Normal(means, covariance), trials, seed, limits);
        }

        /// <summary>Simulate a Gaussian posterior with standard uncertainties and a validated correlation matrix.</summary>
        public DCCJointAssessment AssessCorrelatedNormal(IReadOnlyList<Decimal> measured, IReadOnlyList<Decimal> means,
            IReadOnlyList<Decimal> uncertainties, IReadOnlyList<IReadOnlyList<Decimal>> correlations, Int32 trials, UInt64 seed, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(means);
            DCCSimulationLimits.Check(trials, limits, axes.Length);
            var r = ValidateCorrelations(uncertainties, correlations);
            if (means.Count != axes.Length || r.Dimension != axes.Length) throw new ArgumentException("Wrong input dimension.");
            var draw = DCCMonteCarlo.MultivariateNormal(new Decimal[axes.Length], r);
            return AssessMonteCarlo(measured, rng => {
                var z = draw(rng);
                for (var i = 0; i < z.Length; i++) z[i] = means[i] + uncertainties[i] * z[i];
                return z;
            }, trials, seed, limits);
        }

        /// <summary>Estimate unconditional risks over paired true and measured vectors.</summary>
        public DCCGlobalRisks GlobalSamples(IEnumerable<(IReadOnlyList<Decimal> Property, IReadOnlyList<Decimal> Measured)> pairs, DCCSimulationLimits? limits = null)
        {
            ArgumentNullException.ThrowIfNull(pairs);
            Int64 total = 0, conforming = 0, accepted = 0, consumer = 0, producer = 0;
            foreach (var (property, measured) in DCCSimulationLimits.Samples(pairs, limits, axes.Length, paired: true))
            {
                var c = Tolerance.Contains(property);
                var a = Acceptance.Contains(measured);
                total++;
                if (c) conforming++;
                if (a) accepted++;
                if (a && !c) consumer++;
                if (c && !a) producer++;
            }
            if (total == 0) throw new ArgumentException("Expected paired vectors.");
            Decimal P(Int64 count) => DCCConformity.Probability(count, total);
            return new(P(conforming), P(accepted), P(consumer), P(producer));
        }

        /// <summary>Gaussian process with independent additive Gaussian measurement errors.
        /// Each covariance can have correlated components. Bias is measured minus true.</summary>
        public DCCGlobalRisks GlobalNormal(IReadOnlyList<Decimal> means, DSICovarianceMatrix process,
            DSICovarianceMatrix measurement, Int32 trials, UInt64 seed, IReadOnlyList<Decimal>? bias = null, DCCSimulationLimits? limits = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
            DCCSimulationLimits.Check(trials, limits, axes.Length, paired: true);
            var property = Normal(means, process);
            var error = Normal(bias ?? new Decimal[axes.Length], measurement);
            var rng = new DCCMonteCarloSampler(seed);
            IEnumerable<(IReadOnlyList<Decimal>, IReadOnlyList<Decimal>)> Pairs()
            {
                for (var t = 0; t < trials; t++)
                {
                    var x = property(rng);
                    var y = error(rng);
                    for (var i = 0; i < x.Length; i++) y[i] += x[i];
                    yield return (x, y);
                }
            }
            return GlobalSamples(Pairs(), limits);
        }

        /// <summary>Issue one aggregate status referencing every identified scalar quantity in axis order.</summary>
        public DCCStatementMetaData CreateStatement(IReadOnlyList<DCCQuantity> quantities)
        {
            ArgumentNullException.ThrowIfNull(quantities);
            if (quantities.Count != axes.Length) throw new ArgumentException("Expected one quantity per coordinate.");
            var values = new Decimal[axes.Length];
            var ids = new String[axes.Length];
            var seen = new HashSet<String>(StringComparer.Ordinal);
            for (var i = 0; i < axes.Length; i++)
            {
                var q = quantities[i];
                var id = q.References?.Id;
                if (String.IsNullOrWhiteSpace(id) || !seen.Add(id) || q.Value.DSIQuantityValue is not DSIReal r ||
                    r.Unit.Text != axes[i].Text) throw new ArgumentException("Expected distinct IDs and matching D-SI real units.");
                ids[i] = id;
                values[i] = r.Value;
            }
            return new(Convention: Convention, References: new(refIds: ids),
                       Conformity: Acceptance.Contains(values) ? DCCConformityStatus.Pass : DCCConformityStatus.Fail);
        }

        /// <summary>Recompute the aggregate decision and verify the convention, status and ordered IDs.</summary>
        public Boolean Matches(DCCStatementMetaData statement, IReadOnlyList<DCCQuantity> quantities)
        {
            ArgumentNullException.ThrowIfNull(statement);
            var expected = CreateStatement(quantities);
            return statement.Convention == Convention && statement.Conformity == expected.Conformity &&
                   statement.ConformityXmlList is null &&
                   statement.References?.RefIds.SequenceEqual(expected.References!.RefIds) == true;
        }
    }

}
