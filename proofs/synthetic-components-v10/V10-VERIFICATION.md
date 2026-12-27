# V10 isolated source verification — 27 December 2026

Review inputs: develop e9f6483fefd9e0b4e95b987b4e522005c0352e54; exact V9 green baseline 86dd5b15150814aabdde9cbc335957c82d57cf4d, hosted run 52152182348. All 100 copied V9 source files were independently compared byte-for-byte to GitHub before editing. V10 is an isolated review branch, not an actual clinic application integration or deployment.

## Local strict integrated checks

Release deterministic rebuild, EnforceCodeStyleInBuild=true and AnalysisLevel=latest-recommended: **0 warnings and 0 errors**. Existing pinned SS-STD-001 method analyzer: **79 syntax trees, 0 diagnostics**. Tests executed using the existing local .NET/NuGet cache.

| Area | Passed |
|---|---:|
| Clinic | 157 |
| Mobile | 208 |
| Appointments | 285 |
| Clinical concept | 21 |
| Billing concept | 188 |
| Static render | 10 |
| Cross-workspace | 68 |
| Total | **937** |

V9 total: 768; delta +169. Cross-workspace proof includes booking, capacity, shared mobile dashboard, dentist follow-up acknowledgment, completion, billing preparation/reconciliation and reset without clinical/financial writes. Three scope-specific invalid-ID/duplicate appointment assertions were added after independent review; exact numeric and focus browser checks were strengthened. Independently reviewed clinic/appointments/root scenario, mobile/appointment scope and billing summary. The earlier concurrent intermediate build failed before mobile source finished; final complete-source build and independent isolated workstream builds passed.

## Hosted evidence pending at source preparation

Hosted checks must be completed and evidenced for this exact review commit. V9 hosted baseline: 261 staff Chromium; 261 public Chromium and 129 Firefox. V10 expands staff functional checks and public keyboard traversal and form horizontal containment; expected public 263 Chromium/143 Firefox. No actual browser zoom, screen reader, authenticated staging, security-header validation or deployment is claimed. The hosted isolated workflow starts temporary loopback-only applications, with no staging credentials, patient data or write-capable integrations.

See V10-TRACEABILITY.md and PUBLIC-WEBSITE-REVIEW.md. P00/P01/P02 remain accepted; P03 conditional 5/8; P04/P05 held; P06 standalone WP01–WP07 conditionally recognized. E06, WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and all other outstanding gates remain mandatory. No merge, production release, live appointment, payment, patient data or deployment authorization.
