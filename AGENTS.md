# AGENTS.md — `org.GraphDefined.Vanaheimr.DCC` (`Vanaheimr/DCC.NET`)

Guidelines and invariants for AI coding agents working in this repository.

## 1. Project Overview

- **Packages / Assemblies (`.NET 11.0`, `<Features>$(Features);runtime-async=on</Features>`):**
  - `org.GraphDefined.Vanaheimr.DCC` (`DCC/`) — Core C# / .NET implementation of the **PTB Digital Calibration Certificate (DCC v3.4.0)** and **Digital System of Units (D-SI v2.3.0)** standards (independent of Bouncy Castle).
  - `org.GraphDefined.Vanaheimr.DCC.Portable` (`DCC.Portable/`) — Optional portable **RFC 10073 Composite ML-DSA** provider (`DCCCompositeKey`, supporting all 18 composite profiles plus PKCS#8 / encrypted PKCS#8 / PEM / raw key import & export via `BouncyCastle.Cryptography`).
- **Related Repositories:**
  - [`Vanaheimr/MetrologicalCBOR.NET`](https://github.com/Vanaheimr/MetrologicalCBOR.NET) (`org.GraphDefined.Vanaheimr.MetrologicalCBOR`, IANA CBOR Tag `44252` / `0xACDC`) — sibling runtime dependency (`../MetrologicalCBOR.NET`).
  - [`Vanaheimr/DCC.TS`](https://github.com/Vanaheimr/DCC.TS) (`@vanaheimr/dcc`) — the TypeScript sister implementation.
  - [`Vanaheimr/DCCConformanceTests`](https://github.com/Vanaheimr/DCCConformanceTests) — cross-implementation conformance test suite.
- **Licensing:** Library source code, build scripts, and documentation are licensed under `Apache-2.0` (`GraphDefined GmbH`, `LICENSE`). Unmodified bundled PTB & W3C XSD files in `DCC/Schemas/v3.4.0/` remain under PTB's `LGPL-3.0` (`COPYING.LESSER`) and W3C's software license, documented in `NOTICE` and packed alongside the NuGet package.

## 2. Non-Negotiable Architecture, Metrology & Cryptography Invariants

1. **Exact 128-Bit `Decimal` Metrology (`DCC/DSI/`, `DCC/Metrology/`):**
   - Represent all measurement values, interval bounds, calibration points, and piecewise-linear corrections/uncertainties (`DCCCalibrationCurve`) using exact `System.Decimal` and `MetrologicalCBOR.NET` (`MetrologicalValue`, `MeasurementUncertainty`, strongly-typed SI structs).
   - Never convert measurement values through lossy binary IEEE-754 `Double` (`Double` is restricted to GUM coverage probabilities `p`, degrees of freedom `nu`, and initial seeds prior to `Decimal` Newton-Raphson refinement).
   - Preserve verbatim D-SI unit strings (`DSIUnit.Text`) and decimal scale (significant trailing zeros such as `"800.00"`) across XML, D-SI, and CBOR Tag `44252` round-trips so XML Digital Signatures remain intact.
2. **SI Prefix-Folding Safety (`DSIUnit`):**
   - In `MetrologicalCBOR.NET`, `SIPrefix` scales the entire reading ($10^p \cdot u$), whereas in D-SI `\kilo\metre\tothe{2}` means $(\text{km})^2 = 10^6\,\text{m}^2$ and compound D-SI units (e.g. `\milli\volt\kilo\ohm\tothe{-1}`) may carry multiple prefixes.
   - Direct unscaled `SIPrefix` mapping is only valid when `Terms[0]` has exponent `1/1` and no secondary term carries a prefix; otherwise fold the net decimal exponent or scale `Decimal` values/uncertainties to `SIPrefix.None`.
3. **Hardened Offline XML & XSD Validation (`DCC/Schemas/`):**
   - Always create `XmlReader` / `XmlDocument` instances with `DtdProcessing = DtdProcessing.Prohibit` and `XmlResolver = null` (zero network or external entity resolution).
   - `DCCSchema` validates 100% offline against the embedded `dcc.xsd` (`v3.4.0-rc.4`), `SI_Format.xsd` (`v2.3.0`), and PTB's DTD-free `xmldsig-core-schema.xsd`.
4. **Classical, Post-Quantum (PQC) & Hybrid XMLDSig (`DCC/Signatures/`, `DCC.Portable/`):**
   - Preserve exact Exclusive-C14N canonical whitespace (`PreserveWhitespace = true`, unformatted UTF-8 output) on signed DCC XML payloads.
   - Maintain support across Classical (`RSA`, `ECDsa` IEEE P1363 `r||s`), native `.NET 11` PQC (`MLDsa` FIPS 204, `SlhDsa` FIPS 205), Atomic Hybrid (`CompositeMLDsa` natively + all 18 RFC 10073 profiles via optional `DCC.Portable` / `DCCCompositeKey` without adding a Bouncy Castle dependency to core `DCC`), and Dual Parallel Hybrid / Multi-Signature Co-Signing via W3C XPath Filter 2.0 (`subtract /*/ds:Signature`) under `DCCSignaturePolicy` (`RequireAllPresentValid`, `RequirePostQuantum`, `RequireHybrid`).

## 3. Verification Pipeline

Before committing or opening a PR, run the full Release verification gate (`TreatWarningsAsErrors=true` and `GenerateDocumentationFile=true` require XML doc comments on all public APIs and zero warnings):

```bash
dotnet restore DCC.slnx
dotnet build DCC.slnx --configuration Release --no-restore
dotnet test DCCTests/DCCTests.csproj --configuration Release --no-build
```

## 4. Git & Multi-Remote Push Policy

- Sign off commits (`git commit -s -m "..."`).
- **Always push to all three configured remotes** whenever pushing commits or tags:
  1. `origin` — `git@github.com:Vanaheimr/DCC.NET.git`
  2. `git1` — `ssh://git@git1.graphdefined.com:5001/Vanaheimr/DCC.NET.git`
  3. `git2` — `ssh://git@git2.graphdefined.com:5002/Vanaheimr/DCC.NET.git`

## 5. Language & Style Conventions

- Follow GraphDefined / Vanaheimr C# house style: explicit CLR type names (`String`, `Int32`, `Boolean`, `Decimal`, `Double`, `Byte`), `Nullable=enable`, and **block-scoped** namespaces (`namespace org.GraphDefined.Vanaheimr.DCC` with the file's contents indented inside it), as in Styx, COSE.NET and MetrologicalCBOR.NET. Preprocessor directives stay at column 0, also inside a namespace and a type.
- `.editorconfig` carries the indentation, the CLR type names and the namespace style. `Nullable` is an MSBuild property, and everything else is the code around you.
- Keep all source code, identifiers, XML documentation comments, error messages, commit messages, and `README.md` in **English**.
- Communicate with the maintainer in **German** unless requested otherwise.
