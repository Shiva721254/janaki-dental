# V6 hosted verification result — 27 December 2026

Exact candidate `3f878c41d7c9a76125e6e18ba45d6826c1bd9db9`, on `review/jdc-synthetic-components-v6-20261227`.
[Hosted run 52139624316](https://github.com/Shiva721254/janaki-dental/actions/runs/52139624316), job 161225271848, completed success on first hosted run. Checkout ID and final logs verified independently.

- Reviewed immutable Node.js 24 action pin policy passed (4 pins); read-only contents permission; no persisted credentials.
- Hosted release build 0 warnings, 0 errors; 322 assertions passed: clinic 44, mobile 75, appointments 132, clinical concept 21, billing concept 31, static render 10, cross-workspace 9.
- WASM build 0 warnings/errors, temporary publish and loopback startup passed; optional wasm-tools workload absent, publish not fully optimized.
- 110 bounded Chromium browser checks passed (V5 retained regression plus V6 extensions): all 5 sections at 1280 and 320 CSS px, labelled inputs and bounded keyboard/focus, clinic registration/cancel/role denial/profile/encounter preview/discard, new mobile profile and marker conflict/retain remote/reset/lock state, appointment reschedule conflict preserving original, status changes, cancellation discard/confirm, cancellation history and use of new fictional clinic registration in appointment selection, clinical draft/reset, billing draft/removal, reload reset.
- No local/session data or service worker registrations, external page requests or browser runtime errors observed.
- Separate local strict rebuild 0 warnings/errors, 322 assertions; pinned analyzer audited 42 handwritten C# or trailing Razor @code trees with 0 diagnostics, JavaScript syntax checked. Test-only CA1859 corrected before candidate commit; no application interface changed.
- No real data, actual offline synchronization, real authentication, live appointment submission, provider/payment activation, deployment or merge. Shared directory is synthetic memory only; appointment schedules and fixture mobile agenda remain separate and history resets when leaving appointment workspace. Full accessibility/keyboard, physical device, installed PWA/offline gates, operational constraints and specialist review remain open; historical local Windows WASM task-host restriction not bypassed.

Formal states preserved: P00/P01/P02 accepted; P03 conditional 5/8; P04/P05 held; P06 standalone conditional. E06, WP06-AT-04, full WP06-AT-12, WP07, WP08/R9, V16/V18, OFF-02/05, OP-02 and every other outstanding gate remain mandatory.
