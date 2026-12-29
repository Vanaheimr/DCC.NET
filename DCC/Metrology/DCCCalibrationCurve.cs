using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// A single certified calibration point pairing a reference standard value with the Device-Under-Test (DUT)
    /// indicated value and its GUM expanded measurement uncertainty.
    /// </summary>
    /// <param name="ReferenceValue">The certified conventional true / reference quantity value (expressed in the curve's unit and SI prefix).</param>
    /// <param name="IndicatedValue">The quantity value indicated by the Device Under Test (expressed in the curve's unit and SI prefix).</param>
    /// <param name="ExpandedUncertainty">The non-negative expanded calibration uncertainty <c>U</c> at this point (default <c>0</c>).</param>
    /// <param name="CoverageFactor">The positive coverage factor <c>k</c> associated with <paramref name="ExpandedUncertainty"/> (default <c>2</c>).</param>
    public readonly record struct DCCCalibrationPoint(
        Decimal ReferenceValue,
        Decimal IndicatedValue,
        Decimal ExpandedUncertainty = 0m,
        Decimal CoverageFactor      = 2m)
    {
        /// <summary>
        /// Gets the systematic measurement error of indication per VIM 2.17 (<c>IndicatedValue - ReferenceValue</c>).
        /// </summary>
        public Decimal SystematicError
            => IndicatedValue - ReferenceValue;

        /// <summary>
        /// Gets the additive calibration correction per VIM 2.53 (<c>ReferenceValue - IndicatedValue = -SystematicError</c>).
        /// </summary>
        public Decimal Correction
            => ReferenceValue - IndicatedValue;

        /// <summary>
        /// Gets the standard measurement uncertainty <c>u = U / k</c>.
        /// </summary>
        public Decimal StandardUncertainty
            => CoverageFactor > 0m ? ExpandedUncertainty / CoverageFactor : ExpandedUncertainty;
    }

    /// <summary>
    /// Result of evaluating a live <see cref="MetrologicalValue"/> reading (e.g. decoded from CBOR Tag <c>44252</c>)
    /// against a certified <see cref="DCCCalibrationCurve"/>.
    /// All scalar quantities are expressed in the same unit and SI prefix as <see cref="RawIndicatedReading"/>
    /// and <see cref="CorrectedValue"/> (<c>RawIndicatedReading.Value + AppliedCorrection == CorrectedValue.Value</c>).
    /// </summary>
    /// <param name="RawIndicatedReading">The original uncompensated live reading from the measuring instrument.</param>
    /// <param name="CorrectedValue">The compensated <see cref="MetrologicalValue"/> carrying <see cref="CombinedExpandedUncertainty"/>.</param>
    /// <param name="AppliedCorrection">The interpolated additive correction (<c>-EstimatedSystematicError</c>).</param>
    /// <param name="EstimatedSystematicError">The interpolated systematic error of indication (<c>Indicated - Reference</c>).</param>
    /// <param name="InterpolatedExpandedUncertainty">The expanded calibration uncertainty <c>U_cal</c> interpolated from the DCC curve alone.</param>
    /// <param name="CombinedExpandedUncertainty">The expanded uncertainty of the corrected reading, including live uncertainty and any specified cross terms.</param>
    /// <param name="CoverageFactor">The coverage factor <c>k</c> used for <see cref="CombinedExpandedUncertainty"/>.</param>
    /// <param name="IsExtrapolated"><c>true</c> if the reading fell outside the certified calibration range and linear extrapolation was permitted; <c>false</c> if interpolated within range.</param>
    public sealed record DCCCalibrationEvaluation(
        MetrologicalValue RawIndicatedReading,
        MetrologicalValue CorrectedValue,
        Decimal           AppliedCorrection,
        Decimal           EstimatedSystematicError,
        Decimal           InterpolatedExpandedUncertainty,
        Decimal           CombinedExpandedUncertainty,
        Decimal           CoverageFactor,
        Boolean           IsExtrapolated);

    /// <summary>
    /// Result of an ISO/IEC 17025 / ILAC-G8 / German Calibration Law (MessEV / Eichrecht) conformity assessment
    /// against a Maximum Permissible Error (MPE / Verkehrsfehlergrenze).
    /// </summary>
    /// <param name="IsCompliant"><c>true</c> when <c>|MeasuredError| &lt;= GuardBandedLimit</c> (and <see cref="GuardBandedLimit"/> is non-negative).</param>
    /// <param name="MeasuredError">The signed measurement error (<c>Indicated - Reference</c>) expressed in the target unit and SI prefix.</param>
    /// <param name="MaximumPermissibleError">The positive absolute Maximum Permissible Error (<c>MPE</c>) limit.</param>
    /// <param name="ExpandedUncertainty">The combined expanded measurement uncertainty <c>U</c>.</param>
    /// <param name="GuardBandedLimit">The effective acceptance limit (<c>MPE - U</c> under strict guard-banded acceptance, or <c>MPE</c> under simple acceptance / shared risk).</param>
    public sealed record DCCMpeConformityResult(
        Boolean IsCompliant,
        Decimal MeasuredError,
        Decimal MaximumPermissibleError,
        Decimal ExpandedUncertainty,
        Decimal GuardBandedLimit);

    /// <summary>
    /// Piecewise-linear multi-point calibration curve extracted from a PTB Digital Calibration Certificate (DCC v3.4.0 / D-SI v2.3.0),
    /// bridging certified calibration tables (<see cref="DSIRealListXmlList"/> / <see cref="DSIRealList"/>) with live
    /// <c>MetrologicalCBOR.NET</c> <see cref="MetrologicalValue"/> telemetry (CBOR Tag <c>44252</c>).
    /// </summary>
    public sealed class DCCCalibrationCurve
    {
        /// <summary>Gets the physical unit of measure shared by all points on this calibration curve.</summary>
        public UnitExpression Unit { get; }

        /// <summary>Gets the SI prefix in which <see cref="Points"/> are stored.</summary>
        public SIPrefix Prefix { get; }

        /// <summary>Gets the certified calibration points sorted strictly ascending by <see cref="DCCCalibrationPoint.IndicatedValue"/>.</summary>
        public IReadOnlyList<DCCCalibrationPoint> Points { get; }

        /// <summary>Gets the lowest certified indicated value on this curve (in <see cref="Prefix"/> <see cref="Unit"/>).</summary>
        public Decimal MinimumIndicatedValue
            => Points[0].IndicatedValue;

        /// <summary>Gets the highest certified indicated value on this curve (in <see cref="Prefix"/> <see cref="Unit"/>).</summary>
        public Decimal MaximumIndicatedValue
            => Points[^1].IndicatedValue;

        /// <summary>
        /// Creates a validated <see cref="DCCCalibrationCurve"/> from at least two calibration points.
        /// Input points are automatically sorted ascending by <see cref="DCCCalibrationPoint.IndicatedValue"/>.
        /// </summary>
        public DCCCalibrationCurve(UnitExpression                   unit,
                                   SIPrefix                         prefix,
                                   IEnumerable<DCCCalibrationPoint> points)
        {
            if (unit.Factors.Count == 0)
                throw new ArgumentException("Calibration curve unit must not be empty.", nameof(unit));

            ArgumentNullException.ThrowIfNull(points);

            var sorted = DCCSimulationLimits.Samples(points).OrderBy(p => p.IndicatedValue).ToArray();
            if (sorted.Length < 2)
                throw new ArgumentException("A piecewise-linear calibration curve requires at least 2 calibration points.", nameof(points));

            for (var i = 0; i < sorted.Length; i++)
            {
                if (sorted[i].ExpandedUncertainty < 0m)
                    throw new ArgumentOutOfRangeException(nameof(points), $"Calibration point #{i + 1} has a negative ExpandedUncertainty ({sorted[i].ExpandedUncertainty}).");

                if (sorted[i].CoverageFactor <= 0m)
                    throw new ArgumentOutOfRangeException(nameof(points), $"Calibration point #{i + 1} must have a positive CoverageFactor ({sorted[i].CoverageFactor}).");

                if (i > 0 && sorted[i].IndicatedValue <= sorted[i - 1].IndicatedValue)
                {
                    throw new ArgumentException(
                        $"Calibration curve IndicatedValue entries must be strictly monotonic; duplicate value {sorted[i].IndicatedValue} detected.",
                        nameof(points));
                }
            }

            Unit   = unit;
            Prefix = prefix;
            Points = sorted;
        }

        /// <summary>
        /// Builds a <see cref="DCCCalibrationCurve"/> from parallel <see cref="MetrologicalValue"/> vectors of reference
        /// standard readings and Device-Under-Test (DUT) indicated readings, automatically normalizing differing SI prefixes
        /// and combining reference + DUT uncertainties per GUM.
        /// </summary>
        public static DCCCalibrationCurve FromMetrologicalVectors(IReadOnlyList<MetrologicalValue> referencePoints,
                                                                  IReadOnlyList<MetrologicalValue> indicatedPoints)
        {
            ArgumentNullException.ThrowIfNull(referencePoints);
            ArgumentNullException.ThrowIfNull(indicatedPoints);

            DCCSimulationLimits.Check(referencePoints.Count, null, paired: true);
            if (referencePoints.Count != indicatedPoints.Count)
                throw new ArgumentException($"Reference vector count ({referencePoints.Count}) must match indicated vector count ({indicatedPoints.Count}).");

            if (referencePoints.Count < 2)
                throw new ArgumentException("At least 2 calibration points are required to build a DCCCalibrationCurve.", nameof(referencePoints));

            var firstRef = referencePoints[0];
            if (firstRef.IsEmpty)
                throw new ArgumentException("Calibration points must carry a valid unit of measure.", nameof(referencePoints));

            var targetUnit   = firstRef.Unit;
            var targetPrefix = firstRef.Prefix;
            var points       = new DCCCalibrationPoint[referencePoints.Count];

            for (var i = 0; i < referencePoints.Count; i++)
            {
                var r = referencePoints[i];
                var d = indicatedPoints[i];

                if (r.IsEmpty || d.IsEmpty)
                    throw new ArgumentException($"Calibration point #{i + 1} has an empty unit of measure.");

                if (r.Unit != targetUnit || d.Unit != targetUnit)
                    throw new ArgumentException($"Unit mismatch at calibration point #{i + 1}: expected '{targetUnit}', found reference '{r.Unit}' and indicated '{d.Unit}'.");

                var refScaled = ScaleToPrefix(r.Value, r.Prefix, targetPrefix);
                var indScaled = ScaleToPrefix(d.Value, d.Prefix, targetPrefix);

                var (expandedU, k) = CombinePointUncertainties(r, d, targetPrefix);
                points[i] = new DCCCalibrationPoint(refScaled, indScaled, expandedU, k);
            }

            return new DCCCalibrationCurve(targetUnit, targetPrefix, points);
        }

        /// <summary>
        /// Builds a <see cref="DCCCalibrationCurve"/> directly from a pair of D-SI v2.3.0 compact vector tables
        /// (<c>&lt;si:realListXMLList&gt;</c>) representing the reference standard and the DUT indication.
        /// </summary>
        public static DCCCalibrationCurve FromDSIRealLists(DSIRealListXmlList referenceList,
                                                           DSIRealListXmlList indicatedList)
        {
            ArgumentNullException.ThrowIfNull(referenceList);
            ArgumentNullException.ThrowIfNull(indicatedList);

            DCCSimulationLimits.Check(referenceList.Values.Count, null);
            DCCSimulationLimits.Check(indicatedList.Values.Count, null);
            if (!referenceList.TryToMetrologicalValues(out var refValues, allowStandardUncertaintyFallback: true))
                throw new ArgumentException("Could not convert reference DSIRealListXmlList into MetrologicalValue points.", nameof(referenceList));

            if (!indicatedList.TryToMetrologicalValues(out var indValues, allowStandardUncertaintyFallback: true))
                throw new ArgumentException("Could not convert indicated DSIRealListXmlList into MetrologicalValue points.", nameof(indicatedList));

            return FromMetrologicalVectors(refValues, indValues);
        }

        /// <summary>
        /// Builds a <see cref="DCCCalibrationCurve"/> from a pair of structured D-SI v2.3.0 <see cref="DSIRealList"/> elements
        /// (<c>&lt;si:realList&gt;</c>) representing the reference standard and the DUT indication.
        /// </summary>
        public static DCCCalibrationCurve FromDSIRealLists(DSIRealList referenceList,
                                                           DSIRealList indicatedList)
        {
            ArgumentNullException.ThrowIfNull(referenceList);
            ArgumentNullException.ThrowIfNull(indicatedList);

            DCCSimulationLimits.Check(referenceList.Items.Count, null);
            DCCSimulationLimits.Check(indicatedList.Items.Count, null);
            var refValues = new MetrologicalValue[referenceList.Items.Count];
            for (var i = 0; i < referenceList.Items.Count; i++)
            {
                if (!referenceList.Items[i].TryToMetrologicalValue(out refValues[i], allowStandardUncertaintyFallback: true))
                    throw new ArgumentException($"Could not convert reference item #{i + 1} into a MetrologicalValue.", nameof(referenceList));
            }

            var indValues = new MetrologicalValue[indicatedList.Items.Count];
            for (var i = 0; i < indicatedList.Items.Count; i++)
            {
                if (!indicatedList.Items[i].TryToMetrologicalValue(out indValues[i], allowStandardUncertaintyFallback: true))
                    throw new ArgumentException($"Could not convert indicated item #{i + 1} into a MetrologicalValue.", nameof(indicatedList));
            }

            return FromMetrologicalVectors(refValues, indValues);
        }

        /// <summary>
        /// Evaluates a live <see cref="MetrologicalValue"/> reading (e.g. received via CBOR Tag <c>44252</c>) against
        /// this calibration curve using piecewise-linear interpolation of both systematic error correction and expanded uncertainty.
        /// </summary>
        /// <param name="liveIndicatedReading">The uncompensated live reading from the calibrated instrument.</param>
        /// <param name="allowExtrapolation">
        /// If <c>false</c> (the metrologically safe default), throws <see cref="ArgumentOutOfRangeException"/> when
        /// <paramref name="liveIndicatedReading"/> lies outside <c>[MinimumIndicatedValue, MaximumIndicatedValue]</c>.
        /// If <c>true</c>, linearly extrapolates from the nearest boundary segment and sets <see cref="DCCCalibrationEvaluation.IsExtrapolated"/> to <c>true</c>.
        /// </param>
        public DCCCalibrationEvaluation Evaluate(MetrologicalValue liveIndicatedReading,
                                                 Boolean           allowExtrapolation = false)
            => EvaluateCore(liveIndicatedReading, allowExtrapolation, null, 2m);

        /// <summary>
        /// Propagate correlated point corrections (sorted by indication) followed by the live reading.
        /// Indication knots are fixed. At an interior knot use the segment on its right.
        /// </summary>
        public DCCCalibrationEvaluation EvaluateCorrelated(MetrologicalValue liveIndicatedReading,
                                                           IReadOnlyList<IReadOnlyList<Decimal>> correlations,
                                                           Decimal coverageFactor = 2m, Boolean allowExtrapolation = false)
            => EvaluateCore(liveIndicatedReading, allowExtrapolation,
                            correlations ?? throw new ArgumentNullException(nameof(correlations)), coverageFactor);

        private DCCCalibrationEvaluation EvaluateCore(MetrologicalValue liveIndicatedReading, Boolean allowExtrapolation,
                                                      IReadOnlyList<IReadOnlyList<Decimal>>? correlations, Decimal coverageFactor)
        {
            if (liveIndicatedReading.IsEmpty)
                throw new ArgumentException("Cannot evaluate an empty MetrologicalValue without a unit of measure.", nameof(liveIndicatedReading));

            if (liveIndicatedReading.Unit != Unit)
                throw new ArgumentException($"Live reading unit '{liveIndicatedReading.Unit}' does not match calibration curve unit '{Unit}'.", nameof(liveIndicatedReading));

            // 1. Scale live reading into the curve's SI prefix for exact segment lookup & interpolation
            var xCurve         = ScaleToPrefix(liveIndicatedReading.Value, liveIndicatedReading.Prefix, Prefix);
            var isExtrapolated = xCurve < MinimumIndicatedValue || xCurve > MaximumIndicatedValue;

            if (isExtrapolated && !allowExtrapolation)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(liveIndicatedReading),
                    $"Live reading {xCurve} (in curve prefix '{Prefix.Symbol}') lies outside the certified calibration range [{MinimumIndicatedValue}, {MaximumIndicatedValue}].");
            }

            // 2. Locate bounding segment [p0, p1]
            var segIndex = FindSegmentIndex(xCurve);
            if (correlations is not null && segIndex + 2 < Points.Count && xCurve == Points[segIndex + 1].IndicatedValue)
                segIndex++;
            var p0       = Points[segIndex];
            var p1       = Points[segIndex + 1];

            var span   = p1.IndicatedValue - p0.IndicatedValue;
            var offset = xCurve - p0.IndicatedValue;

            // Piecewise-linear interpolation of correction, systematic error, and calibration uncertainty in curve prefix
            var correctionInCurvePrefix = correlations is null
                ? p0.Correction + offset / span * (p1.Correction - p0.Correction)
                : DCCGum.Interpolate(p0.Correction, p1.Correction, offset, span);
            var outPrefix         = liveIndicatedReading.Prefix;
            var appliedCorrection = ScaleToPrefix(correctionInCurvePrefix, Prefix, outPrefix);
            var systematicError   = -appliedCorrection;

            Decimal kCal, interpExpandedU, combinedExpandedU;
            if (correlations is not null)
            {
                kCal = coverageFactor;
                var inputs = Points.Select(p => ScaleToPrefix(p.StandardUncertainty, Prefix, outPrefix))
                                   .Append(liveIndicatedReading.Uncertainty?.StandardUncertainty ?? 0m).ToArray();
                var model = DCCGum.FromCorrelations(inputs, correlations);
                // y = x + C(x). The live derivative is the slope of the reference chord.
                var weights = new Decimal[Points.Count + 1];
                weights[segIndex]     = p1.IndicatedValue - xCurve;
                weights[segIndex + 1] = xCurve - p0.IndicatedValue;
                var corrected = (Decimal[]) weights.Clone();
                corrected[^1] = p1.ReferenceValue - p0.ReferenceValue;
                var moments = model.Moments([weights, corrected], kCal);
                interpExpandedU   = DCCGum.Root(moments[0, 0], kCal, span);
                combinedExpandedU = DCCGum.Root(moments[1, 1], kCal, span);
            }
            else
            {
                // Preserve the original linear interpolation of standard uncertainty.
                var t = offset / span;
                var sameK = p0.CoverageFactor == p1.CoverageFactor;
                kCal = sameK ? p0.CoverageFactor : 2m;
                var u = p0.StandardUncertainty + t * (p1.StandardUncertainty - p0.StandardUncertainty);
                var expanded = sameK ? p0.ExpandedUncertainty + t * (p1.ExpandedUncertainty - p0.ExpandedUncertainty)
                                     : u * kCal;
                if (expanded < 0m) expanded = u = 0m;
                interpExpandedU = ScaleToPrefix(expanded, Prefix, outPrefix);
                combinedExpandedU = interpExpandedU;
                if (liveIndicatedReading.Uncertainty is { Value: > 0m } liveMu)
                {
                    var uCal = ScaleToPrefix(u, Prefix, outPrefix);
                    var uLive = liveMu.StandardUncertainty;
                    combinedExpandedU = DecimalSqrt(uCal * uCal + uLive * uLive) * kCal;
                }
            }

            var correctedScalar = liveIndicatedReading.Value + appliedCorrection;
            MeasurementUncertainty? outUncertainty = correlations is not null || combinedExpandedU > 0m || liveIndicatedReading.Uncertainty.HasValue
                ? new MeasurementUncertainty(
                    Value:               combinedExpandedU,
                    CoverageFactor:      kCal,
                    CoverageProbability: correlations is null && kCal == 2m ? 0.95 : null,
                    Distribution:        correlations is null ? UncertaintyDistribution.Normal : UncertaintyDistribution.Unspecified)
                : null;

            var correctedMv = new MetrologicalValue(correctedScalar, Unit, outPrefix, outUncertainty);

            return new DCCCalibrationEvaluation(
                RawIndicatedReading:             liveIndicatedReading,
                CorrectedValue:                  correctedMv,
                AppliedCorrection:               appliedCorrection,
                EstimatedSystematicError:        systematicError,
                InterpolatedExpandedUncertainty: interpExpandedU,
                CombinedExpandedUncertainty:     combinedExpandedU,
                CoverageFactor:                  kCal,
                IsExtrapolated:                  isExtrapolated);
        }

        /// <summary>
        /// Evaluates whether the instrument's uncompensated systematic error at <paramref name="liveIndicatedReading"/>
        /// (as predicted by this DCC calibration curve) complies with a relative Maximum Permissible Error
        /// (e.g. German MessEV / Eichrecht traffic error limit of <c>2.0%</c> for DC EV charging meters).
        /// </summary>
        /// <param name="liveIndicatedReading">The operating point to check against the MPE limit.</param>
        /// <param name="relativeMpePercent">The positive relative MPE percentage (e.g. <c>1.0m</c> for <c>±1.0%</c>).</param>
        /// <param name="minimumAbsoluteMpe">Optional floor on the absolute MPE (expressed in <paramref name="liveIndicatedReading"/>'s prefix and unit).</param>
        /// <param name="includeExpandedUncertainty">
        /// If <c>true</c>, applies strict ISO/IEC 17025 / ILAC-G8 guard-banding (<c>|error| + U &lt;= MPE</c>).
        /// If <c>false</c>, applies simple acceptance / shared risk (<c>|error| &lt;= MPE</c>).
        /// </param>
        /// <param name="allowExtrapolation">Whether to allow linear extrapolation outside the calibrated range.</param>
        public DCCMpeConformityResult CheckConformityAtReading(MetrologicalValue liveIndicatedReading,
                                                               Decimal           relativeMpePercent,
                                                               Decimal           minimumAbsoluteMpe         = 0m,
                                                               Boolean           includeExpandedUncertainty = false,
                                                               Boolean           allowExtrapolation         = false)
        {
            if (relativeMpePercent <= 0m)
                throw new ArgumentOutOfRangeException(nameof(relativeMpePercent), "Relative MPE percentage must be positive.");

            if (minimumAbsoluteMpe < 0m)
                throw new ArgumentOutOfRangeException(nameof(minimumAbsoluteMpe), "Minimum absolute MPE cannot be negative.");

            var eval       = Evaluate(liveIndicatedReading, allowExtrapolation);
            var refAbs     = Math.Abs(eval.CorrectedValue.Value);
            var mpeLimit   = Math.Max(refAbs * (relativeMpePercent / 100m), minimumAbsoluteMpe);
            var guardLimit = includeExpandedUncertainty
                                 ? mpeLimit - eval.CombinedExpandedUncertainty
                                 : mpeLimit;

            var compliant = guardLimit >= 0m && Math.Abs(eval.EstimatedSystematicError) <= guardLimit;

            return new DCCMpeConformityResult(
                IsCompliant:             compliant,
                MeasuredError:           eval.EstimatedSystematicError,
                MaximumPermissibleError: mpeLimit,
                ExpandedUncertainty:     eval.CombinedExpandedUncertainty,
                GuardBandedLimit:        guardLimit);
        }

        /// <summary>
        /// Performs a direct conformity check comparing a live Device-Under-Test reading against a simultaneous
        /// reference standard reading under a relative Maximum Permissible Error (<c>MPE</c>) limit.
        /// </summary>
        public static DCCMpeConformityResult CheckMaximumPermissibleError(MetrologicalValue liveIndicatedReading,
                                                                          MetrologicalValue referenceReading,
                                                                          Decimal           relativeMpePercent,
                                                                          Decimal           minimumAbsoluteMpe         = 0m,
                                                                          Boolean           includeExpandedUncertainty = false,
                                                                          Decimal           coverageFactor             = 2m)
        {
            if (liveIndicatedReading.IsEmpty)
                throw new ArgumentException("Live reading must carry a unit of measure.", nameof(liveIndicatedReading));

            if (referenceReading.IsEmpty)
                throw new ArgumentException("Reference reading must carry a unit of measure.", nameof(referenceReading));

            if (liveIndicatedReading.Unit != referenceReading.Unit)
                throw new ArgumentException($"Unit mismatch between live reading ('{liveIndicatedReading.Unit}') and reference reading ('{referenceReading.Unit}').");

            if (relativeMpePercent <= 0m)
                throw new ArgumentOutOfRangeException(nameof(relativeMpePercent), "Relative MPE percentage must be positive.");

            if (minimumAbsoluteMpe < 0m)
                throw new ArgumentOutOfRangeException(nameof(minimumAbsoluteMpe), "Minimum absolute MPE cannot be negative.");

            if (coverageFactor <= 0m)
                throw new ArgumentOutOfRangeException(nameof(coverageFactor), "Coverage factor must be positive.");

            var targetPrefix  = referenceReading.Prefix;
            var indInTarget   = ScaleToPrefix(liveIndicatedReading.Value, liveIndicatedReading.Prefix, targetPrefix);
            var refInTarget   = referenceReading.Value;
            var measuredError = indInTarget - refInTarget;

            var (expandedU, _) = CombinePointUncertainties(referenceReading, liveIndicatedReading, targetPrefix, coverageFactor);
            var mpeLimit       = Math.Max(Math.Abs(refInTarget) * (relativeMpePercent / 100m), minimumAbsoluteMpe);
            var guardLimit     = includeExpandedUncertainty ? mpeLimit - expandedU : mpeLimit;
            var compliant      = guardLimit >= 0m && Math.Abs(measuredError) <= guardLimit;

            return new DCCMpeConformityResult(
                IsCompliant:             compliant,
                MeasuredError:           measuredError,
                MaximumPermissibleError: mpeLimit,
                ExpandedUncertainty:     expandedU,
                GuardBandedLimit:        guardLimit);
        }

        private Int32 FindSegmentIndex(Decimal x)
        {
            if (x <= Points[1].IndicatedValue)
                return 0;

            if (x >= Points[^2].IndicatedValue)
                return Points.Count - 2;

            var lo = 0;
            var hi = Points.Count - 2;
            while (lo <= hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (x < Points[mid].IndicatedValue)
                {
                    hi = mid - 1;
                }
                else if (x > Points[mid + 1].IndicatedValue)
                {
                    lo = mid + 1;
                }
                else
                {
                    return mid;
                }
            }

            return Math.Clamp(lo, 0, Points.Count - 2);
        }

        private static (Decimal ExpandedUncertainty, Decimal CoverageFactor) CombinePointUncertainties(
            MetrologicalValue reference,
            MetrologicalValue indicated,
            SIPrefix          targetPrefix,
            Decimal           defaultCoverageFactor = 2m)
        {
            var hasRefU = reference.Uncertainty is { Value: > 0m };
            var hasIndU = indicated.Uncertainty is { Value: > 0m };

            if (!hasRefU && !hasIndU)
                return (0m, defaultCoverageFactor);

            if (hasRefU && !hasIndU)
            {
                var ru = reference.Uncertainty!.Value;
                var k  = reference.Uncertainty.Value.HasExplicitCoverageFactor || ru.CoverageFactor != 1m
                             ? ru.CoverageFactor
                             : defaultCoverageFactor;
                var scaledU = ru.CoverageFactor == k
                                  ? ScaleToPrefix(ru.Value, reference.Prefix, targetPrefix)
                                  : ScaleToPrefix(ru.StandardUncertainty, reference.Prefix, targetPrefix) * k;
                return (scaledU, k);
            }

            if (!hasRefU && hasIndU)
            {
                var iu = indicated.Uncertainty!.Value;
                var k  = indicated.Uncertainty.Value.HasExplicitCoverageFactor || iu.CoverageFactor != 1m
                             ? iu.CoverageFactor
                             : defaultCoverageFactor;
                var scaledU = iu.CoverageFactor == k
                                  ? ScaleToPrefix(iu.Value, indicated.Prefix, targetPrefix)
                                  : ScaleToPrefix(iu.StandardUncertainty, indicated.Prefix, targetPrefix) * k;
                return (scaledU, k);
            }

            var uRef = ScaleToPrefix(reference.Uncertainty!.Value.StandardUncertainty, reference.Prefix, targetPrefix);
            var uInd = ScaleToPrefix(indicated.Uncertainty!.Value.StandardUncertainty, indicated.Prefix, targetPrefix);
            return (DecimalSqrt(uRef * uRef + uInd * uInd) * defaultCoverageFactor, defaultCoverageFactor);
        }

        private static Decimal ScaleToPrefix(Decimal value, SIPrefix fromPrefix, SIPrefix toPrefix)
        {
            if (value == 0m || fromPrefix == toPrefix)
                return value;

            var expDiff = fromPrefix.Exponent - toPrefix.Exponent;
            if (expDiff > 0)
            {
                for (var i = 0; i < expDiff; i++)
                    value *= 10m;
                return value;
            }

            for (var i = 0; i < -expDiff; i++)
                value /= 10m;
            return value;
        }

        private static Decimal DecimalSqrt(Decimal x)
        {
            if (x <= 0m)
                return 0m;

            // High-precision Newton-Raphson refinement in 128-bit Decimal initialized from IEEE-754 Double
            var current = (Decimal) Math.Sqrt((Double) x);
            if (current <= 0m)
                return 0m;

            for (var i = 0; i < 4; i++)
                current = 0.5m * (current + x / current);

            return current;
        }
    }

}
