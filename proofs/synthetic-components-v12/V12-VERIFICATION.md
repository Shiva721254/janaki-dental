# JDC-V12 isolated connected workflow proof — 27 December 2026

Owner approved six parallel workstreams, prioritizing connected Clinic, Appointments and Mobile workflows. Fictional review data only. No clinic/API/payment integration, VPS work, deployment, merge or formal acceptance.

## Verified baseline

- Develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`, existing green CI `52111781676`.
- V11 exact candidate `9b7b9e2795d06828418eada3c50a5a6558ab6596`, hosted CI `52156733258` successful; separate evidence `68be8742b21132d6e75e9261868f97551f50a395` recorded 1,038 assertions and 777 bounded browser checks.
- All 124 local V11 source files independently compared against exact GitHub tree blob SHA-1s and matched. V12 proof uses a separate directory; no existing source overwritten.

## Functional scope and verification

| Workstream | Isolated V12 capability | Local assertions |
|---|---|---:|
| Clinic | Completed-visit handover preview/review/discard after explicit template and follow-up review, exact appointment selection and duplicate rejection | 240 (+43) |
| Mobile | Search shared fictional agenda by ID or name alongside chair/status, full-day counters retained, scoped marker/profile transitions and reset | 260 (+31) |
| Appointments/reception | Exact current queue-item navigation into agenda; prepare reschedule without mutation, preserve confirmation and conflict checks | 349 (+31) |
| Administration/billing | Aggregate, date-scoped agenda and illustrative billing work summary; print-media styling, no identities or amounts displayed | 209 (+14) |
| Public website | Read-only proof of selecting approved fictional form values locally, submission disabled, privacy-link keyboard navigation and fresh request reset; actual public site unchanged | hosted pending |
| QA | Clinical concept 21, static render 13 (+3), cross-workspace 68 | 102 (+3) |

Combined strict Release build: zero warnings/errors; 1,160 assertions passed (+122). Pinned 10-line method analyzer: 96 source/extracted Razor syntax trees, zero findings. Five browser scripts passed syntax checks. Independently compiled and tested clinic 1,081 (+43), mobile 1,069 (+31), appointments 1,069 (+31) against separate V11 copies. The initial integrated strict build raised CA1859 on two private test helpers; concrete fixture parameter types corrected without suppressions. The final combined build passed.

Hosted exact-head WASM packaging and loopback-only browser verification required. Print-media emulation checks styling, not an actual print dialog, PDF or physical printed output. Public example values are selected through the test DOM; actual keyboard navigation to local privacy page is separately checked. No form submission, live website change or live appointment is authorized. The administration report combines two read-only projections in a single-session fictional preview; not an atomic production report. All new actions are reversible fixture-only simulations, not clinical or financial decisions.

## Retained gates

P00/P01/P02 accepted; P03 conditional milestone only (5/8 formal), P04/P05 held; P06 standalone WP01–WP07 conditionally recognized. E06, WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and all other outstanding gates remain mandatory. No real data, real clinic action, billing or payment activation, release, actual staging authentication, installed device/OS testing, actual zoom or screen reader acceptance.
