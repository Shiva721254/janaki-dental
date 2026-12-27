# Janaki Dental V4 isolated component QA checkpoint

## Authorized scope and baseline

Owner approved V4 parallel review-only component and WASM verification. Current verified develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; inherited CI `52111781676` previously green. V3 parent `cd1c26741792b8555186f3b6a3e08871253dd61b`. This V4 proof is separate from src/ and the actual clinic application. V3 and develop not modified. No merge or deployment approved.

## V4 implementation

- Existing V3 clinic, mobile and appointment components retained; preview navigation adds clinical and billing concepts.
- Clinical visual concept: 28 numbered fictional visual slots, not a clinical odontogram or real tooth coding; fixed non-clinical marker selection/preview/reset, no real notes or medical decision rules. P04 and E06 remain held.
- Billing concept: in-memory fictional NPR catalogue/draft, exact decimal arithmetic, bounded quantity, duplicate consolidation, remove/reset and draft preview. No actual prices, bill/invoice issuance, tax decision, account, provider, payment or integration. P05 remains held.

## Exact local verification, before hosted attempt

Windows, .NET SDK 10.0.403; local cached packages pinned to project version 10.0.16. Restore from existing approved cache only (NuGet online audit was not run). SyntheticComponents + Checks release build: **0 warnings, 0 errors**. Console checks executed: clinic 21, mobile 24, appointment 80, clinical concept 21, billing concept 31, static Razor render 10 = **187 assertions passed**. Static HtmlRenderer confirms markers in five components but does not execute browser interactions. Actual clinical/billing rules, UI accessibility, roles, data integration and persistence not accepted.

Pinned SS-STD-001 Roslyn analyzer previously built directly from exact develop source; rerun against V4 handwritten C# and extracted trailing Razor @code blocks: **34 syntax trees, 0 diagnostics**. Bounded static audit (not generated Razor markup expressions, architecture/coverage, security certification or formal acceptance).

## WebAssembly investigation

V3 packaging errors MSB4216 and MSB4027 reproduced independently in a separate short-path source copy with the installed SDK and cached packages. Diagnostic log reported UnauthorizedAccessException on named-pipe connection preceding external NET/x64 ComputeWasmBuildAssets task host launch. Minimal independent TaskHostFactory Message probe also failed with MSB4216; ordinary in-process Message probe succeeded. This isolates an execution-host IPC restriction rather than a source/restore/Windows long path problem. No SDK changes, permission changes, security bypass, task-host override, service restart or OS upgrade. No successful local WASM package or interactive V4 browser run claimed.

A separate, branch-filtered GitHub-hosted CI-only workflow is proposed for this isolated proof to compile the exact candidate, execute checks, package and run a bounded local-loopback browser startup smoke. It uses existing reviewed immutable checkout/setup-dotnet pins, read-only contents permission, no persisted credentials, no secrets, no deployment, no uploaded release artifact, no external service activation, no modifications to existing CI or deploy workflow. Hosted outcome is unverified at this checkpoint and must be checked from exact commit/run. Browser startup markers are bounded evidence, not full interactive workflows.

## Gates unchanged

P00/P01/P02 accepted; P03 conditional 5/8; P04 D01–D06/D08 held (D07 reported closed), E06 specialist decision held; P05 B01–B10 held; P06 standalone WP01–WP07 conditionally recognized. WP06-AT-04, full WP06-AT-12, WP07, WP08/R9, V16/V18, OFF-02/OFF-05, OP-02 and other open requirements remain mandatory. No merge, production/preview deployment, real patient data, live appointment submission, actual clinical workflow integration, payment activation, unrelated service change or unattended deployment activation.

## Hosted attempt 1 and remediation

Exact run 52135806046 on `fde2dd0917552cfeb27fe5e0dc2fa4f65ced210c` failed at restore (NU1008); the repository central package management inherited by proof projects rejected inline version attributes. Action policy passed; packaging/browser steps were skipped. Added proof-local central package versions with identical 10.0.16 pins and removed inline versions. This does not change repository-wide policy. Fresh local build with EnforceCodeStyleInBuild=true, AnalysisLevel=latest-recommended and Deterministic=true found seven CA1859 test fixture type diagnostics; replaced only concrete test-fixture local/factory declarations, preserving service/repository contracts. Final strict rebuild 0 warnings, 0 errors; 187/187 assertions; pinned analyzer rerun 34 trees / 0 diagnostics. New exact hosted run required.
