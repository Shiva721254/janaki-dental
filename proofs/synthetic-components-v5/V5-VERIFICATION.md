# Janaki Dental V5 isolated interactive component checkpoint

## Scope and baseline

Owner approved V5 parallel clinic/mobile/appointment improvements and interactive browser verification. Verified source baseline: develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; inherited CI `52111781676` previously green. V4 exact hosted-tested parent `c429d79f5fabb568f06eeff7a304d35bd1056a9f`, run `52136237453` passed WASM packaging and startup. V5 proof retained separate from production code. No API connection, data persistence, live appointment submission, actual clinical workflow, payment activation, deployment or merge.

## V5 functionality

- Clinic and mobile: same synthetic patient repository is explicitly composed for these two preview components only. Confirmed fictional registration appears through the mobile directory read model (ID, name, status projection, no phone token search). Cancelled/previewed or denied registration does not change it; separate sessions/reload reset state. Mobile preview modes clear rendered state and reject invalid preview values. Synthetic access controls are not real authentication/authorization. Independent appointment and treatment fixture models are not cross-synchronized.
- Appointment lab: scheduled-only rescheduling with independent editor, preview/confirm/edit/discard, original slot preserved on conflict, patient/treatment/duration fixed during editing, day navigation across three fictional days, responsive layout and focus handling; service tests cover lifecycle and boundaries.
- Clinical and billing concepts remain V4 fictional UI only; P04/E06 and P05 gates remain held.
- Preview shell focus/skip navigation and initial loading semantics improved. Brand monograms remain placeholders.

## Local validation

Installed .NET 10 SDK 10.0.403; offline restore against existing approved cache, same proof-local central package versions (10.0.16). Strict Release rebuild (EnforceCodeStyleInBuild=true, AnalysisLevel=latest-recommended, Deterministic=true) passed 0 warnings, 0 errors. Executed 223 assertions: clinic 21, mobile 40, appointments 100, clinical concept 21, billing concept 31, static Razor render 10. Previously pinned exact project analyzer rerun on 37 handwritten C# syntax trees including trailing Razor code blocks: 0 diagnostics. This is bounded evidence, not generated Razor markup expressions, actual security/role/medical validation, full WCAG/physical device/installed PWA acceptance, or production architecture assurance.

The V5 hosted-only branch-filtered workflow reuses existing reviewed action pins and read-only contents permissions, without persisted credentials, external provider, deployment, release artifact or modification of existing workflow files. It packages only the isolated proof and executes a zero-dependency Chromium CDP interactive harness against a temporary loopback static server; local MSBuild task-host IPC remains blocked as previously verified. Hosted evidence must be read back from exact candidate/run; no unexecuted browser or full accessibility test may be marked accepted.

## Preserved gates and limitations

P00/P01/P02 accepted; P03 conditional 5/8; P04/P05 held; P06 standalone conditional. E06, WP06-AT-04, full WP06-AT-12, WP07, WP08/R9, V16/V18, OFF-02/OFF-05, OP-02 and other open requirements remain mandatory. No merge/deployment of any kind or activation of real integrations; no real records, no clinical decisions, no real billing or payment. QA browser results will be bounded synthetic proof, not integrated operational application acceptance.

Browser harness local Node syntax check passed; independent TypeScript AST scanner counted 94 function-like bodies, zero exceeding the 10 physical body-line threshold. Harness author additionally checked statement packing. Exact browser results pending hosted execution (pointer/keyboard flows and native-select DOM change events at 320 CSS px, geometry of all 5 sections at 1280 and 320).

## Browser run 1 and remediation

Exact run 52137759383 on `39fb30ab489182f9b509d6ccf8a0b0cda4531120` passed hosted action policy, build, 223 assertions and WASM packaging; browser passed 18 checks before timing out on the post-cancellation clinic search expected no-match message. The harness triggered form submit via CDP Enter without a character event. R02 uses the actual labelled Search button after filling and retains the required no-match and role-denial assertions. Timeout diagnostics now show bounded actual selector text. Node syntax / 94 function-body line checks passed. No product behavior change, disabled assertion or acceptance claim; full keyboard submission remains pending. Fresh exact hosted run required.

## Browser run 2 and remediation

Exact run 52138178462 on `fd11dc4f905ec03cf75c5dbcd3c944f5b30ad0c1` passed hosted build, 223 assertions and WASM packaging. 54 actual browser checks passed, including full clinic cancellation/confirmation/role denial, shared mobile patient search/filter/lock/reset, appointment conflict rejection retaining original, successful reschedule, discard and status workflow. The clinical draft was rendered correctly, but caption assertion expected an ASCII hyphen while the actual exact source uses U+2014 (em dash); observed text was "Demonstration draft — not saved". R03 matches the exact source caption using Unicode escape, and the same exact punctuation in the billing review heading. No application changes, no weakened assertions. Node syntax verification passed. Full browser suite not yet passed; fresh exact run required.
