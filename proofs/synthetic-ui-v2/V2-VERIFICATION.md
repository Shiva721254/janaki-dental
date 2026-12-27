# Janaki Dental — synthetic UI parallel batch V2 verification (27 December 2026)

Owner authorized isolated clinic, mobile, appointment and independent QA work in parallel. No live integrations, merges or deployments authorized.

## Baseline and scope

Verified `develop` remained at `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; inherited post-merge CI `52111781676` previously passed all four jobs. V1 isolated review head was verified at `bb35706453077957f32a20a678e8a429562c9bb2`. V2 adds review-only artifacts under a separate directory and branch; no production implementation, persistence, real authorization, actual offline synchronization, real clinical records, live bookings, payment activation, deployment, or staging changes. No new application CI result claimed.

## Workstreams and exact local artifact SHA-256

| Artifact | SHA-256 |
| --- | --- |
| clinic-desktop.html | 2BD36F586C57E4D949C9A35966FEF853CFE390D0F29D367EC459720FB1CDB1A5 |
| clinic-mobile.html | 3CD43D60C47E605595DBB7F8E7D8F356580DB923ABDA5D26D401F4587587E103 |
| appointment-lab.html | D46975B16692FFE949837E61A903DB72A4333720319FAA1FE8E4F2BD10118292 |
| appointment-lab-tests.cjs | 6E0018022166FB810A4108F3544BE58EE9C1814B3B9C5871097D1191C5A48A27 |
| index.html | 662F4181B3F8225BED8615B6BEA3C4A49505FA1D1D25A259204F264050E9BE8C |
| verify-browser.cjs | 1AA72031C38EEA6054B0C9A4570F098F5B55C0C92ECD7010A9307916FF2B2AFE |
| verify-source.cjs | 6A85877AF02763A77416BB1E07A2955FF856C585DF08DF5F34E9B49BD816F17F |
| browser-smoke-results.json | AA76EBAF824F257BE3A23D0D4DE99FDD619D5FAA356B48126A383EB995C31990 |
| source-smoke-results.json | CE5C314CBB4D2D2A948CC63E6B61638975D40809B68494D829340F8FF4787F02 |

Local V1 desktop and mobile hashes reconfirmed unchanged. V2 scenarios are independent, with different fictional schedules, no inter-file synchronization or consistency claim. Brand monograms are placeholders; the actual approved logo is not integrated.

- Clinic: staged fictional patient registration (validate, duplicate guard, preview/edit, cancel, confirm), normalized scoped search, inactive status display, dialog/focus and denied-role UX.
- Mobile: compact review controls, section-access previews, state isolation with cleared previous rendered results, status filters and weekly agenda, patient active/inactive search, navigation and focus refinements. Read-only synthetic UI.
- Appointment lab: standalone date/agenda, fixed demo hours and chairs, duration bounds, chair/patient overlap, booking and reschedule, cancellation and status transitions, reset. These are fictional model decisions, not actual clinic hours, rules, permissions or clinical advice.

## Independent coordinator evidence executed (local Windows, Node v25.6.0, Chromium 149.0.7827.55)

- Real Playwright Chromium: 89/89 bounded checks passed (75 initial-screen checks across 3 prototypes x 5 CSS widths at 320/360/375/768/1280; 14 interaction checks including patient search/clear, appointment overlap and boundary rejection/reset, page-error and network observations). HTTP(S) requests were blocked by harness; no such requests observed. Initial-screen title, width, keyboard entry and no page errors verified; not a full keyboard, WCAG, performance or device audit.
- Appointment logic test runner independently rerun: 18/18 pass, 0 skipped. Coverage includes malformed input, valid date/time/duration, operating hours, chair/patient conflict, adjacency, cancellation, allowed statuses, rescheduling and failed mutation retention.
- TypeScript AST bounded function-body line scan: 276 function-like bodies in three prototypes and three test/helper scripts; none exceed 10 physical implementation lines under the scanner definition. Static syntax, IDs and CSP checks passed for all three HTML prototypes; no common network/storage calls matched. This is not a packing/style review, full SS-STD-001 architectural acceptance, dependency/security audit or production-grade analyzer.
- Local screenshots rendered and visually inspected at 1280 desktop, 375 mobile and 1280 appointment lab. The screenshots are local evidence files (not repository assets); no unintended overlap was apparent on these three initial views.
- Implementation-agent additional reported tests: desktop 33 mock-DOM assertions and real Chromium workflow checks, including invalid/duplicate registration, review/edit/cancel/confirm, scoped role switch, exit/restart and four views at three widths. Mobile Chromium at five widths, state and search filters, lock/section transitions, and keyboard-only search at 320 CSS px. Distinguish all author-side checks from the coordinator run.

Run again locally from this directory with Node, installed Playwright & Chromium, and TypeScript:
```
node appointment-lab-tests.cjs
node verify-browser.cjs
node verify-source.cjs
```
If modules are in an existing cache, set PLAYWRIGHT_MODULE and TYPESCRIPT_MODULE to their installed module locations and PLAYWRIGHT_BROWSERS_PATH to the installed browsers directory. No dependency installation or CI workflow changes were made.

## Outstanding boundaries

Actual device, 200%/400% real browser zoom, screen reader, full accessibility, security, concurrency/database, installed PWA/offline, formal staff validation and real clinic integration remain open. No P03/WP07 acceptance claim. P00/P01/P02 accepted; P03 conditional 5/8; P04/P05 held; P06 WP01–WP07 standalone conditional. E06, WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18 and all other original gates remain mandatory. No production release, real data, real appointment submission, payment activation, unrelated service change, unattended deployment or merge. Follow-up application-specific synthetic implementation needs applicable separate scope and gates.
