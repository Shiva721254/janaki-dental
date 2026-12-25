# P03 WP08 — independent integrated acceptance evidence and decision record

Date: 25 December 2026 | Project: Janaki Dental Clinic Digital Platform | JDC-REV-012 / SS-STD-001 v1.0.
Status: **review preparation only; final P03 acceptance and develop merge held**. WP01–WP05 remain accepted. WP06–WP08 remain under integrated review. This record is on a separate review branch and is not an approval, scope change, production release, WCAG certification, or claim that a manual check was executed.

## Exact evidence baseline

- Unified feature branch: `feature/p03-patients-catalogue-appointments-offline` at `933bf9a3c0083b6e90230a6b72b3b40cfcd9160e` (remote independently reconfirmed identical).
- Push CI [51794870708](https://github.com/Shiva721254/janaki-dental/actions/runs/51794870708) and post-integration CI [51796443877](https://github.com/Shiva721254/janaki-dental/actions/runs/51796443877) completed successfully. Post-integration jobs 160129448157 and 160129447715 succeeded. Logs identify the exact checked-out SHA.
- .NET: 20 analyzer, 12 architecture, 208 unit and 173 integration = 413 passed, 0 failed/skipped. Offline gate: 46 tests (17 real Chromium), 0 skipped. JS checker: 28 files, 963 functions, zero violations. Nine canonical migration scripts matched in inventory/order. Required live PG18/HTTPS API/published Blazor WASM/two-tab Chromium gate: one umbrella TAP test, one passed, none skipped. This count is not the number of staff scenarios.
- Business/application line coverage: Access 96.41% (617/640), Patients 94.51% (344/364), Catalogue 88.61% (521/588), Appointments 97.54% (198/203), all above 80%. Formatting, zero-warning build, action runtime policy, dependency and Gitleaks scans, Docker verification build/smoke and PG18 Compose verification succeeded.
- Contributor follow-up `c3a087fe7c5d67128ecdf7e3970e1b4323888a0f` on `feature/p03-wp08-r06-final-remediation`: [51804055221](https://github.com/Shiva721254/janaki-dental/actions/runs/51804055221) independently green. The difference adds migration readiness and staff catalogue reactivation/appointment cancellation assertions. It diverges from the unified branch at `06dce2a63b9adfef5814070ca73e89a2dc37e3d4`. Its workflow did not invoke the combined mandatory live gate; do not promote the follow-up on isolated CI alone. Reconcile only the test changes and preserve combined migration parity, live-wrapper and existing CI.
- Owner relayed that an isolated synthetic clinic on unified SHA started, health returned 200, synthetic Receptionist login worked and environment was cleaned up. This is contributor-reported readiness, not manual accessibility evidence. Owner requested a restart and confirmed manual checks have not yet been completed. Local assistant Docker engine access remains denied; use the existing authorized isolated contributor environment, not permission changes.

## Integrated disposition at the evidence baseline

| Gate | Review disposition | Evidence/remaining action |
| --- | --- | --- |
| E01 | Automated verified | Existing authenticated PG18 journey and integrated live workflow. Re-run unchanged on final SHA. |
| E02 | Automated verified | Actual live offline/sync/retry suite plus offline gate. Re-run on final SHA. |
| E03 | Automated verified | Receipt verification, .NET interoperability and integrated browser suites. Re-run on final SHA. |
| E04 | Automated verified | Bounded session/lock lifecycle suites and live two-tab workflow. Re-run on final SHA. |
| E05 | Automated verified | Five-role live browser/API and server regression suites. Retain provisional V16 scope. |
| E06 | **Partial** | Encrypted offline copy/outbox, retention, reload, fail-closed key-loss and recovery-state behavior evidenced. Actual controlled server-authorized release and end-to-end post-key-loss recovery are not established. Reconcile exact bounded acceptance criteria before any final disposition. |
| E07 | **Partial** | Automated real rendered workflows and responsive/contrast/focus assertions. Additional lifecycle assertions require combined execution. Human keyboard, focus, screen-reader, error feedback and zoom/mobile observations are not recorded. |
| E08 | Automated verified on baseline only | All required jobs and live test passed on exact unified SHA. Fresh combined CI is required on any new candidate. |

## Recovery scope — no silent waiver

The approved P03 plan requires controlled recovery after authenticated server verification on a non-blocked registered device, with audit. The E06 checklist requires retention, eviction simulation, reload, outbox recovery, encryption and explicit recovery/error UI. Distinguish:
1. Normal synthetic pending-outbox reload/reauthentication recovery, retention and fail-closed handling: verify evidence on the final candidate.
2. Actual post-key-loss recovery via committed authorization and approved isolated provider: unavailable by design, no successful release asserted; candidate reservation and synthetic crypto fixtures are not a release grant or proof of production provider capability.
3. Production provider selection, real key wrapping, operational restoration and physical OS durability are retained independent obligations. No cloud resource, real keys, cost, activation or production activity is authorized.

Do not mark E06 complete solely because the simulated recovery/UI gate passes. If the required controlled-recovery meaning exceeds the expressly approved bounded synthetic implementation, escalate that scope distinction for owner decision against the existing plan. Until resolved, keep E06 partial. Do not waive a required gate or activate a provider in order to close it.

## Owner-led manual E07 checklist — all presently pending

Use the real rendered application from the exact selected candidate, synthetic receptionist and appropriate role fixture only, local temporary isolated environment, no personal or patient data. Leave it active through all checks; clean up only after evidence is recorded. Record date, exact SHA, browser and version, viewport/zoom, OS and screen reader name/version, actual observed result and any defect; do not copy credentials, tokens, patient details or raw browser storage into the record.

| Check | Owner action | Expected observation | Evidence status |
| --- | --- | --- | --- |
| M01 Keyboard navigation/skip link | From normal page start, use Tab/Shift+Tab and Enter without mouse. Activate skip link and navigate the main content. | Visible skip link on focus; it moves focus/reading to main content; logical order and no trap. | Pending |
| M02 Focus/form navigation | Use Tab and Shift+Tab between synthetic patient search/edit and appointment controls; open and leave any panel or dialog. | Focus visible and not obscured, predictable order, named controls, no keyboard trap. | Pending |
| M03 Screen reader | Enable a real supported screen reader (e.g. NVDA on Windows or VoiceOver on macOS), navigate headings, landmarks and form controls; trigger a harmless synthetic status change. | Meaningful names, labels/roles/state and status announcement; no inaccessible status-only visual change. Record what was actually heard, not an expected phrase substituted as evidence. | Pending |
| M04 Validation feedback | Submit a benign incomplete or invalid synthetic form, correct the input and repeat. | Clear associated error guidance; keyboard can locate/correct input; state/status announced appropriately; no false success. | Pending |
| M05 Narrow layout/zoom | Test a narrow viewport (record exact width) and desktop browser zoom, including relevant forms and lists. | Correctly reflowed readable UI; no obscured essential controls or unusable navigation; record any necessary table scroll rather than assuming failure or success. | Pending |

A failure remains a blocker until assessed, corrected and rerun. Automated checks and readiness do not replace manual evidence. Manual check results do not prove full accessibility conformance.

## Final merge checklist

- Contributor returns exact new candidate SHA and full relevant CI/live suite evidence.
- Review changed files, ancestry, preservation of existing gates, module boundaries and strict method limit; no unreviewed application changes.
- Reconcile E06 scope/evidence and record E07 actual manual observations. Any final source change affecting evidence requires appropriate rerun.
- Record final exact SHA, jobs, test counts, coverage, decision, retained risks and actual manual outcomes in PROJECT_STATE.md. Run required checks on the final merge candidate, including PR checks as applicable.
- Obtain owner bulk acceptance and explicit develop merge authorization; keep main/release/production untouched. No P04 implementation approval inferred.

Retain V16, V18, OP-02, OFF-02, OFF-05, production recovery provider and key lifecycle, restore and operational drills, breached-password screening and P00 proof-server analyzer cleanup. No real patient records, field activity, production credentials or deployment.


## Final contributor candidate and owner observations — 25 December 2026

**Candidate:** `feature/p03-wp08-final-candidate` at `4753b344fd089fb7dc1e6adc56958b6d2111d582`. Remote independently reconfirmed identical. It is one descendant commit of the unified baseline, changing three test files and adding the contributor handover only. No application, CI, module or deployment code changes. Reconciled catalogue reactivation and appointment cancellation assertions; added partial eviction failure-boundary regression.

**Independent hosted CI:** [51806597131](https://github.com/Shiva721254/janaki-dental/actions/runs/51806597131) completed/success, jobs 160161726293 and 160161726485. Logs confirm 413/413 .NET (20 analyzer, 12 architecture, 208 unit, 173 integration); 47/47 offline gate (18 real Chromium, none skipped); 28 JS files, 974 functions, zero violations; 9 matching migration scripts; live umbrella E2E 1/1 no skips; Access 96.41%, Patients 94.51%, Catalogue 88.61%, Appointments 97.54%. All configured jobs/steps passed including reviewed action runtime policy, formatting, build, dependency audit, Gitleaks and Docker/Compose PG18 verification. The new E06 regression observed `storage_evicted_or_missing`, `recovery_key_required`, one preserved sealed entry and absent test plaintext. It proves the tested fail-closed boundary and record retention/count, not byte-for-byte identity of the pre/post record or controlled release. No external provider is enabled.

**Owner-reported human evidence:** five checks performed in the temporary synthetic clinic reported as running at https://localhost:5199. Owner has reported Chrome, but its version was not recorded; Windows Narrator version and desktop viewport were not recorded. Exact running source SHA should be confirmed by environment contributor before associating manual evidence with the final candidate; application source identical between the reviewed unified and final contributor candidate. No independent human observations by the reviewer are claimed.

| Check | Owner-reported actual result | Disposition |
| --- | --- | --- |
| M01 | Skip link works; forward/back Tab order logical; no keyboard traps. | Passed, owner-reported |
| M02 | Input/button focus indicators visible, forward/back navigation preserves visible focus, focused controls not obscured. | Passed, owner-reported |
| M03 | Windows Narrator announced field labels, button names, headings and search result status correctly. Exact utterances not recorded. | Supplemental Narrator pass; documented NVDA/VoiceOver verification still open |
| M04 | Validation feedback visible and announced with Windows Narrator; no false success message. Exact message and separate return-to-field observation not explicitly recorded. | Owner-reported feedback pass; retain unrecorded details |
| M05 | Mobile 375 × 812 px and desktop 200% zoom usable; essential controls accessible; normal layout restored. | Passed, owner-reported |

Do not infer a comprehensive accessibility conformance claim or substitute an unrecorded screen-reader test. E07 remains partial pending the documented supported-reader evidence or a properly reviewed equivalence decision under the approved requirements, plus environment/evidence metadata reconciliation. E06 remains partial pending the controlled-recovery scope/evidence distinction above. E08 is verified green on the exact final contributor SHA, not on this documentation review branch or any future combined SHA. The candidate and unified branches remain separate; no develop/main merge, deployment, provider activation or phase acceptance.

Next: confirm exact running candidate and browser/screen-reader evidence, complete remaining accessibility details, resolve controlled recovery acceptance scope without bypassing a required gate, reconcile reviewed documentation and candidate with fresh exact-SHA CI, obtain explicit owner bulk acceptance and develop merge authorization. Retained operational obligations unchanged.


## E06 acceptance preparation: explicit WP06 acceptance-test reconciliation

Reviewed the finalized P03 implementation plan, offline acceptance matrix, integrated checklist and recovery protocol/escrow review against final contributor SHA 4753b344fd089fb7dc1e6adc56958b6d2111d582. The narrower integrated E06 checklist is not a replacement for the more explicit WP06 acceptance requirements.

| Requirement | Verified bounded evidence | Missing before complete acceptance |
| --- | --- | --- |
| WP06-AT-04 controlled recovery release/blocked-device denial | Candidate eligibility and audited candidate persistence; unavailable default provider; synthetic WebCrypto feasibility; real PG18 and browser tests pass. | No active escrow or approved committed release path. No actual allowed-device wrapped recovery response and audit, nor actual recovery endpoint blocked-device denial/zero release audit. Do not equate candidate reservation with release. |
| WP06-AT-12 five-failure lockout | Actual browser evidence of five failures, cleared local credential, denied subsequent unlock, preserved pending ciphertext and reload; correct explicit recovery-required boundary. | Full post-lockout authorized reconciliation using the retained original operation after key loss not demonstrated. Do not count ordinary reload before lockout as post-lockout recovery. |
| WP06-AT-20 blocked device/conflict/eviction UX | Actual blocked-device API and browser tests, live chair conflict, recovery/error UI and partial eviction tests. | New partial eviction regression checks one retained record and absent marker plaintext, not full pre/post record equivalence; physical installed PWA and OS checks remain OFF-02/OFF-05, not satisfied by simulation. |
| E06 retention/reload/encryption | Seven-day read purge, normal authorized reload/recovery, preserved outbox, encrypted storage, explicit failure status verified on CI. | WP06-AT-04 and full AT-12 remain open. No provider or production release approved. |

Recommendation for an owner/architect review: retain E06 partial; prepare a design-only proposal for an isolated synthetic controlled-recovery validation, with explicit approved criteria for successful authorized return, denied blocked-device return, audit and preservation/reconciliation of the original sealed operation. Require an independent security design review before any release-path implementation, including in a synthetic provider boundary. The runtime default must remain unavailable, no production provider or public recovery endpoint activation is authorized, no real data, credentials, cost or operational changes. A test double alone does not demonstrate a real controlled release or provider capability. If a separate bounded development milestone is proposed instead, record it as such with E06 and the explicit tests open; never present it as full P03 acceptance or silently modify the gates. Continue manual NVDA evidence separately.


## Supplemental NVDA and integration review — 25 December 2026

Owner confirmed supplemental NVDA passed all six requested observations: meaningful search-field label, button name/role, search-result status announcement, headings/form labels, validation feedback and keyboard navigation back to fields. Exact spoken strings and NVDA version not supplied; Chrome version remains unrecorded. Retain the earlier owner-reported Windows Narrator and all five manual checks. This is owner-reported functional accessibility evidence, not independent human execution or a conformance certification.

Owner relayed exact running synthetic environment provenance: unified `933bf9a3c0083b6e90230a6b72b3b40cfcd9160e` at https://localhost:5199. Independently re-compared the current final candidate with that baseline: one descendant commit, only three test JS files and one handover document differ. No deployed application, markup/CSS, service, configuration or CI file changes. Accordingly the human evidence is applicable to the unchanged application source on `4753b344fd089fb7dc1e6adc56958b6d2111d582` for the tested workflows; a source/runtime change affecting manual evidence requires appropriate rerun. Missing versions/exact announcements are limitations, not invented metadata. Candidate CI 51806597131 remains completed/success, including new lifecycle and eviction assertions; exact unified baseline unchanged.

Updated integrated disposition: E07 **pass for the scoped staff workflows and requested owner-led functional accessibility checks**, including supplemental NVDA; no general accessibility certification. E01–E05 and E08 remain verified on the final candidate. E06 **partial**, with explicit AT-04 controlled recovery release and full AT-12 post-key-loss reconciliation outstanding; no actual controlled release or provider activation. Do not mark the entire P03 accepted, merge into develop, or infer permission to weaken requirements. The final candidate is technically suitable for reviewed integration of its test/documentation changes, subject to owner-authorized unified integration and fresh combined CI when this review record is included. No application changes were introduced by the independent review.
