# P03 WP08 - live integration gate preparation

25 December 2026 | Readiness-only work, separate from the contributor's R06 remediation. Core baseline `4c6c17736818aec4647a7c0d6c11fa3e9a80a2d6` (develop ancestor `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`). No clinical, production or release scope is added. No acceptance or merge to the unified branch, develop or main is authorized by this record.

## Why a separate gate is needed

The R06 candidate `0eea3204b8ad5b6a3cdaac5bdb07683efc1d8d74` passed push CI `51782555025`: 412 .NET tests; 45 offline browser tests, no skips; 24 JS files and 870 functions with zero method-length violations; all four module coverage floors passed. This run does **not** invoke `tests/Janaki.Unit.Tests/E2E/wp08LiveApplicationE2e.mjs`. The contributor's live workflow report is not independently verified by that CI run, and the isolated candidate is not the final combined SHA. The existing offline browser gate must remain mandatory.

The separate `deploy/check-wp08-live-gate.mjs` delegates TAP-count validation to the existing `assertCompleteTap`. It additionally requires the named live harness and infrastructure file, executes the actual named suite, rejects subprocess error, signal, nonzero exit, absent/ambiguous TAP evidence or missing/ambiguous named live pass, and enforces a 15-minute process timeout. The R06 harness currently wraps multiple workflows in one TAP test: the wrapper's TAP count is **not** the number of staff workflows. Review the actual scenario assertions and evidence; do not infer E01-E08 or accessibility certification from a single passing umbrella test.

## Activation only after reviewed integration

1. Reconcile R06 onto the unchanged reviewed core using an isolated integration branch. Preserve all prior tests, module constraints and quality floors. Require independent source review, including the verified offline identity/role context and stale asynchronous state handling. Review the live harness migration inventory against the complete current schema, including the later recovery evidence/reservation migrations; an incomplete schema is not an integrated proof.
2. Verify a clean synthetic runner with .NET 10 SDK, Node 22+, supported Chromium, Docker/PostgreSQL 18, Release API binary, and a published Blazor WASM webroot corresponding to the same checked-out SHA. Use existing immutable JDC-CI-001 action pins; do not add provider credentials, production data or external services. Use a disposable runner and a bounded CI job timeout. The E2E harness must own and clean up its synthetic resources.
3. Keep the existing `build-test-and-gates` and `secrets-scan` jobs unchanged in scope. Add the wrapper self-test after the existing offline gate and a required live E2E invocation **after** the Release build/client publish, without `continue-on-error`, test name filters, skip conditions or substitute mocks. The exact publish output path must be checked against the real project/harness; the harness's `WP08_CLIENT_WEBROOT` must refer to the matching output. Recording a passing self-test is not live E2E evidence.
4. On the integrated SHA, run:

```text
node --test deploy/check-wp08-live-gate.test.mjs
node deploy/check-wp08-live-gate.mjs
```

5. Record the exact checked-out SHA, workflow/job IDs, actual test results, scenario evidence, and E01-E08 disposition. If the run is unavailable, blocked, fails or is skipped, hold final acceptance; do not weaken either gate. Obtain applicable owner acceptance separately before integration into develop.

## Local verification and limitations

- 10/10 wrapper self-tests passed on Node 25.6.0; negative cases cover missing files, process failure/signals/timeouts, skipped/failed/cancelled/todo transcripts, unrelated/ambiguous test names and duplicate summary lines.
- The CLI returned 1 when executed without the live harness, as expected. A local syntax check passed; the repository's pinned syntax-aware analyzer checked the two new JS files, 27 functions, maximum 6 implementation lines, zero violations.
- This review branch deliberately does not activate the live gate on the incomplete core branch. The full live server/browser suite was not executed: local Docker API access is denied. No CI pass, application acceptance or actual recovery release is claimed for this readiness work.
- Retain V16, V18, OP-02, OFF-02, OFF-05, provider/key lifecycle/restore, manual accessibility evidence and breached-password screening obligations; no production escrow, real patient data, fieldwork or deployment.

## Independent integration readiness matrix (not final acceptance)

R06 contributor evidence is useful but must not be conflated with independently executed live acceptance or a combined candidate. The following is the handover checklist when the contributor returns a new exact SHA.

