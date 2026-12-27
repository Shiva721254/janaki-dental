# JDC-V11 isolated functional proof — 27 December 2026

Owner approved six parallel workstreams, prioritizing Clinic, Appointments and Mobile. Fictional review data only. No clinic/API/payment integration, VPS work, deployment, merge or formal acceptance.

## Verified baseline

- Develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`, push CI `52111781676` successful.
- V10 exact candidate `84172459bc696634f74dee27b1fb7cf15d865b12`, isolated CI `52154978682` successful; separate evidence `b6d908146c369fb351c38bea567712655e29d9ec` recorded 937 assertions and 738 bounded browser checks.
- All 113 local V10 source files were independently compared against exact GitHub tree blob SHA-1s and match. V11 is a separate proof directory; no existing source overwritten.

## Functionality and verification

| Workstream | Isolated V11 functionality | Local checks |
|---|---|---:|
| Clinic | Status-scoped fictional visit review, exact selection guards, stale/ambiguous record rejection and profile/role reset | 197 (+40) |
| Mobile | Chair plus status filter, scoped reminder/profile selection, unchanged all-day totals and scope reset | 229 (+21) |
| Appointments/reception | Read-only due/upcoming/checked-in handover at user-selected demo time; exact current snapshot check for lifecycle transitions | 318 (+33) |
| Administration/billing | Read-only prioritized attention projection, stale then unreviewed then unprepared; no payment or invoice | 195 (+7) |
| Public website | Read-only navigation destination assertions in both browser engines; unchanged actual website source | hosted execution pending |
| QA | Existing clinical concept/static-render/cross-workspace regression retained | 99 (unchanged) |

Combined strict Release build: zero warnings/errors; 1,038 assertions passed (+101). Pinned 10-line method analyzer: 89 syntax trees, zero diagnostics. Independent clinic (977 total, +40) and mobile (958 total, +21) isolated regression runs passed. Independent read-only review of billing, public-source navigation and browser-script changes found no blocking issue. Intermediate combined compile failed while appointment files were still being created; subsequent strict warnings were fixed, not suppressed. Browser script syntax checks passed.

Local Preview restore passed, but WebAssembly build failed MSB4216/MSB4027 (`ComputeWasmBuildAssets` isolated task-host initialization). This is an environment limitation, not a local browser pass. Hosted loopback-only browser verification required for exact V11 candidate; do not infer success from V10. Destination checks do not click links, nor do they constitute full accessibility or staging tests.

## Retained gates

P00/P01/P02 accepted; P03 conditional milestone only (5/8 formal), P04/P05 held; P06 standalone WP01–WP07 conditionally recognized. E06, WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and all other outstanding gates remain mandatory. No real data, real clinic action, billing or payment activation, release, actual staging authentication, physical installed device/OS testing, actual zoom or screen reader acceptance.
