# Digital Calibration Certificates for C# / .NET

[![CI](https://github.com/Vanaheimr/DCC.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/Vanaheimr/DCC.NET/actions/workflows/ci.yml)
[![Nightly](https://github.com/Vanaheimr/DCC.NET/actions/workflows/nightly.yml/badge.svg)](https://github.com/Vanaheimr/DCC.NET/actions/workflows/nightly.yml)
[![Conformance CI](https://img.shields.io/github/actions/workflow/status/Vanaheimr/DCCConformanceTests/ci.yml?branch=master&label=Conformance%20CI)](https://github.com/Vanaheimr/DCCConformanceTests/actions/workflows/ci.yml)

Modern **.NET 11** (`runtime-async=on`) library (**`Vanaheimr DCC.NET`**, `org.GraphDefined.Vanaheimr.DCC`) for creating, parsing, offline-validating, metrologically evaluating, and cryptographically signing **PTB Digital Calibration Certificates (DCC v3.4.0 / D-SI v2.3.0)** — supporting both standard **DCC-XML (W3C XMLDSig)** and **100% lossless deterministic binary `mCBOR-DCC (v1)` (RFC 9052 `COSE_Sign` CBOR Tag `98`)** tightly integrated with **[MetrologicalCBOR.NET](https://github.com/Vanaheimr/MetrologicalCBOR.NET)** (IANA CBOR Tag `44252` / `0xACDC`).

This library is the C# / .NET counterpart of [`Vanaheimr/DCC.TS`](https://github.com/Vanaheimr/DCC.TS) (`@vanaheimr/dcc`). Cross-implementation interoperability is checked continuously by [`Vanaheimr/DCCConformanceTests`](https://github.com/Vanaheimr/DCCConformanceTests): `DCC.NET`, [`DCC.TS`](https://github.com/Vanaheimr/DCC.TS), PTB [`dcclib`](https://gitlab1.ptb.de/d-ptb/dcc/dcclib) (lxml XSD validation), and PTB [`dcc-js`](https://gitlab1.ptb.de/d-ptb/dcc/development/dcc-js) validate shared positive and negative DCC `3.4.0-rc.4` / D-SI `2.3.0` test vectors, and every writer's serialized certificates are read back by the other implementations and re-validated against the PTB XSD.

---

## Key Features

- **Complete PTB DCC v3.4.0 Four-Ring Domain Model (`DCC/Model/`):**
  - **Root (`DigitalCalibrationCertificate`):** ISO/IEC 17025 `<dcc:reportTitle>`, all four DCC rings, synchronous & asynchronous (`runtime-async=on`) XML serialization/parsing, and SHA-256 certificate hash-chaining (`CreateSha256Reference` / `DCCHash`).
  - **Ring 1 (`DCCAdministrativeData`):** `DCCCoreData`, `DCCItemList` & `DCCItem` (with recursive `SubItems` and `DCCInstrumentQuantity`), `DCCCalibrationLaboratory`, `DCCResponsiblePerson`, `DCCContact`, `DCCLocation` (including `DCCPositionCoordinates`), `DCCRefTypeDefinition`, and `DCCStatementMetaData`.
  - **Ring 2 (`DCCMeasurementResultList`):** `DCCMeasurementResult`, `DCCResult`, `DCCDataBlock`, `DCCQuantity`, recursive multi-dimensional `DCCResultDataList` (`listDimension`), `DCCUncertaintyList` (`DCCRelativeUncertainty` & `DCCFormulaUncertainty`), `DCCFormula` (LaTeX/MathML + parameters/variables/codomain), `DCCMeasurand`, `DCCUsedMethod`, `DCCMeasuringEquipmentList`, and `DCCInfluenceCondition`.
  - **Ring 3 & Ring 4:** `DCCComment` (foreign-namespace XML extensions, e.g. EVSE/OCMF public-key metadata) and `DCCByteData` (`<dcc:document>` Base64 binary attachments such as PDF/HTML reports).
- **Classical, Post-Quantum (PQC), and Hybrid XMLDSig (`DCCXmlSignature`):**
  - **Classical:** Ed25519, Ed448, RSA (PKCS#1 v1.5 and PSS with SHA-256/384/512) and ECDSA (`ecdsa-sha256/384/512`, IEEE P1363 `r||s`, NIST & BSI Brainpool curves).
  - **Post-Quantum (PQC):** NIST FIPS 204 **ML-DSA** and [HashML-DSA](#hashml-dsa) (44, 65 and 87), plus NIST FIPS 205 **SLH-DSA** and [HashSLH-DSA](#hashslh-dsa). An optional Bouncy Castle provider covers HashML-DSA and both SLH-DSA modes.
  - **Atomic Composite Hybrid** supports the platform's `CompositeMLDsa` algorithms and all 18 RFC 10073 profiles through the optional [portable provider](#portable-composite-ml-dsa).
  - **Dual Parallel Hybrid & Multi-Signature Co-Signing:** Attaches independent Classical + Post-Quantum `<ds:Signature>` blocks via W3C XPath Filter 2.0 (`subtract /*/ds:Signature`), verified under `DCCSignaturePolicy` (`RequireAllPresentValid`, `RequirePostQuantum`, `RequireHybrid`).
- **Complete D-SI v2.3.0 Domain Model (`DCC/DSI/`):**
  - `DSIUnit` (verbatim XML preservation + multi-prefix compound unit normalization), `DSIUnitPid` & `DSIQuantityKindPid` (BIPM SIDF & QUDT v3, including `W` / `VA` / `var` disambiguation).
  - Univariate & multivariate GUM uncertainties (`DSIStandardMU`, `DSIExpandedMU`, `DSICoverageIntervalMU`, `DSIDependenciesMU`, `DSICorrelations`, `DSICovarianceMatrix`, `DSIRegionMU`).
  - `DSIReal`, `DSIRealInterval`, `DSIConstant`, `DSIComplex` (Cartesian & Polar), `DSIHybrid` (`MJ ⇄ kWh` consistency checks), `DSIRealList`, `DSIRealListXmlList`, `DSIRealIntervalXmlList`, `DSIComplexList`, `DSIComplexListXmlList`, and recursive `DSIList`.
- **100% Lossless Deterministic Binary `mCBOR-DCC (v1)` & RFC 9052 `COSE_Sign` Multi-Signatures (`DCC/MCBOR/`, `DCCMcborSignature`):**
  - **Lossless Bidirectional Codec:** `ToMcborBytes`, `FromMcborBytes`, `SaveMcborAsync`, `LoadMcborAsync`, `ParseAuto`, `ParseAutoAsync`, `ToCanonicalXmlString`, and `ToMcborJsonString` (`mJSON-DCC`) — byte-for-byte wire-identical with `@vanaheimr/dcc` (`DCC.TS`) using RFC 8949 §4.2.1 deterministic CBOR, descriptive `camelCase` text keys, and direct **CBOR Tag `44252` (`MetrologicalValue`)** readings.
  - **Native `COSE_Sign` (CBOR Tag `98`) Multi-Signatures:** `SignToMcborBytes`, `SignHybridDualToMcborBytes`, `DCCMcborSignature.AppendSignature`, and `DCCMcborSignature.Verify` across **all 94 signature profiles** (ECDSA, Ed25519/Ed448, RSA PKCS#1 v1.5 & PSS, ML-DSA, HashML-DSA, SLH-DSA, HashSLH-DSA, 35 dual hybrids, and all 18 RFC 10073 Atomic Composite ML-DSA profiles) — wire-compatible with [`COSE.NET`](https://github.com/Vanaheimr/COSE.NET) (`COSESign`) with zero extra NuGet dependencies.
  - **Zero-Duplication XMLDSig Transport (`XML -> mCBOR -> XML`):** Preserves 1..N W3C `<ds:Signature>` blocks computed over the Canonical DCC-XML Profile in `"xmlSignatures"` without payload duplication, so converting `Signed Canonical XML -> COSE_Sign mCBOR -> Standard XML` still validates every original XMLDSig signature.
- **Deep Marriage with `MetrologicalCBOR.NET` (`DSIMetrologyExtensions`, `DCCMetrologyProjection` & `DCCCalibrationCurve`):**
  - Direct bidirectional bridges between `DCCQuantity` / `DSI*` and `MetrologicalValue` (CBOR Tag `44252`), strongly-typed SI structs (`Volt`, `Ampere`, `Watt`, `WattHour`, `VoltAmpere`, `VoltAmpereReactive`, `Ohm`, `Hertz`, `Celsius`, `Kelvin`, `Kilogram`, `Meter`), `StdDev<T>`, and automatic `kWh + MJ` `<si:hybrid>` generation.
  - **`DCCMetrologyProjection`:** Whole-certificate projection to JSON and deterministic RFC 8949 binary CBOR Tag `44252` (`ProjectToMetrology`, `ProjectToJsonString`, `EncodeProjectionToMcbor`, `DCCMetrologyProjection.DecodeFromMcbor`) using schema-aware reading detection — wire-compatible with `@vanaheimr/dcc` (`DCC.TS`).
  - **`DCCCalibrationCurve`:** Piecewise-linear interpolation of systematic error correction and GUM expanded uncertainty across multi-point calibration tables (`<si:realListXMLList>`), plus ISO/IEC 17025 / MessEV (Eichrecht) Maximum Permissible Error (`MPE`) conformity checks.
- **100% Offline XSD Validation (`DCCSchema`):**
  - Bundles `dcc.xsd` (`v3.4.0-rc.4`), `SI_Format.xsd` (`v2.3.0`), and PTB's DTD-free `xmldsig-core-schema.xsd` as embedded resources (`XmlResolver = null`, `DtdProcessing.Prohibit`).

---

## Quickstart Examples

### 1. Creating & Validating a PTB DCC v3.4.0 Certificate with `MetrologicalCBOR.NET`

```csharp
using org.GraphDefined.Vanaheimr.DCC;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

var labLocation = new DCCLocation(city: "Braunschweig", postCode: "38116", countryCode: ISO3166CountryCode.DE);
var labContact  = new DCCContact("Physikalisch-Technische Bundesanstalt", labLocation);
var customer    = new DCCContact("OpenChargingCloud Grid Operator GmbH",
                                 new DCCLocation(city: "Jena", countryCode: ISO3166CountryCode.DE));

var adminData = new DCCAdministrativeData(
    dccSoftware: [new DCCSoftware("DCC.NET", "1.0.0", DCCSoftwareKind.Library)],
    coreData: new DCCCoreData(
        countryCode:          ISO3166CountryCode.DE,
        usedLanguages:        [ISO639LanguageCode.German, ISO639LanguageCode.English],
        mandatoryLanguages:   [ISO639LanguageCode.German],
        uniqueIdentifier:     "PTB-EVSE-2026-0042",
        beginPerformanceDate: new DateOnly(2026, 12, 18),
        endPerformanceDate:   new DateOnly(2026, 12, 18),
        performanceLocation:  DCCPerformanceLocationKind.Laboratory),
    items: new DCCItemList([
        new DCCItem(
            name: "DC Fast Charger 300 kW",
            identifications: [new DCCIdentification(DCCIdentificationIssuer.Manufacturer, "HPC300-DE-0042")])
    ]),
    calibrationLaboratory: new DCCCalibrationLaboratory(labContact, CalibrationLaboratoryCode: "D-K-00001"),
    responsiblePersons:    [new DCCResponsiblePerson(new DCCContactNotStrict("Dr. Erika Mustermann"), MainSigner: true)],
    customer:              customer);

// Pair coherent SI Joules (\mega\joule) + Eichrecht billing energy (\kilo\watt\hour) as <si:hybrid>
var billingEnergy = MetrologicalValue.Parse("(50.000 ±0.025) kWh, k=2, p=0.95, dist=normal")
                                     .ToDSIHybridWithCoherentSI(label: "E_del");

var results = new DCCMeasurementResultList([
    new DCCMeasurementResult(
        name: "DC Energy Metering Calibration",
        results: [
            new DCCResult(
                Name: "Delivered Energy",
                Data: DCCDataBlock.FromQuantities(
                    DCCQuantity.FromDSI(billingEnergy, name: "Billing Energy", refType: "basic_measuredValue")))
        ])
]);

var dcc = new DigitalCalibrationCertificate(adminData, results, reportTitle: DCCText.From("Calibration Certificate"));

// 100% offline XSD validation against PTB dcc.xsd (v3.4.0) + SI_Format.xsd (v2.3.0)
DCCValidationResult validation = dcc.Validate();
Console.WriteLine($"XSD Valid: {validation.IsValid}");

// Compact deterministic CBOR Tag 44252 & JSON projection (wire-compatible with DCC.TS)
Byte[] mcborBytes = dcc.EncodeProjectionToMcbor();
String jsonText   = dcc.ProjectToJsonString();
DCCMetrologyProjection restored = DCCMetrologyProjection.DecodeFromMcbor(mcborBytes);
```

### Check the DCC 3.4.0-rc.4 Schematron profile

```csharp
using org.GraphDefined.Vanaheimr.DCC;

var result = DCCSchematron.Validate(xml);
foreach (var finding in result.Findings)
    Console.WriteLine($"{finding.Id} {finding.Role} {finding.Location} {finding.Message}");
```

The 98 rules of the [Vanaheimr profile](DCC/Schemas/v3.4.0/dcc-3.4.0-rc.4.sch)
run offline with native C# predicates. The embedded profile supplies messages,
roles, code lists and spacing selectors. `DCCSchematron.GetProfileSource()`
returns its source for independent evaluation. Only errors invalidate the
profile. The evaluator is specific to rc.4 and cannot execute arbitrary XPath.

Metrology checks cover interval boundaries, coverage, real and complex lists,
uncertainty contributions, correlations, covariance matrices and hybrid units.
The validator uses exact decimal comparisons for finite values and checks
the entire covariance matrix for positive semidefiniteness.
Call `ValidateSchematron()` to detect empty or reversed intervals in a model
before exchanging it with DCC.TS, which rejects these intervals during parsing.

Use the original XML string for lexical checks or pass an `XDocument`.
`certificate.ValidateSchematron()` checks the current model's XML representation.
Malformed XML, DTDs and foreign roots raise `XmlException`. Run `DCCSchema.Validate`
separately for structure and datatypes. A Schematron verdict alone cannot
establish XSD validity, signature validity or PTB certification.

### Bound document and simulation work

The defaults apply automatically. Pass a `DCCResourceLimits` instance to
tighten individual limits for parsing or for the verification overloads
with explicit XSD and Schematron switches. The limits are inclusive.

```csharp
var limits = new DCCResourceLimits {
    MaxInputBytes = 2 * 1024 * 1024, MaxXmlDepth = 48,
    MaxItems = 100_000, MaxSignatures = 4, MaxKeyAttempts = 16
};
var dcc = DigitalCalibrationCertificate.ParseAuto(data, limits: limits);
var result = DCCMcborSignature.Verify(data, trustedKeys: keys,
    validateSchema: true, validateSchematron: true, limits: limits);
var estimate = DCCMonteCarlo.Propagate(model, trials: 10_000, seed: 42,
    limits: new DCCSimulationLimits(MaxTrials: 10_000, MaxValues: 10_000));
```

| Scope | Defaults |
| --- | --- |
| XML | 16,777,216 UTF-16 code units, depth 128 including the root, 250,000 elements, 128 attributes per element including namespace declarations |
| Binary | 32 MiB input, depth 64 including tags with root at zero, 1,000,000 items per object, 16 MiB per string, 1,000,000 array items or map pairs within the total item budget |
| Signatures | 32 per signature list and 256 candidate attempts per verification |
| Metrology | Dimension 64, 4,096 characters per decimal or Schematron year, 1,000,000 calibration points |
| Simulation | 1,000,000 observations or model calls and 2,000,000 scalar values across all coordinates, including both sides of paired samples |

The decoder checks definite lengths before allocating CBOR collections.
Each protected header and inner payload has a separate decoder budget.
Embedded XML signatures use XML limits per fragment. For existing XML
and CBOR trees, structural checks apply. Source lengths require the original
string or bytes. The asynchronous document loaders stop after at most one
byte beyond the configured byte limit. A stream loader also respects its
cancellation token.

Parsing and calculations can throw `DCCLimitException`. Its `Code` matches
the DCC.TS categories `ERR_XML_LIMIT_EXCEEDED`, `ERR_MCBOR_LIMIT_EXCEEDED`,
`ERR_SIGNATURE_LIMIT_EXCEEDED` and `ERR_METROLOGY_LIMIT_EXCEEDED`.
Inspect `LimitCode` on verification results and `Errors` on XSD validation
results. A limit failure prevents strict acceptance.

Use `DCCSimulationLimits` to configure the trial and value counts. Adaptive
runs reserve all requested batches before execution. A joint model may be
called once to learn its output width. Streaming samples of unknown length
require one extra read to detect excess data. The caller remains responsible
for time and memory consumed inside a model callback.

### Check a covariance matrix

```csharp
var one = new DSICovarianceComponent(1m, @"\one");
var minus = new DSICovarianceComponent(-1m, @"\one");
var matrix = new DSICovarianceMatrix([[one, one, one], [one, one, minus], [one, minus, one]]);
Boolean? psd = matrix.IsPositiveSemidefinite(); // false despite valid pairwise bounds
```

The method uses exact integer elimination and accepts singular positive
semidefinite matrices. It returns `null` when units cannot be compared.
Use equal units or literal products of the simple coordinate units.
Schematron reports `COV-PSD` for a failed full check and `COV-PSD-UNKNOWN`
for an inconclusive one, including XML containing `NaN` or requiring more than
4,096 places of relative decimal scaling after normalization. Specific errors
for negative variance, asymmetry or pairwise bounds take precedence.
Compact XML shares identical units within each column.

### Propagate correlated measurement uncertainties

The first-order law in [JCGM 100:2008, section 5.2](https://www.bipm.org/documents/20126/20763265/JCGM_100_2008_E.pdf/cb0ef43f-baa5-11cf-3f85-4dcd86f77bd6#page=33)
uses the signed sensitivities at the operating point. Each row of the Jacobian
defines one output. The joint result retains the cross-covariances in
`J U Jᵀ` as described in [JCGM 102:2011](https://www.bipm.org/documents/20126/2071204/JCGM_102_2011_E.pdf).
For example, at 12 V and 2 A the gradients of power and resistance are
`[2, 12]` and `[0.5, -3]`. With standard uncertainties of 0.1 V and 0.02 A
and correlation −0.25, the variances are 0.0736 W² and 0.0076 Ω².
Their covariance is −0.0044 W·Ω.

```csharp
var model = DCCGum.FromCorrelations([0.1m, 0.02m], [[1m, -0.25m], [-0.25m, 1m]]);
var power = model.Propagate([2m, 12m], coverageFactor: 2.5m);
var joint = model.PropagateMany([[2m, 12m], [0.5m, -3m]]);
var cross = joint.Covariance(0, 1);
```

Use `DCCGum.FromCovariance(matrix)` for a `DSICovarianceMatrix`.
Products and sums use exact integer arithmetic. Standard and expanded
uncertainties round independently to `Decimal`. Use `ExactVariance` or
`ExactCovariance(i, j)` for invariant decimal strings when a squared value
exceeds the precision or range of `Decimal`. An unrepresentable nonzero
magnitude that would round to zero raises `OverflowException`.

The covariance and correlation constructors require a symmetric positive
semidefinite matrix. Singular matrices are valid. Correlations require a
unit diagonal even for inputs of zero uncertainty. Use the same input order
throughout and express each derivative in the units of the corresponding
coordinate, including any prefix conversion. An indeterminate D-SI unit
comparison is an error. The default expansion factor is 2. A factor alone
does not determine a coverage probability or distribution.

#### Uncertainty budgets and central coverage

```csharp
var inputs = DCCGum.FromCorrelations([1, 2], [[1, 0], [0, 1]]);
var budget = inputs.BudgetForProbability([1, -1], [10, 20], .95m);
// budget.Coverage!.EffectiveDegreesOfFreedom ≈ 27.7778, TableDegreesOfFreedom = 27
// budget.Result.CoverageFactor ≈ 2.05183
var correlated = model.Budget([2, 12], 2m);
```

For a single output, each row reports its sensitivity, standard uncertainty,
signed contribution and diagonal variance. Each nonzero covariance appears
once with zero-based indices, correlation and the complete signed cross term.
Allocation splits each pair equally. An allocated fraction can be negative
or exceed one. It is null when the total variance is zero.

For [JCGM 100, G.6.4](https://www.bipm.org/documents/20126/2071204/JCGM_100_2008_E.pdf)
supply independent contributions and one degree of freedom per input
(1 to 10²⁸, `null` for a known variance). The exact Welch–Satterthwaite
ratio is truncated only for selecting the Student-t factor. With all active
variances known the normal limit allows correlations. Zero output variance
and finite-degree estimates with active cross terms require the fixed-factor
API instead. The caller must assess the distributional assumptions.

`DCCGum.StudentFactor(probability, degreesOfFreedom)` accepts central probabilities
from 10⁻¹² through 1 − 10⁻¹². The factor rounds to 16 fractional places.
Use up to 28 decimal places for probabilities and input degrees.

For calibration curves, `EvaluateCorrelated(live, correlations, k)` expects one row
and column per point correction in increasing indication order, followed by
the live reading. The knot positions are fixed. Within the selected segment
the sensitivities are `1 − t`, `t` and `Δreference / Δindication`.
At an interior knot the segment on the right supplies the slope. The reported
calibration uncertainty holds the reading fixed, while the combined uncertainty
includes the live contribution and all its cross terms. Extrapolation requires
explicit opt-in. The original `Evaluate` method retains its interpolation model.

### Monte Carlo propagation of a scalar measurement model

Use [GUM Supplement 1, JCGM 101:2008](https://www.bipm.org/documents/20126/2071204/JCGM_101_2008_E.pdf#page=38)
when a nonlinear transformation changes the shape of the output distribution.
For example, squaring a uniform input on [−1, 1] gives an expected value
of 1/3 and standard uncertainty of √(4/45). The derivative at zero vanishes.
The following example estimates the shortest 95 % coverage interval.

```csharp
var result = DCCMonteCarlo.Propagate(r => {
    var x = r.Rectangular(-1m, 1m);
    return x * x;
}, trials: 100_000, seed: 42, interval: DCCMonteCarloInterval.Shortest);
var reading = result.ToDSIReal(@"\one");
var xml = reading.ToXml();
```

The model callback returns one scalar per trial. Use consistent coordinate
units and draw each shared input once per trial. The sampler supports normal
(mean and standard uncertainty), rectangular and symmetric triangular inputs
(lower and upper limits). The open-unit uniform draw also supports custom
transforms. For correlated Gaussian inputs, prepare the joint sampler once
from the means and a positive semidefinite D-SI covariance matrix.
Singular matrices are supported. Other dependence models need an explicit
joint sampling function.

The unsigned 64-bit seed selects a reproducible SplitMix64 simulation stream.
The polar Gaussian transform uses integer arithmetic and 24 decimal places
for standardized draws. Results include the sample mean, standard deviation
with divisor M − 1, and empirical interval endpoints. The default is a
probabilistically symmetric interval at p = 0.95. Section 7.7.2 uses a
rounded index gap q = round(pM). The API requires 1 ≤ q < M and chooses
the earliest of tied shortest intervals. No coverage factor is inferred.

Use `DCCMonteCarlo.MultivariateNormal(means, covariance)` to prepare a joint
draw, `Summarize(samples)` for previously recorded model values and
`Adaptive(model, maxBatches: 20, seed: 42)` for a bounded adaptive run.
Inspect `Converged` and `Tolerance` before using its `Result`. Sampling and
model outputs use `Decimal`. Integer moments avoid cancellation. D-SI exports
use `DSICoverageIntervalMU` and reject probabilities that the existing
probability metadata serializer cannot preserve.

The adaptive procedure follows section 7.9.4. Each batch contains the larger
of 10,000 and ceil(100 / (1 − p)) trials. It checks the mean, standard
uncertainty and both interval limits against the numerical tolerance derived
from one or two significant digits of the pooled uncertainty. Check the
convergence flag before using a result. An exhausted budget returns the
pooled estimate with a false flag. For identical observations the tolerance
is zero. A fixed trial count provides no convergence guarantee. Results
assume the relevant moments exist. Model exceptions propagate to the caller.
The implementation retains all draws of the output and sorts them for the
interval calculation.

### Validate a scalar GUM prediction with Monte Carlo

[JCGM 101:2008, section 8](https://www.bipm.org/documents/20126/2071204/JCGM_101_2008_E.pdf#page=41)
compares both endpoints of a GUM coverage interval with an adaptive Monte
Carlo interval. Supply the estimate at the operating point, its propagated
uncertainty and a sampler for the same model in the same output unit.
Choose the GUM coverage factor for the requested probability. This example
uses a standard normal input and an approximate 95 % factor of 1.96.

```csharp
var gumResult = DCCGum.FromCorrelations([1m], [[1m]]).Propagate([1m], 1.96m);
var check = DCCGum.ValidateWithMonteCarlo(
    estimate: 0m, gumResult: gumResult, model: r => r.Normal(), probability: 0.95m,
    significantDigits: 1, maxBatches: 5, seed: 42);
Console.WriteLine($"{check.Status} after {check.MonteCarloResult.Batches} batches");
Console.WriteLine(check.Comparison);
```

The comparison tolerance δ is half a unit in the last retained place of
the pooled Monte Carlo standard uncertainty, rounded to one or two significant
digits (default two). The simulation uses δ/5 for the mean, standard
uncertainty and both endpoints. A constant sample requires exact agreement.
`Comparison` reports the GUM limits, both absolute differences,
`NumericalTolerance` and `IntervalsAgree`. Check `Status` first.

- `Validated` means the simulation converged and both differences are ≤ δ.
- `NotValidated` means it converged and at least one difference exceeds δ.
- `Inconclusive` means the batch budget ran out before convergence.

The outcome applies to this probability and the chosen interval (symmetric
or shortest). `IsValidated` is true only in the first case. Tightening the
stopping tolerance can require substantially more draws. Rescale coordinates if the tolerance falls below the range of `Decimal`.

For existing D-SI readings, pass a `si:real` with `si:expandedMU` and
one with `si:coverageIntervalMU` to `DCCGum.CompareIntervals`.
Both must use the same unit text and state the same probability strictly
between zero and one. This returns the endpoint comparison only. The XML
does not carry evidence that the Monte Carlo stopping criterion was met.

### Monte Carlo propagation of multiple outputs

[GUM Supplement 2, JCGM 102:2011, sections 7.6–7.8](https://www.bipm.org/documents/20126/2071204/JCGM_102_2011_E.pdf#page=36)
describes the joint evaluation of a vector of measurands. Return at least
two coordinates in the same order on every trial. Here the two outputs
are dependent even though the theoretical correlation is zero.

```csharp
var result = DCCMonteCarlo.PropagateMany(r => {
    var x = r.Rectangular(-1m, 1m);
    return [x, x * x];
}, trials: 100_000, seed: 42);
var xml = result.ToDSIRealList([@"\one", @"\one"]).ToXml();
```

Use `SummarizeMany` for existing paired observations. Results include
means, standard uncertainties, sample covariance (divisor M − 1), correlation
and rank. A constant coordinate has null correlations. With singular
covariance the ellipsoid is evaluated on the affine span of the sample.

The default 95 % ellipsoid uses empirical Mahalanobis distances. Set
`region: DSIRegionKind.Rectangular` for the maximum absolute standardized
coordinate instead. The common coverage factor is the distance at one-based
rank ceil(pM), with 0 < p < 1. The closed region includes all boundary ties.
`CoveredTrials` counts the included points before the factor is rounded.

`AdaptiveMany` checks every mean and standard uncertainty, the largest
correlation eigenvalue and the coverage factor after at least eleven batches.
Each batch contains max(10,000, ceil(100 / (1 − p))) trials. Check
`Converged` before using `Result`. Rank deficiency or an exhausted
budget without stabilization gives a false flag. All rows stay in memory.
Rescale coordinates if nonzero covariances exceed the range of `Decimal`.

`ToDSIRealList` and `ToDSIRealListXmlList` export the estimates and
joint region. Use one simple unit per coordinate, including prefixes or
`\one`. Export requires a factor of at least one and a positive semidefinite
covariance after rounding. `SmallestRegion` separately approximates a
smallest region on a uniform grid spanning the sample extrema. It returns
occupied cells in descending frequency, resolving ties by first occurrence.
The approximation depends on the number of bins per axis and has no
D-SI region export.

### Assess conformity and decision risks

`DCCConformity` implements binary decisions for a scalar property under
[JCGM 106:2012, sections 7–9 and Annex A.5](https://www.bipm.org/documents/20126/2071204/JCGM_106_2012_E.pdf).
Use consistent units throughout. Tolerance limits describe permissible
property values. Acceptance limits apply to the measured value. Both include
their endpoints. Omit one side for a one-sided requirement.

```csharp
var rule = DCCConformity.Guarded(new(-1m, 1m), 0.2m);
var item = rule.AssessNormal(0.9m, 0.1m);
Console.WriteLine($"{item.Accepted} {item.ConformanceProbability} {item.SpecificProducerRisk}");

var inspection = DCCConformity.Guarded(new(1499.8m, 1500.2m), 0.02m);
var risks = inspection.GlobalNormal(1500m, 0.12m, 0.04m);
```

The first rule accepts readings from −0.8 through 0.8. The reading 0.9 is
rejected even though the probability of conformity is about 84.13 %. This
is the specific producer's risk for that decision. For an accepted item the
specific consumer's risk is 1 − p<sub>c</sub>. Only the applicable risk is populated.

Use the constructor with tolerance limits alone for simple acceptance.
Supply a second set of limits for asymmetric acceptance. `Guarded`
uses an absolute width on each bounded side. Positive widths narrow the
acceptance interval, negative widths widen it. Inverted bounds are rejected.

- `AssessNormal` takes a measured value, a standard uncertainty and
  an optional posterior mean that defaults to the measured value.
  `AssessRectangular` takes a measured value and the support of a
  uniform distribution. Zero spread represents a point mass.
- `AssessSamples` counts equally weighted posterior draws inside
  tolerance. `AssessInterval` and `AssessIntervalReading`
  return probability bounds for a supplied coverage interval. If the
  interval overlaps a limit, the available information may only imply [0, 1].
- `AssessNormalReading` requires matching D-SI unit text and an
  explicitly normal `si:standardMU` or `si:expandedMU`. The latter uses
  u = U/k. `AssessMpeNormal` preserves an existing MPE decision
  and requires the expansion factor used for that result.
- `MeasurementCapabilityIndex` returns the two-sided tolerance
  width divided by four times the positive measurement standard uncertainty.

`GlobalNormal` models a normal population and independent additive normal
measurement error. Its arguments are process mean, process standard deviation,
measurement standard deviation and optional bias (measurement minus property).
In the resistor example above the probabilities of false acceptance and false
rejection are about 0.99 % and 6.90 % of **all** items. `GlobalSamples`
accepts pairs of property and measured values for other process models.

Normal probabilities use fixed-point arithmetic and truncate tails beyond
12 standard deviations. Item probabilities are rounded to 28 decimal places.
The normal process calculation uses numerical quadrature and reports 18
decimal places. A rounded zero can represent a very small nonzero risk.

### Issue and verify DCC conformity statements

`DCCDecisionRule` connects [ILAC-G8:09/2019 §4.2](https://sys.global-aci.org/uploads/documents/ILAC_G8_09_2019.pdf#page=9)
and [JCGM 106 §8](https://www.bipm.org/documents/20126/2071204/JCGM_106_2012_E.pdf)
to the DCC 3.4.0-rc.4 statement model. Agree the rule and boundary convention
before measuring. This example uses a guard equal to the expanded uncertainty
of each reading.

```csharp
var rule = new DCCDecisionRule(new(new(Upper: 1m)), @"\volt",
                               DCCDecisionMode.NonBinary, expandedMultiplier: 1m);
var reading = new DSIReal(.85m, @"\volt", Uncertainty: new DSIExpandedMU(.2m, 2m));
var quantity = DCCQuantity.FromDSI(reading, id: "q1");
var statement = rule.CreateStatement([quantity]);  // conditionalPass
var consistent = rule.Matches(statement, [quantity]);
```

Use the returned metadata in the administrative statements before signing.
Supply one or more distinct, identified D-SI real quantities in the same
unit. The ordered `refId` tokens correspond to one `dcc:conformity` for a
singleton or the entries of `dcc:conformityXMLList` for multiple readings.

- `binary` accepts both acceptance endpoints. Choose simple limits, fixed
  asymmetric acceptance limits or a guard. A negative guard widens acceptance.
- `nonBinary` uses non-negative inward guards. With upper tolerance T and
  width w > 0, x < T − w gives `pass`, T − w ≤ x ≤ T gives `conditionalPass`,
  T < x ≤ T + w gives `conditionalFail` and x > T + w gives `fail`.
  Mirror this at a lower limit. Zero guard includes the tolerance endpoint.
  These tie choices are part of the agreed convention.
- `passOnly` reports `pass` or `noPass`. `failOnly` reports `noFail` or `fail`.
  These are optional DCC reporting conventions beyond ILAC's four outcomes.

A multiplier uses w = r × U directly from each `si:expandedMU`. Omit it for
fixed limits. An inverted acceptance interval is invalid. The binary limits
returned by `LimitsFor` support the separate JCGM 106 risk calculation.

`DCC-Decision/1` in `dcc:convention` is a local description of the mode,
limits, guard and exact unit text. An asterisk denotes an open-ended side.
Verify with the independently agreed rule and ordered quantities.
`Matches` checks this description, references, scalar/list shape and
recomputed statuses. Validate the schema and signatures separately.

### Assess several properties together

`DCCJointConformity` evaluates at least two properties in a fixed order.
Choose a tolerance region for the property values and, optionally, a
separate acceptance region for the measured vector. Here both readings
are within their individual limits, but 0.8² + 0.8² exceeds 1.

```csharp
var box = DCCJointRegion.Box([new(-1m, 1m), new(-1m, 1m)]);
var disk = DCCJointRegion.Ellipsoid([0m, 0m], [[1m, 0m], [0m, 1m]]);
var rule = new DCCJointConformity([@"\volt", @"\ampere"], box, disk);
var a = rule.AssessSamples([.8m, .8m], [[0m, 0m], [1m, -1m], [2m, 2m]]);
// a.Result.Accepted == false, a.ConformingTrials == 2, a.Trials == 3
```

Boxes allow one-sided bounds. Ellipsoids take a center, a positive
semidefinite shape in pairwise product units and a positive radius
(default 1). Both regions include their boundaries. For a singular shape,
the offset from the center must lie in the range of the shape matrix.

Keep complete samples together to preserve dependence. The fraction in
tolerance estimates joint conformance probability. The specific risk is
the probability of nonconformance for an accepted item or conformance
for a rejected one. `MeetsProbability` compares the empirical fraction
before rounding. It supplies neither a confidence bound nor a new status.

- `AssessMonteCarlo` draws a complete vector from a user model per trial.
  `AssessNormal` takes a D-SI covariance with simple coordinate units.
  `AssessCorrelatedNormal` takes standard uncertainties and correlations.
- `GlobalSamples` counts false acceptance and false rejection over all
  (property, measurement) pairs. `GlobalNormal` simulates a Gaussian
  process with independent additive Gaussian measurement errors and
  optional bias. Each covariance may include correlations.
- `CreateStatement` references the identified D-SI real quantities in
  coordinate order and sets a single binary `dcc:conformity`. Use
  `Matches` with the independently agreed rule to verify that status,
  the ordered references and the local `DCC-Joint/1` convention.
  The convention describes regions and units. It carries no samples
  or risk estimates and is specific to these libraries.

### 2. Multi-Point Calibration Curve Evaluation (`DCCCalibrationCurve`) on Live CBOR Tag `44252` Telemetry

```csharp
using org.GraphDefined.Vanaheimr.DCC;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

// Certified reference vector vs. DUT indicated vector (can also be loaded directly via FromDSIRealLists)
DSIRealListXmlList referenceTable = new[]
{
    MetrologicalValue.Parse("(200.00 ±0.04) V, k=2, p=0.95, dist=normal"),
    MetrologicalValue.Parse("(500.00 ±0.08) V, k=2, p=0.95, dist=normal"),
    MetrologicalValue.Parse("(1000.00 ±0.16) V, k=2, p=0.95, dist=normal")
}.ToDSIRealListXmlList();

DSIRealListXmlList indicatedTable = new[]
{
    MetrologicalValue.Parse("200.20 V"),
    MetrologicalValue.Parse("500.50 V"),
    MetrologicalValue.Parse("1001.00 V")
}.ToDSIRealListXmlList();

var curve = DCCCalibrationCurve.FromDSIRealLists(referenceTable, indicatedTable);

// Evaluate a live telemetry reading (even in a different SI prefix such as kV!)
var liveReading = MetrologicalValue.Parse("0.65065 kV");
DCCCalibrationEvaluation eval = curve.Evaluate(liveReading);

Console.WriteLine($"Corrected: {eval.CorrectedValue}"); // (0.65000 ±0.000104) kV, k=2, p=0.95, dist=normal

// Check compliance with a 1.0% Maximum Permissible Error (strict ILAC-G8 guard-banded decision rule)
DCCMpeConformityResult mpe = curve.CheckConformityAtReading(
    liveReading,
    relativeMpePercent:         1.0m,
    includeExpandedUncertainty: true);
Console.WriteLine($"Eichrecht/MPE Compliant: {mpe.IsCompliant}");
```

### 3. Classical, Post-Quantum (`ML-DSA`), and Hybrid (`CompositeMLDsa` & Dual) XMLDSig Signing

```csharp
using System.Security.Cryptography;
using org.GraphDefined.Vanaheimr.DCC;

// A) Pure Post-Quantum signature (NIST FIPS 204 ML-DSA-65)
using var mldsaKey = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
String pqcSignedXml = dcc.SignToXmlString(mldsaKey, signatureId: "sig-pqc");

var pqcCheck = DCCXmlSignature.Verify(pqcSignedXml, mldsaKey, policy: DCCSignaturePolicy.RequirePostQuantum);
// pqcCheck.AllValid == true && pqcCheck.IsQuantumResistant == true

// B) Atomic IETF LAMPS Composite Hybrid signature (ML-DSA-65 + ECDSA-P256 in a single binding)
#pragma warning disable SYSLIB5006
using var compositeKey = CompositeMLDsa.GenerateKey(CompositeMLDsaAlgorithm.MLDsa65WithECDsaP256);
String atomicHybridXml = dcc.SignToXmlString(compositeKey, signatureId: "sig-composite");

var compositeCheck = DCCXmlSignature.Verify(atomicHybridXml, compositeKey, policy: DCCSignaturePolicy.RequireHybrid);
// compositeCheck.AllValid == true && compositeCheck.IsHybridProtected == true

// C) Dual Parallel Hybrid signature (Classical ECDSA-P256 + Post-Quantum ML-DSA-65 co-signatures)
using var ecdsaKey      = ECDsa.Create(ECCurve.NamedCurves.nistP256);
using var classicalCred = DCCSigningCredential.FromECDsa(ecdsaKey, signatureId: "sig-classical");
using var pqcCred       = DCCSigningCredential.FromMLDsa(mldsaKey, signatureId: "sig-mldsa65");

String dualHybridXml = dcc.SignHybridDualToXmlString(classicalCred, pqcCred);

var dualCheck = DCCXmlSignature.Verify(
    dualHybridXml,
    trustedKeys: [DCCVerificationKey.FromECDsa(ecdsaKey), DCCVerificationKey.FromMLDsa(mldsaKey)],
    policy:      DCCSignaturePolicy.RequireHybrid);
// dualCheck.SignatureCount == 2 && dualCheck.AllValid == true && dualCheck.IsHybridProtected == true
```

### Independent document verification results

Both signature verifiers return a `DCCVerificationResult` with the same
status fields. Supply keys from an independent source. This example uses
an application-provisioned `ECDsa` public key and the original signed input.

```csharp
using var key = DCCVerificationKey.FromECDsa(labPublicKey);
var xmlResult = DCCXmlSignature.Verify(xml, trustedKeys: [key],
    validateSchema: true, validateSchematron: true);
var coseResult = DCCMcborSignature.Verify(bytes, trustedKeys: [key],
    validateSchema: true, validateSchematron: true);
if (xmlResult.Accepted) { /* Apply the instrument decision rule separately. */ }
```

| Evidence | Meaning |
| --- | --- |
| `Integrity` | `Valid` requires every signature. `Invalid` records a failure, `Unsigned` a recognized unsigned document and `NotChecked` an incomplete check. |
| `KeyTrust`, `Authenticated` | `Trusted` requires all signatures to verify using supplied trusted keys. Embedded verification yields `Untrusted` on success. Otherwise trust is `NotEstablished`. Each successful trusted signer has a zero-based `TrustedKeyIndex`. |
| `PolicyStatus` | Evaluated after successful integrity verification. A rejected hybrid policy leaves authentication evidence intact. |
| `Schema`, `Schematron` | Offline XSD and Vanaheimr profile checks. Inspect `Validation` and `Profile` for diagnostics. Schematron implies XSD and runs only after it succeeds. |
| `DomainValidity` | `Valid` requires both checks. Either failure produces `Invalid`. Incomplete validation remains `NotChecked`. |
| `AllValid` | Compatibility verdict for signatures, policy and the checks requested. Can succeed with an embedded key or with validation disabled. |
| `Accepted` | Strict document verdict requiring `AllValid`, `Authenticated`, a satisfied policy and valid domain checks. |

The default XML overload requests XSD. The default COSE overload skips
XSD. Both require an explicit request for Schematron. Pass a null key
collection for embedded verification. An explicitly empty collection
disables fallback for XML and COSE. This changes previous XML behavior.
Certificate subjects alone establish no trust. This API performs no PKI
path or revocation checks. For COSE the profile applies to the decoded DCC.
Any nested XML signatures require independent verification.

### 4. Lossless `mCBOR-DCC (v1)`, `COSE_Sign` (CBOR Tag `98`) Multi-Signatures & XMLDSig Bridge

For a standalone `DSIReal`, use `DCCMcborCodec.EncodeReading` and
`DecodeReading`. They preserve negative zero and its decimal scale (0–28)
using a D-SI map with a text value such as `"-0.00"`. Tag 44252 alone cannot
represent that sign. Use `DSIXmlFormatting.IsNegativeZero` to inspect it and
`DSIXmlFormatting.FormatDecimal` to reproduce the signed decimal text.

`ToCanonicalXmlString()` writes compact empty tags, places namespace
declarations before ordinary attributes and preserves carriage returns
as character references. These bytes can differ from earlier releases.
Use original signed bytes for verification. The
[shared wire fixtures](https://github.com/Vanaheimr/DCCConformanceTests/tree/master/vectors/golden)
cover comparisons with DCC.TS before and after binary transport.

#### COSE certificate binding

A credential with a certificate binds it to the signature as described in
[RFC 9360 §2](https://www.rfc-editor.org/rfc/rfc9360.html#section-2), using the format
[shared with DCC.TS 0.5.0](https://github.com/Vanaheimr/DCC.TS/blob/master/docs/cose.md#x509-signer-binding).
Set `DCCSigningCredential.CertificateBinding` to choose the form:

| `DCCCertificateBinding` | Protected signer header | Unprotected signer header |
| --- | --- | --- |
| `X5Chain` (default) | `x5chain` (33), the leaf (or ordered chain) | `spki` (optional) |
| `X5T` | `x5t` (34), SHA-256 thumbprint of the leaf | `x5chain` (33) and `spki` (optional) |

Signing fails if the leaf certificate does not match the signing key. To include
issuers, pass them in order starting with the issuer of the leaf via
`SignWithCertificateChain` (the caller retains ownership of all certificates).

```csharp
using var signer = DCCSigningCredential.FromECDsa(labKey, leafCertificate);
var signed = DCCMcborSignature.SignWithCertificateChain(
    dcc, signer, [issuerCertificate], includeSpki: false);
var result = DCCMcborSignature.Verify(signed, [trustedLabKey], DCCCertificatePolicy.RequireBoundCertificate);
// result.Signatures[0].CertificateBinding == DCCCertificateBinding.X5Chain
```

Verification accepts both protected `x5chain` and protected `x5t` (SHA-256,
SHA-384 or SHA-512 over the exact leaf DER) with an inline `x5chain`, reports
the form in `Signatures[i].CertificateBinding`, and accepts signatures without
a certificate by default (`DCCCertificatePolicy.RequireBindingWhenPresent`).
Pass a `DCCCertificatePolicy` to tighten or relax this:

- `RequireBoundCertificate` requires a bound certificate on every signature.
- `AllowUnboundCertificate` also accepts legacy documents from earlier builds
  that carry an unsigned `x5chain` without a signed thumbprint, as a public key
  hint only. Because anyone can replace such a certificate with another one for
  the same key, its subject is not reported in `SignerSubjects`, and
  `AppendSignature` rejects it. Re-sign the source with the original signer to
  establish a binding.

Messages without certificates retain their encoding. Only a trusted key
authenticates the signer; certification path, validity-period and revocation
checks remain the caller's responsibility.

```csharp
using System.Security.Cryptography;
using org.GraphDefined.Vanaheimr.DCC;

// 1. Canonical XML signing -> Lossless mCBOR-DCC + COSE_Sign co-signature -> Reconstruct Standard XML
using var labMlDsaKey   = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
using var operatorEcKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

String signedCanonicalXml = dcc.SignToXmlString(labMlDsaKey, signatureId: "sig-lab-xml");
var parsedSignedDcc       = DigitalCalibrationCertificate.Parse(signedCanonicalXml);

// Encodes as deterministic mCBOR-DCC (preserving "xmlSignatures" with 0 bytes of duplicated XML)
// and wraps inside an RFC 9052 COSE_Sign (CBOR Tag 98) envelope:
Byte[] coseMcbor = parsedSignedDcc.SignToMcborBytes(operatorEcKey, signatureId: "kid-operator");

// 2. Verify COSE_Sign (Tag 98) binary envelope (or co-sign further via DCCMcborSignature.AppendSignature)
var coseResult = DCCMcborSignature.Verify(coseMcbor, operatorEcKey);
// coseResult.AllValid == true && coseResult.Certificate is not null

// 3. Reconstruct Canonical DCC-XML and verify the original laboratory W3C XMLDSig signature!
String reconstructedXml = coseResult.Certificate!.ToCanonicalXmlString();
var xmlResult = DCCXmlSignature.Verify(reconstructedXml, labMlDsaKey, policy: DCCSignaturePolicy.RequirePostQuantum);
// xmlResult.AllValid == true && xmlResult.IsQuantumResistant == true
```

---

### Ed25519, Ed448 and RSA XML signatures

`SignToXmlString(rsa)` defaults to PKCS#1 v1.5 with SHA-256. Pass
`HashAlgorithmName.SHA256`, `SHA384` or `SHA512` and
`RSASignaturePadding.Pkcs1` or `Pss` to select one of six profiles.
[Fixed RSA-PSS methods](https://www.rfc-editor.org/rfc/rfc9231.html#section-2.3.10)
use MGF1 with the selected hash and a salt the length of its digest.
The parameterized `rsa-pss` method is unsupported.

```csharp
using var rsa = RSA.Create(3072);
var rsaXml = dcc.SignToXmlString(rsa, HashAlgorithmName.SHA384, RSASignaturePadding.Pss);
var rsaCheck = DCCXmlSignature.Verify(rsaXml, rsa);

using var ed = DCCPortableEdDsa.GenerateKey(DCCEdDsaAlgorithm.Ed448);
var edXml = dcc.SignToXmlString(ed);
using var publicKey = DCCPortableEdDsa.ImportSubjectPublicKeyInfo(ed.ExportSubjectPublicKeyInfo());
var edCheck = DCCXmlSignature.Verify(edXml, publicKey);
var integrity = DCCPortableEdDsa.VerifyEmbedded(edXml);
```

The optional `DCC.Portable` package supplies the EdDSA keys.
[Pure Ed25519 and Ed448](https://www.rfc-editor.org/rfc/rfc9231.html#section-2.3.12)
sign canonical `SignedInfo` directly. The document reference uses SHA-256
for Ed25519 and SHA-512 for Ed448. For dual signatures, use
`DCCSigningCredential.FromEdDsa(ed)` or `FromRSA(rsa, hash, padding)`.
Use a separately trusted public key to authenticate the signer.
`VerifyEmbedded` checks integrity using the document's own key.

### HashML-DSA

`DCCHashMLDsaKey.GenerateKey` and `ImportSubjectPublicKeyInfo` use the .NET 11
platform provider. The optional `DCC.Portable` package offers automatic
selection through `DCCMLDsaKey` for ML-DSA-44, -65 and -87 with SHA-512.

```csharp
using var signer = DCCMLDsaKey.GenerateHashKey(MLDsaAlgorithm.MLDsa65);
var xml = dcc.SignToXmlString(signer);
// Provision this public key independently when authenticating the signer.
using var verifier = DCCMLDsaKey.ImportHashSubjectPublicKeyInfo(signer.ExportSubjectPublicKeyInfo());
var result = DCCXmlSignature.Verify(xml, verifier);
```

`MLDsaSignatureProvider.Auto` selects `DotNet` when `MLDsa.IsSupported`
is true and `Portable` (Bouncy Castle) otherwise. Pass the original message
and optional context of up to 255 bytes to `SignData` and `VerifyData`.
The .NET provider uses the experimental prehash API. Bouncy Castle's
`HashMLDsaSigner` processes the message directly.

The XML profile uses the [NIST HashML-DSA OIDs](https://csrc.nist.gov/projects/computer-security-objects-register/algorithm-registration)
as `urn:oid:` SignatureMethod values. It signs canonical SignedInfo with an
empty context. The XML reference digest is also SHA-512. Use a standalone
DER SubjectPublicKeyInfo for key exchange. [RFC 9881 §8.3](https://www.rfc-editor.org/rfc/rfc9881.html#section-8.3)
excludes HashML-DSA from PKIX. `DCCMLDsaKey.VerifyEmbedded(xml)` checks
integrity without establishing the signer's identity.

### Portable SLH-DSA

Reference `DCC.Portable/DCC.Portable.csproj` and use `DCCSlhDsaKey` to
generate a standard `SlhDsa` key or import a trusted DER SubjectPublicKeyInfo.
All twelve pure SLH-DSA variants are available (SHA2 and SHAKE, 128/192/256,
small and fast). The portable provider signs canonical SignedInfo directly.

```csharp
using var signer = DCCSlhDsaKey.GenerateKey(SlhDsaAlgorithm.SlhDsaShake128f);
var provider = DCCSlhDsaKey.GetProvider(signer);
var xml = dcc.SignToXmlString(signer);

// In production, provision the verifier with the trusted SPKI separately.
using var verifier = DCCSlhDsaKey.ImportSubjectPublicKeyInfo(signer.ExportSubjectPublicKeyInfo());
var result = DCCXmlSignature.Verify(xml, verifier, policy: DCCSignaturePolicy.RequirePostQuantum);
```

`SlhDsaSignatureProvider.Auto` selects `DotNet` when `SlhDsa.IsSupported`
is true and `Portable` otherwise. Pass either provider explicitly to require
it. Selection happens before the operation. Invalid keys or signatures never
trigger a retry with a different provider. The core library retains its
platform-only behavior and has no Bouncy Castle dependency.

Use `DCCSlhDsaKey.VerifyEmbedded(xml)` to check integrity with embedded
`dsig11:DEREncodedKeyValue` keys. This does not establish signer identity.
The portable importer requires an exact [RFC 9909](https://www.rfc-editor.org/rfc/rfc9909.html)
algorithm identifier with absent parameters. X.509 key extraction still
depends on the platform.

### HashSLH-DSA

`DCCHashSlhDsaKey` supports all twelve [RFC 9909](https://www.rfc-editor.org/rfc/rfc9909.html)
profiles. Use its static factory methods for .NET only or the following
`DCC.Portable` methods for automatic provider selection.

```csharp
using var signer = DCCSlhDsaKey.GenerateHashKey(SlhDsaAlgorithm.SlhDsaShake128f);
var xml = dcc.SignToXmlString(signer);
using var verifier = DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo(signer.ExportSubjectPublicKeyInfo());
var result = DCCXmlSignature.Verify(xml, verifier);
```

Pass the original message to `SignData` and `VerifyData` with the same optional
context (up to 255 bytes). The provider applies SHA-256 or SHAKE128 for 128,
SHA-512 or SHAKE256 for 192 and 256. Pure and prehash keys have distinct
SPKI identifiers. The DCC.TS/DCC.NET XML profile uses `urn:oid:` followed
by the HashSLH-DSA OID for SignatureMethod and signs canonical SignedInfo
with an empty context. The XML reference digest remains SHA-512.

### Private keys for SLH-DSA, HashSLH-DSA and HashML-DSA

All 27 profiles support raw keys and PKCS#8 in DER or PEM, with optional
password protection for PKCS#8. The factories below are in `DCC.Portable`.
They accept an optional provider as the last argument.

| Profile | Raw export | Raw import | Encrypted PEM import |
| --- | --- | --- | --- |
| SLH-DSA | `ExportSlhDsaPrivateKey()` | `DCCSlhDsaKey.ImportSlhDsaPrivateKey` | `DCCSlhDsaKey.ImportFromEncryptedPem` |
| HashSLH-DSA | `ExportRawPrivateKey()` | `DCCSlhDsaKey.ImportHashSlhDsaPrivateKey` | `DCCSlhDsaKey.ImportHashFromEncryptedPem` |
| HashML-DSA | `ExportRawPrivateKey()` | `DCCMLDsaKey.ImportHashMLDsaPrivateSeed` | `DCCMLDsaKey.ImportHashFromEncryptedPem` |

For example, to exchange a HashML-DSA key with DCC.TS, use a password from
your secret store and choose the iteration count according to local policy.

```csharp
using var signer = DCCMLDsaKey.GenerateHashKey(MLDsaAlgorithm.MLDsa65);
var pbe = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000);
var pem = signer.ExportEncryptedPkcs8PrivateKeyPem(password, pbe);
using var restored = DCCMLDsaKey.ImportHashFromEncryptedPem(pem, password);
var xml = dcc.SignToXmlString(restored);
```

For DER use `ExportPkcs8PrivateKey()` or `ExportEncryptedPkcs8PrivateKey(password, pbe)`.
The matching prehash factories are `ImportHashPkcs8PrivateKey(der)` and
`ImportHashEncryptedPkcs8PrivateKey(password, der)`. For plaintext PEM use
`ExportPkcs8PrivateKeyPem()` and `ImportHashFromPem(pem)`. Omit `Hash` in
these import names for pure SLH-DSA. The platform-only prehash classes
`DCCHashSlhDsaKey` and `DCCHashMLDsaKey` also expose the unprefixed PKCS#8
imports and `ImportRawPrivateKey(algorithm, raw)`.

Raw imports require an explicit algorithm. Both SLH-DSA modes use the full
64-, 96- or 128-byte private key. PKCS#8 distinguishes the two modes by
OID. HashML-DSA supports the DCC.TS seed-only encoding (32 bytes, tagged
`[0]` inside PKCS#8). Expanded ML-DSA keys are unsupported. Dispose keys
after use and clear raw and plaintext DER buffers with
`CryptographicOperations.ZeroMemory`. Plaintext PEM strings cannot be
reliably erased.

### Portable Composite ML-DSA

Reference `DCC.Portable/DCC.Portable.csproj` (package
`org.GraphDefined.Vanaheimr.DCC.Portable`) to enable all 18
[RFC 10073](https://www.rfc-editor.org/rfc/rfc10073.html) profiles. The core
library remains independent of Bouncy Castle. The portable provider uses
Bouncy Castle for ML-DSA, ECDSA, EdDSA and SHAKE, and .NET for RSA.

```csharp
using var signer = DCCCompositeKey.GenerateKey(CompositeMLDsaAlgorithm.MLDsa87WithEd448);
var provider = DCCCompositeKey.GetProvider(signer);
var xml = dcc.SignToXmlString(signer);

// In production, provision the verifier with the trusted SPKI separately.
using var verifier = DCCCompositeKey.ImportSubjectPublicKeyInfo(signer.ExportSubjectPublicKeyInfo());
var result = DCCXmlSignature.Verify(xml, verifier, policy: DCCSignaturePolicy.RequireHybrid);
```

Both factory methods accept `CompositeSignatureProvider.Auto` (default),
`DotNet` or `Portable`. Auto checks platform support before generation or
import. An operation failure never triggers a retry with a different provider.
To force the portable implementation, pass `CompositeSignatureProvider.Portable`
as the second argument. The key retains the selected implementation for its
lifetime.

#### Private composite keys

Use encrypted PKCS#8 for storage. Supply a password and a `PbeParameters`
instance according to your application's key protection policy.

```csharp
Byte[] encrypted = signer.ExportEncryptedPkcs8PrivateKey(password, pbeParameters);
using var restored = DCCCompositeKey.ImportEncryptedPkcs8PrivateKey(password, encrypted);
String signedXml = dcc.SignToXmlString(restored);
```

The standard `CompositeMLDsa` export methods work with portable keys. The
corresponding `DCCCompositeKey` imports accept an optional provider as their
last argument. Private key export requires a signing key.

| Format | Export on the key | Import on DCCCompositeKey |
| --- | --- | --- |
| Encrypted PKCS#8 DER | `ExportEncryptedPkcs8PrivateKey` | `ImportEncryptedPkcs8PrivateKey(password, der)` |
| Encrypted PKCS#8 PEM | `ExportEncryptedPkcs8PrivateKeyPem` | `ImportFromEncryptedPem(pem, password)` |
| PKCS#8 DER | `ExportPkcs8PrivateKey` | `ImportPkcs8PrivateKey(der)` |
| PKCS#8 PEM | `ExportPkcs8PrivateKeyPem` | `ImportFromPem(pem)` |
| RFC 10073 raw | `ExportCompositeMLDsaPrivateKey` | `ImportCompositeMLDsaPrivateKey(algorithm, raw)` |

PKCS#8 carries the algorithm OID. For raw keys, obtain the algorithm from
trusted metadata. Clear plaintext byte buffers with
`CryptographicOperations.ZeroMemory` in a `finally` block. Plaintext PEM
strings cannot be reliably cleared. Keep private keys out of logs and XML.

`DCCCompositeKey.VerifyEmbedded(xml)` uses the same XML verifier with provider
selection for embedded composite `DEREncodedKeyValue` elements. This checks
integrity only. Use a separately trusted key to authenticate the signer.
X.509 certificate key handling remains platform dependent.

## Requirements & Build

- **.NET SDK:** `.NET 11.0` (`11.0.100` or newer, configured via [`global.json`](global.json) with `<Features>$(Features);runtime-async=on</Features>`)
- **Sibling Dependency:** Expects `MetrologicalCBOR.NET` checked out next to this repository (`../MetrologicalCBOR.NET`).

```bash
dotnet restore DCC.slnx
dotnet build DCC.slnx --configuration Release
dotnet test DCCTests/DCCTests.csproj --configuration Release
```

---

## License & Third-Party Schema Notice

- **Library Source Code:** Licensed under the **[Apache License, Version 2.0](LICENSE)** (`Copyright (c) 2023-2026 GraphDefined GmbH`).
- **Bundled PTB XSD Schemas:** The unmodified XML Schema files (`dcc.xsd`, `SI_Format.xsd`, `xmldsig-core-schema.xsd`) in [`DCC/Schemas/v3.4.0/`](DCC/Schemas/v3.4.0/) are copyright Physikalisch-Technische Bundesanstalt (PTB) and distributed under the **[GNU Lesser General Public License v3.0](DCC/Schemas/v3.4.0/COPYING.LESSER)**; see [`NOTICE`](NOTICE) for full details.
- **References:**
  - Official PTB DCC Portal: https://ptb.de/dcc/
  - Official PTB XSD Repository: https://gitlab1.ptb.de/d-ptb/dcc/xsd-dcc
  - Digital Calibration Certificate Wiki: https://dccwiki.ptb.de/en/home
  - DCC Cross-Implementation Conformance Tests: https://github.com/Vanaheimr/DCCConformanceTests
  - Vanaheimr DCC.TS (TypeScript Counterpart): https://github.com/Vanaheimr/DCC.TS
  - Metrological CBOR (.NET Reference Implementation): https://github.com/Vanaheimr/MetrologicalCBOR.NET
