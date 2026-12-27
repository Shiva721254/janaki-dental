# Janaki Dental — P03 remaining-gate readiness
**27 December 2026 | Preparatory evidence reconciliation only | No acceptance or implementation authority**

## Exact checkpoint

- Current verified develop: `e9f6483fefd9e0b4e95b987b4e522005c0352e54` (PR #43 merged); post-merge CI 52111781676 passed all four jobs. PR #43 CI 52110921072 recorded 416/416 unit/integration/analyzer/architecture tests; coverage above 80%.
- P03 formal acceptance remains **5/8**, limited to WP01–WP05. These checks do not constitute full WP06, WP07 or WP08 acceptance.
- Hosted PWA proof 52111730440 (review branch `9f00738e…`, matching approved shell source/deploy trees) passed five responsive viewport checks, startup/assets/manifest and synthetic API boundary checks. Not a complete manual WCAG, installed-device, offline durability or clinic workflow proof.
- Historical integrated conditional candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`, CI 51815445472, is not current develop. Its evidence is valuable but must not be used to claim present acceptance.
- Evidence authority: current develop `docs/JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md` and current acceptance matrices govern; historical handover records contextualize prior observations, not the current gate disposition.

## Remaining readiness matrix

| Gate | Actual prior evidence / current limitation | Next required evidence and authority | State |
|---|---|---|---|
| WP06 / E06 specialist decision | Exact Rev3 review intake and revision-verification design artifacts exist (`a31a202` / `73640a0b`). No qualified reviewer decision recorded. | Owner routes existing questionnaire Part D and specialist intake to a qualified reviewer; record exact revision, decision, unresolved findings, and conditions. Review alone is not permission to implement. | BLOCKED — specialist + owner |
| WP06-AT-04 | Controlled recovery success and denial verification **NOT RUN** as a complete test. Prior design and bounded tests are not substitutes. | After specialist disposition and explicit separate implementation authorization, run existing isolated synthetic acceptance criterion on exact combined candidate; retain actual outcomes and audit evidence, without real patient records or production credentials. | BLOCKED — design decision, then test |
| Full WP06-AT-12 | Prior bounded observation includes incorrect-unlock denial and sealed ciphertext preservation; full authorized post-lockout reconciliation **NOT RUN**. | Verify the full existing criterion in the approved synthetic environment, including preserved original operation, authorized reconciliation and audit evidence. Do not equate lockout-only tests with completion. | BLOCKED — design decision, then test |
| WP06 remaining AT01–AT20 | Historical tests exist; exact combined current candidate not yet established. | Use original WP06 acceptance matrix: L1 isolated unit, L2 real PostgreSQL 18 API, L3 real browser; associate every run with exact candidate SHA and mark any missing test NOT RUN. Preserve original grouping: AT01–04 crypto/recovery; AT05–07 retention/outbox; AT08–12 lock/unlock; AT13–16 cross-tab; AT17–20 receipts/conflicts/recovery. | PENDING exact integration and verification |
| WP07 / E07 staff workflow and accessibility | Historical owner-reported M01–M05 and supplemental NVDA observations passed on `933bf9a3c0083b6e90230a6b72b3b40cfcd9160e`; final historical `4753b344fd089fb7dc1e6adc56958b6d2111d582` retained app source, changed tests/docs. Scope is functional owner observation, not full WCAG certification. Exact spoken output and version details not recorded. Hosted shell proof is separate. | Reconcile source and runtime changes; repeat applicable M01–M05, keyboard and supported assistive-technology checks on the exact new combined candidate. Record browser/AT versions, scenario, result and observations, including zoom/reflow as applicable. | HISTORICAL PASS; current exact applicability pending |
| WP08 / integrated E01–E08 | Historical E01–E05/E08 pass, E07 bounded owner pass and E06 partial. Historical 413/413 .NET and 47/47 offline gate (18 real Chromium), 28 JS files/974 functions zero violations, migration inventory 9, umbrella integrated E2E 1/1 no skips (CI 51806597131). These counts differ from current PR43 scope. | Following separate authorization, reconcile historic candidate against current develop rather than wholesale merging old code. Run original integrated gates on exact candidate, including all current CI jobs, SS-STD-001 JavaScript gate, actual isolated PG18/WASM and two-tab checks. Record outcomes, no unreported skips. E06 and owner decision required. | BLOCKED — combined candidate and E06 |
| P03 formal acceptance | WP01–WP05 accepted, 5/8. | Explicit documented owner acceptance against current consolidated E01–E08 evidence after all applicable prerequisites. | NOT ACCEPTED in full |

## Field and operational dependencies — original gates retained

| Gate | Existing form/source | Required owner-led evidence | State |
|---|---|---|---|
| V16 | JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES, Parts A/B | Two written clinic sources (operations and qualified dentist/owner) confirming staff-role and record-access decisions; retain restrictive provisional permissions until answered. | OPEN |
| V18 | JDC-V18-FIELD-EVIDENCE-FORM | Real Kathmandu-to-EU connectivity/outage/shared-desk field measurements with two clinic sources; do not tune the default unlock policy without evidence. | OPEN |
| OFF-02 | Existing offline acceptance / field obligations | Physical clinic PC installed Chrome and Edge persistence/eviction-warning observation; hosted browser checks do not satisfy physical evidence. | OPEN |
| OFF-05 | Existing offline acceptance / field obligations | Physical operating-system reboot with synthetic outbox durability evidence; browser reload is not a reboot. Only separately approved clinic-device activity. | OPEN |
| OFF-06 | Existing offline acceptance / V18 | Actual V18 link plus realistic seven-day synthetic dataset and clinic PC schedule timing against existing 2-second criterion; document method and result. | OPEN |
| OP-02 | Existing operational obligations | Written EU provider verification for PostgreSQL 18, encryption, EU location, PITR, btree_gist, independent immutable EU backup provider, and KMS/restore obligations. No provider activation, production data or costs authorized. | OPEN |

P03 WP08 is not P06 WP08/R9: the public-to-clinic bridge gate is separate and remains held. P04 D08, P05 B10, P06 WP08/R9 and other outstanding gates are unchanged. No production, live appointment submission, payment activation, deployment, server restart, OS upgrade, or unattended releases.

## Parallel work and decision sequence

1. **Now (parallel):** preserve exact current evidence; prepare existing specialist intake and clinic owner field questionnaires; inventory historical candidate proof and map existing matrix rows to exact current scope. This is documentation preparation, not a gate closure.
2. **External decision:** owner obtains qualified Rev3 review and applicable written V16/V18 field evidence. No external outreach has occurred.
3. **Separate authority:** owner explicitly authorizes exact WP06–WP08 reconciliation and reviewed synthetic E06 implementation scope only. No such authority inferred from PR42/43 merge approvals.
4. **Exact verification:** build an isolated candidate only after authority, run original L1/L2/L3 and integrated matrix with independent review; actual evidence then manual/physical checks as required. Keep unresolved rows NOT RUN rather than claiming pass.
5. **Explicit acceptance:** owner records formal P03 decision; only later independently authorized decisions may unlock P04/P05. No deployment implied.

Preparation and reconciliation can proceed concurrently; qualified review, field measurements and explicit owner acceptance have external dependencies with no reliable completion date until scheduled.

## Canonical references

Current develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`:
- docs/JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md
- docs/P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md
- docs/JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md
- docs/JDC-V18-FIELD-EVIDENCE-FORM.md

Historical conditional candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` (reference only):
- docs/P03-CONSOLIDATED-HANDOVER.md
- docs/P03-WP08-INTEGRATED-ACCEPTANCE.md
- docs/P03-WP08-FINAL-ACCEPTANCE-EVIDENCE.md
- docs/P03-E06-CONTROLLED-RECOVERY-DECISION-BRIEF.md
- docs/P03-WP08-R06-REVIEW-DECISION.md

Rev3 specialist review revision:
- docs/P03-E06-SPECIALIST-REVIEW-INTAKE.md
- docs/P03-E06-REV3-EXACT-REVISION-VERIFICATION.md

**Work performed this round:** read-only evidence and document reconciliation, followed by this preparation note. No source changes, tests, security implementation, live checks, merges, deployment, specialist acceptance or owner field evidence collected.
