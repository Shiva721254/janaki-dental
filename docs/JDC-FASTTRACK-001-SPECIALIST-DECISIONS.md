# JDC-FASTTRACK-001 — outstanding specialist decisions and P03 acceptance handover

Date: 28 December 2026 | Readiness only. No specialist contacted, independent human decision received, acceptance change, provider selection, real integration, merge or deployment. This handover is an index and decision tracker; it does not propose a new recovery protocol or supersede any controlling design, ADR, test or reviewer form.

## Exact evidence and scope

- V21/FASTTRACK candidate `089f55706aab1225c9bd3fe34e8d376f87bfbd5a`: 675/675 .NET tests, 172/172 real Chromium checks, 5/5 jobs (CI 52191462100, 52191461968), bounded read-only synthetic workflow only. Evidence branch `85a0e59ff48a6259addabbd06c4fff7b10a99498`.
- Accepted develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54` reverified unchanged. P03 integrated candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` remains separate conditional technical evidence; CI 51815445472 reconfirmed successful. It diverges from accepted develop (96 ahead / 151 behind in compare direction develop -> integrated; merge base `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`). Do not combine source or transfer acceptance across candidates. P03 formally 5/8; WP06-WP08 not accepted. V21 has no normal offline vault/recovery activation.
- Exact Rev 3 design `a31a20224db0229907d82c40a75679c5a16122d6`, document blob `51c677ae8a7630db928dfccf2f11a891905e2b45`. Existing specialist review intake `73640a0b515e0a25c68169393edbe81ac6231782`, document blob `d04a40f814a669aba764f26d29e24536154ea88c`. Exact-revision author-side verification is not independent qualified human sign-off. Existing decision brief on integrated candidate blob `c580ed0345709cc46b204b464f8a65bead93f3e5`; full WP06 acceptance matrix remains controlling.

## Priority 1 — E06 qualified-review decision (owner action)

Arrange one appropriately qualified, independent human cryptography/security reviewer (or distinct reviewers), disclose conflicts, share only owner-approved sanitized design materials, and ask them to complete the existing [intake form](https://github.com/Shiva721254/janaki-dental/blob/73640a0b515e0a25c68169393edbe81ac6231782/docs/P03-E06-SPECIALIST-REVIEW-INTAKE.md) against the exact [Rev 3 disposition](https://github.com/Shiva721254/janaki-dental/blob/a31a20224db0229907d82c40a75679c5a16122d6/docs/P03-E06-SYNTHETIC-RECOVERY-DR-DISPOSITION-REV3.md). No outreach is performed by this sprint.

| Decision | Reviewer evidence requested | Status |
|---|---|---|
| DR-02 / R2-01 | Feasible, browser-compatible key lifecycle, custody and original encrypted vault continuity, privacy and limitations | BLOCK / pending |
| DR-04 / R2-02 | Coherent authorization/effect boundary, freshness, concurrency, revocation and expiry limits, audit prerequisites | BLOCK / pending |
| DR-05 / R2-03 | Truthful outcomes and reconciliation, safe preservation, bounded retry/concurrency, interruption and storage failure obligations | BLOCK / pending |
| DR-01 / R2-04 | Integrity, least privilege and lifecycle/audit consistency including distinctions between denial and unavailable audit | Conditional / pending |
| DR-06 / R2-05 | Require full AT-04 and full AT-12 acceptance, no mock-only pass or weakened evidence; reconcile design with controlling matrix | Conditional / pending |
| DR-03 / DR-07 | Test-only isolation, normal provider unavailable, retained operational obligations; no production provider selection | Constraint / not verified |

Required response fields: name, qualifications, independence, date, exact reviewed SHA, scope, decision per row (PASS/HOLD), rationale, source/evidence references, limitations, remaining risks, corrective actions, overall design disposition. A safe design HOLD is valid; no gate bypass. A reviewer's decision on design is not implementation approval or test execution. Owner must then separately authorize the bounded synthetic implementation, actual technical verification and separate formal P03 acceptance. Do not copy cryptographic implementation from unapproved proposals; preserve all existing restrictions.

## Priority 2 — clinic operations and field evidence (owner coordinates)

| Gate | Decision maker / evidence | Status |
|---|---|---|
| V16 architecture staff access | Clinic operations + qualified dentist/owner, two written confirmations of roles and shared-device usage; no real records | OPEN |
| V18 architecture network/device | Clinic operations + owner, two-source Kathmandu/Europe measurements/outages and shared-device use; no guessed measurements | OPEN |
| OFF-02 / OFF-05 | Clinic operations and QA, actual installed PWA persistence and OS reboot durability on approved device using synthetic data | OPEN |
| OP-02 | Owner and qualified operations/security reviewer, written PG18 guarantees, independent immutable backup, KMS/restore obligations; no provisioning | OPEN |
| Manual accessibility | Owner/QA with actual auditory assistive technology and target devices; existing scoped E07 on integrated source is not general WCAG or V21 evidence | OPEN retained |

## Priority 3 — later specialist decisions (preparation only)

Dentist/operations/owner: P04 D01-D06 and D08 (role matrix, clinical vocabulary, charting, corrections, images, offline scope, final implementation authority). Nepal accountant/owner/operations: P05 B01-B10 (exact accounting rules, numbering, role/access, payment record semantics, reversals, offline, export, backup, contracts and final authority). Privacy adviser/owner/dentist: WEB-01 and real media/consents; no clinic facts or publication implied. P06 WP08/R9 separate bridge approval held. Production key handling/restore and breached-password review remain open; P07 release authority absent. Use the existing canonical gate register `docs/JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md`; no clinical or financial policy guessed or signed here.

## Sequencing

1. Owner arranges qualified review against exact Rev 3 and returns signed written decisions (no need for personal information in public repository; use authorized redacted record).
2. If design formally accepted and scope is feasible, request separate implementation authorization; if HOLD, revise design only under explicit authority and re-review exact revision.
3. Actual disposable tests for controlling WP06-AT-04/full AT-12 and independent exact-candidate evidence; no simulated-only closure.
4. Independent reconciliation plan for divergent integrated P03 versus accepted develop, separately authorized; no merge or promotion under FASTTRACK.
5. Distinct formal owner acceptance of remaining P03 packages; only then later held phase authority and release decisions. Continue bounded synthetic interface work in parallel, not as substitute for formal acceptance.