| Gate | Independently observed so far | Next evidence required |
| --- | --- | --- |
| E01 | Accepted server-side WP01-WP05 and R06 green PG18 integration suite | Reconfirm named journey and assertions on final combined SHA, not merely aggregate count |
| E02 | Offline gate green; contributor reports full dropped-response and cold-start workflow | Execute actual live gate, verify durable outcome and signed retry/conflict assertions |
| E03 | R06 green browser and wire-interop suites; prior independent local receipt/gate rerun passed | Reconfirm preserved identity and receipt negatives on combined SHA |
| E04 | R06 green browser security suite | Reconfirm expiry, rollback, idle, lockout and cross-tab evidence with no skipped cases |
| E05 | R06 green API/PG18 tests; contributor reports live five-role matrix | Independently verify verified-role context, online identity-transition boundaries and live role assertions |
| E06 | R06 green offline storage suites; retained recovery/provider obligations remain open | Confirm eviction/reload/queued-operation behavior and explicit recovery boundary; no production key release |
| E07 | Contributor reports live workflows and responsive checks; separate responsive gate passed | Run rendered live application workflows; record scoped real manual accessibility evidence, no conformance claim |
| E08 | Both R06 CI jobs passed; separate live-wrapper self-tests passed | Integrate reviewed candidate and activate actual required live gate; all existing jobs plus live suite green on exact combined SHA |

No row is promoted to final integrated acceptance by this readiness matrix. The present formal P03 status remains WP01-WP05 accepted (5/8); WP06-WP08 remain under review. Owner acceptance remains separate from technical verification.

## Provisional combined preflight — 25 December 2026

The isolated preparation branch is rooted at contributor follow-up `06dce2a63b9adfef5814070ca73e89a2dc37e3d4` (R06 CI 51793292879 running when preparation began). It already descends from the exact core baseline. The three readiness files from review head `da49518336ff8e567a0e88116a8a7c9af0c8a214` are carried forward without modifying either source branch. This is a provisional review branch, not Antigravity's final handover or an accepted combined SHA.

The existing workflow is prepared additively: wrapper self-test after the existing browser gate; Release client publication to runner temporary storage; required live E2E step after build using the exact published client webroot and bounded timeout. All prior steps/action pins retained. The review branch is outside the configured push trigger: no new full CI pass is claimed. Before activating on a feature integration candidate, independently review final contributor output and reconcile the live harness migration inventory, including recovery migrations 0006/0007, against its complete schema. Antigravity must supply exact final head, full live synthetic E2E result and manual accessibility disposition. Reconcile any newer changes rather than overwrite them. No production, protected-branch merge or phase acceptance.

## R06 handover and combined migration parity — 25 December 2026

Owner relayed contributor completion at exact `06dce2a63b9adfef5814070ca73e89a2dc37e3d4`, including one live E2E pass. Independently verified remote branch unchanged and push CI 51793292879 completed/success: 413 .NET tests (12 architecture, 20 analyzer, 208 unit, 173 integration); 46 offline browser gate tests including 17 Chromium, no skips; 24 JS files/874 functions, zero violations; zero warnings/errors; module coverage Access 96.41%, Patients 94.51%, Catalogue 88.61%, Appointments 97.54%. This CI does not independently execute the full live suite; the contributor's 1/1 report is attributed, not treated as combined evidence.

New independent inventory checker uses existing pinned Acorn and resolved Compose configuration to check complete clinic-owned source inventory, read-only bind mounts, static live-harness entries, uniqueness and matching execution order. On exact R06 source it failed as expected: 0006 recovery step-up and 0007 recovery candidate reservation were omitted from the live fixture. The combined-only harness adds those two existing scripts in canonical order; local configured parity then passed 9/9. The Compose repeatability check now repeats every mounted module SQL script except the already separately repeated clinic initializer, removing the stale six-script list. The seventeenth Chromium regression minimum is enforced. Neither source branch was edited.

Local gate self-tests 10/10; migration inventory self-tests 10/10; action runtime policy self-tests 9/9 and all five approved Node24 pins retained. Pinned syntax-aware checker inspected new inventory code/tests: 62 functions, maximum 7 lines, zero violations. Combined harness syntax passed; local Compose configuration (not engine execution) verified nine scripts. Local Bash startup was denied by sandbox, and Docker engine unavailable; shell/runtime/actual live gate require hosted CI. No local or combined live pass claimed. Final exact combined feature candidate must run all existing quality checks plus the added live suite before fast-forward integration into the unified P03 feature branch; develop/main and all retained obligations remain gated.
