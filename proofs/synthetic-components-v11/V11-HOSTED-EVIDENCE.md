# JDC-V11 hosted evidence — 27 December 2026

Exact candidate 9b7b9e2795d06828418eada3c50a5a6558ab6596, review branch review/jdc-synthetic-components-v11-20261227. GitHub Actions run 52156733258 completed successfully; both jobs green. Develop independently rechecked unchanged at e9f6483fefd9e0b4e95b987b4e522005c0352e54 (CI 52111781676 green). Candidate comparison against V10 evidence b6d908146c369fb351c38bea567712655e29d9ec: 125 added paths, confined to proofs/synthetic-components-v11 and branch-specific isolated workflow. All 124 proof files matched local computed Git blob SHA-1s. All 113 V10 source files matched exact remote blobs at 84172459bc696634f74dee27b1fb7cf15d865b12.

| Verified scope | Passed |
| --- | ---: |
| Synthetic assertions (same local/hosted suite, not additive) | 1038 |
| Staff Chromium | 347 |
| Public Chromium | 275 |
| Public Firefox | 155 |
| Total bounded browser checks | 777 |

Staff job 161280032240: strict Release check build zero warnings/errors; isolated WASM package built and published to transient runner directory zero warnings/errors; 1038 assertions and 347 browser checks. No external page requests observed or permitted, no runtime errors observed. Public job 161280031961: 275 Chromium and 155 Firefox checks, exact local navigation destinations verified on six routes each at two bounded viewport widths. Chromium 1280/320 CSS px, Firefox 1280/500 CSS px. Firefox observed 83 app GET/HEAD requests, 70 blocked non-app attempts (may include browser background attempts), no non-read-only app requests attempted. Both browser engines executed. Public submission maintained disabled; no actual link navigation test claimed for newly added destination assertions.

Independent read-only reviews of appointment/reception, clinic/mobile and billing/public/browser found no blocking correctness findings. Snapshot checks are a single-session bounded simulation, not production transactional concurrent compare-and-swap. Clinic isolated +40 and mobile isolated +21 assertions; combined 1038 (+101 vs V10); 777 browser checks (+39 vs V10). Pinned 10-line method analyzer 89 syntax trees, zero findings; four browser scripts passed syntax checks. Local Windows task-host MSB4216/MSB4027 failed WASM packaging; exact hosted runner succeeded instead. Optional additional tests: explicit chair-filter reset of reminder, individual priority classification.

CI: https://github.com/Shiva721254/janaki-dental/actions/runs/52156733258
Candidate: https://github.com/Shiva721254/janaki-dental/commit/9b7b9e2795d06828418eada3c50a5a6558ab6596

P00–P02 remain accepted; P03 conditional 5/8; P04/P05 held; P06 standalone WP01–WP07 conditionally recognized. E06, WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and all other gates remain open. No real patient or financial data, live integrations, merge, actual staging/production deployment, production concurrent durability, offline conflict handling, installed device/OS validation, actual zoom or screen reader acceptance. The V11 candidate is a synthetic review checkpoint, not a feature-complete clinical release.
