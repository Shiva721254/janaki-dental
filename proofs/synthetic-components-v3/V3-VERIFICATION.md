# Janaki Dental: V3 isolated Blazor component review

## Scope and baseline

Owner approved continuing isolated clinic, mobile, appointment and independent QA work. Verified develop: `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; inherited CI `52111781676` previously green. V2 review parent: `8b1a4db2216847dbbdcaf6912dc35ba6d8ec1c34`. The current local checkout of the actual clinic project is older; no files there were changed. Current remote project files and package versions were inspected at the pinned develop commit.

This is a proof-only Razor component library, console check runner and standalone WebAssembly preview candidate. It uses .NET 10 and the same pinned Microsoft.AspNetCore.Components.Web/WebAssembly version 10.0.16 as the application. It does not replace or integrate with the existing clinic UI, client, appointment management services, contracts, database or API. No real patient records, real authentication, persistence, synchronization, payment, operational booking, staging or production use. Each workspace uses independent fictional fixtures; no cross-component data synchronization or clinical business-rule approval.

## Workstreams

- Clinic: reusable ClinicPatientPanel, focused synthetic patient service and in-memory repository interfaces, role-scoped search, inactive patient status, preview/edit/cancel/confirm registration, duplicate/invalid checks, focus feedback.
- Mobile: reusable MobileWorkspacePanel with fixture-only IMobileReadModel, schedule/status and patient filters, catalogue, fictional access and unavailable/locked states with cleared searches, focus handling and scoped CSS. Not an installed PWA.
- Appointments: focused service/repository contracts, immutable synthetic model, fixed fictional clinic-time fixtures, date/duration and conflict rules, booking/status/rescheduling operations and negative tests. AppointmentPanel exposes booking, status changes, conflicts and reset, but not rescheduling in UI.
- QA: separate runnable assertion console, static Razor render checks, pinned source analyzer and WebAssembly packaging attempt. No production code or existing CI workflow changes.

## Reproduce the local checks

From the V3 folder, with .NET 10 SDK and the approved package cache available (the supplied NuGet.Config intentionally has no network sources):

```powershell
dotnet restore .\Checks\Checks.csproj --source "$env:USERPROFILE\.nuget\packages" --packages "$env:TEMP\janaki-v3-packages" -p:NuGetAudit=false
dotnet build .\Checks\Checks.csproj --no-restore -c Release
dotnet run --project .\Checks\Checks.csproj --no-build -c Release
```

Local run used a short writable cache at C:\workspace\jdc-v3-nuget-cache, installed SDK 10.0.403, runtime 10.0.14, and previously cached packages; no packages were fetched from the network. NuGet audit was not run for this offline verification; dependency/security and application CI gates are still outstanding.

## Verification checkpoint

Final build of SyntheticComponents and Checks succeeded: 0 warnings, 0 errors. Executed 131 assertions: clinic 21, mobile 24, appointment 80, static Razor render 6. The static checks used HtmlRenderer and checked expected fictional markers in all three actual rendered components; they do not prove interactive browser behavior or browser accessibility.

The exact pinned project analyzer (MethodLengthAnalyzer, ImplementationLineCounter, GeneratedPathFilter, DiagnosticDescriptors and analyzer release metadata) was retrieved from develop, independently built in a separate workspace and executed against 23 handwritten C# syntax trees, including extracted trailing Razor @code blocks. First pass found two SS002 statement-packing violations in the clinic component; both were corrected without weakening the analyzer. Final scan: 0 diagnostics. This is bounded source analysis, not a full application architecture gate; markup event expressions and generated Razor are not included in the extra extracted-block scan. Final console build and 131 assertions rerun after remediation.

Standalone WebAssembly preview was prepared; restore succeeded. Packaging blocked on the local MSBuild task host ComputeWasmBuildAssets (MSB4216 and MSB4027) on both attempts, including a short package-cache path. No workaround or gate bypass was applied. No interactive V3 browser test or deployable WASM output is claimed. V2 HTML prototypes remain the independently browser-tested reference.

The preview host uses locally packaged Blazor framework assets, not a clinic API or real provider. If packaging works in an authorized environment, run only as an isolated local preview with loopback binding and synthetic data; do not activate any service workers, external integrations, public hosting or deployments.

## Outstanding gates

P00/P01/P02 accepted; P03 conditional 5/8; P04/P05 held; standalone P06 WP01–WP07 conditionally accepted. E06, WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18 and all other original gates remain mandatory. No merge, deployment, live integration, real patient data, live appointment submission, payment activation, unrelated service change or unattended deployment activation. Browser/device/accessibility, integrated authorization, database concurrency, actual offline/encryption/PWA, end-to-end testing and specialist review are not accepted by this proof.
