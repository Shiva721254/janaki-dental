# P03 E06 — Rev 3 documentation remediation and qualified-review gate

Date: 25 December 2026 | Project: Janaki Dental Clinic only | JDC-REV-012 / ADR-06 / ADR-09 / SS-STD-001 v1.0.
Status: **Documentation-only remediation; implementation HOLD. Not an approved release protocol or qualified cryptographic sign-off.**

## 1. Provenance, authorization and controlling scope

- Unified P03 candidate: `feature/p03-patients-catalogue-appointments-offline` @ `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`.
- Post-integration CI [51815445472](https://github.com/Shiva721254/janaki-dental/actions/runs/51815445472) completed successfully; prior independent review inspected its two successful jobs and the recorded 413/413 .NET tests, live integration gate, migration parity, method-length, coverage and infrastructure/security evidence. This evidence belongs to the unified candidate only, not a recovery harness or this document.
- Prior independent review: `eaca391d3dcd8b4f7f777ac60d5c9dab2fda8185`.
- Rev 2: [exact disposition](https://github.com/Shiva721254/janaki-dental/blob/c1cf1e9be974abb6fdaeb62b26e1a0e98cd023eb/docs/P03-E06-SYNTHETIC-RECOVERY-DR-DISPOSITION.md) @ `c1cf1e9be974abb6fdaeb62b26e1a0e98cd023eb`; retain original unmodified for audit.
- Owner authorized this Rev 3 documentation remediation in bulk; implementation, deployment and merges remain held. Separate review branch only: `review/p03-e06-rev3-documentation-remediation`.
- Scope: original eligible synthetic account, original registered eligible device, nonclinical reception/schedule partition only; disposable synthetic data and a separately reviewed test-only boundary. No recovery override, replacement device, real records, operational secrets, external provider interactions, public endpoints or production release.
- The [decision brief](P03-E06-CONTROLLED-RECOVERY-DECISION-BRIEF.md) and [full WP06 acceptance matrix](P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md) remain controlling. Rev 3 supersedes inconsistent guarantees and assumptions in Rev 2, not those documents, ADRs, existing gates or tests. Rev 2's security-sensitive proposed mechanics are not approved implementation instructions.

## 2. Consolidated disposition of DR-01–DR-07 and R2-01–R2-05

| Original item | Rev 2 finding | Rev 3 remediation / evidence obligation | Gate |
|---|---|---|---|
| DR-01 | R2-04 | Define authority integrity, lifecycle and audit-failure semantics; require database-backed evidence of coherent state and concurrency. | Conditional; independent review required |
| DR-02 | R2-01 | Withdraw infeasible direct non-extractable-key rewrap assumption; require qualified end-to-end cryptographic feasibility and lifecycle decision before implementation. | BLOCK |
| DR-03 | Isolation accepted | Preserve test-only boundary, unavailable normal provider, least privilege and truthful memory limitations; require negative packaging evidence. | Accepted constraint, not tested here |
| DR-04 | R2-02 | Withdraw unconditional release-freshness guarantee; qualified review must reconcile authorization and effect boundary, expiry, revocation, concurrency and audit. | BLOCK |
| DR-05 | R2-03 | Truthful outcomes incl. unconfirmed delivery and incomplete client persistence; require rate-limiting and crash-preservation evidence. | BLOCK |
| DR-06 | R2-05 | Extend evidence checklist without replacing original fixtures or reducing matrix requirements. | Conditional; actual proof required |
| DR-07 | Production separation accepted | Retain strict isolation and all operational obligations. | Accepted constraint only |

All five remaining findings have a written disposition. None is claimed to be technically closed by writing this document.

## 3. R2-01 / DR-02 — cryptographic feasibility gate

**Correction.** Web Crypto does not permit direct wrapping or export of a non-extractable key. Rev 2's proposed recovery import followed by wrapping of that same non-extractable key is withdrawn; using wrapKey without an explicit export does not avoid this restriction. See [CryptoKey.extractable](https://developer.mozilla.org/en-US/docs/Web/API/CryptoKey/extractable) and [SubtleCrypto.wrapKey](https://developer.mozilla.org/en-US/docs/Web/API/SubtleCrypto/wrapKey). Do not change extractability, retain plaintext keys, weaken lockout or invent a custom protocol merely to satisfy tests.

Before implementation, a qualified cryptographic reviewer must supply an internally consistent lifecycle decision for enrollment, protected storage, ordinary browser use, recovery, local credential change, lock and disposal. Document allowable key forms and custody, permitted operations, browser/API feasibility, key and context validation, continuity with the original vault and seal, misuse resistance, confidentiality threat model, and residual risks at each stage. Distinguish recipient confidentiality from possession, identity or hardware attestation; do not treat an uploaded public key or successful test alone as proof of the user's identity or enrollment continuity.

The normal application/API must not receive raw recovery secrets; any later separately authorized synthetic boundary must demonstrate bounded handling and absence of plaintext leakage. Managed runtime memory limitations remain explicit. Profile, interoperability, nonce discipline and key-lifetime choices require specialist approval; no production provider is selected. If a safe feasible lifecycle cannot be demonstrated, do not implement; return to owner for a revised scope decision without changing existing acceptance criteria.

Required later evidence: reviewer-approved lifecycle and compatibility assessment, authenticated continuity verification with the original encrypted vault data, supported browser behavior, rejection of invalid/mismatched material, sealed data preservation on every unsuccessful result, and no secret material in traces, storage, responses or deliverable packages beyond the approved protected representation. The implementation and evidence are not present.

## 4. R2-02 / DR-04 — authority and actual release boundary

**Correction.** The existence of a persisted authorization record does not guarantee that authority is current at actual release; independent database and cryptographic effects are not inherently atomic. Rev 2's unconditional zero-release guarantee is withdrawn where its boundary is not established.

The independent reviewer must establish a coherent authority model with a precise point of final authorization and defensible revocation/expiry semantics, and approve a trustworthy enforcement contract spanning authorization, material release and outcome recording. Requirements: no release from intent, candidate reservation or identifier alone; deny ineligible or stale principal/device/session/role and wrong partition; require current independent authority and one-use semantics; define concurrency, revocation and expiry consistently across the complete boundary. Do not promise exactly-once delivery or post-release revocation of material already received. No release authorization when required authority or audit cannot be established. If the design cannot credibly meet these requirements, retain HOLD.

Evidence must include negative outcomes for denied or stale authority, revocation, expiry, duplicate and concurrent attempts, and failures of required persistence/audit or boundary availability. A mocked success or isolated database check is not sufficient. The qualified reviewer must approve the design and evidence expectations before any harness work.

## 5. R2-03 / DR-05 — truthful outcomes and client preservation

Retain a distinction between confirmed failure before release, unresolved/uncertain result, and confirmed client completion. No transition may infer successful delivery or successful local persistence from an authorization record, HTTP response or uniqueness constraint alone. Interruption and unknown completion remain uncertain unless trustworthy evidence resolves them. Don't assert cross-system atomicity or imply an unknown outcome is a safe failure.

The qualified review must approve the outcome-state contract, completion evidence, retry/invalidation policy, recovery abuse limits and concurrent enforcement. An uncertain or consumed authority cannot simply be reused. Require current authority for any newly authorized attempt, enforce bounded recovery attempts consistently under concurrency, and avoid granting authority merely because the prior attempt is uncertain.

When a successful recovery cannot be established, the vault remains locked and original sealed pending data remains intact; no destructive reprovision, silent record discard, stale tab/session revival, lockout bypass, or premature success indication. Require demonstrated client persistence and original operation continuity before declaring completion. Review the interaction with existing idle/expiry, cross-tab ownership, storage failure, and interrupted rekey behavior; do not overwrite existing protections.

Required later evidence: truthful classification and safe preservation under interrupted delivery, process/browser interruption and storage failure; no duplicate unauthorized effect or misleading success; recovery bounds hold under concurrency; completed recovery is demonstrably persisted. No tests run for this documentation.

## 6. R2-04 / DR-01 — integrity and audit semantics

Require a single coherent authority lifecycle, unique eligible escrow for the approved scope, unambiguous active/superseded/revoked status, immutable provenance, and explicit binding of authority to current verified account, original device, session, role, partition and approved recipient. Non-authority records cannot become release authority. Uniqueness alone is not proof of eligibility, freshness, concurrency safety or external delivery.

The specialist-reviewed design must specify consistent database integrity and least-privilege boundaries for all lifecycle transitions, authority freshness and consumption, with no silent bypass through alternative paths. Require durable, privacy-minimized audit evidence when available and insist that inability to establish mandatory audit prevents authorized release. An unavailable audit store cannot be truthfully claimed to have persisted a denial. Distinguish denied-with-audit, safely blocked with audit unavailable, and uncertain outcome; record limitations accurately without leaking keys or sensitive data. Any operational audit-loss and reconciliation policy requires independent review.

Required later evidence: persisted integrity constraints, legitimate and denied lifecycle transitions, role isolation, concurrency consistency, audit absence/failure handling, and evidence reconciliation. No architecture decision, schema or privilege implementation is changed by this revision.

## 7. R2-05 / DR-06 — acceptance extension (requirements, not executed tests)

Retain Rev 2's distinct eligible-positive, separate blocked-device negative and stale/uncertain fixtures. The existing detailed matrix remains authoritative. Following qualified design acceptance and separate owner implementation authorization, evidence must be collected against real disposable PostgreSQL 18, real HTTPS, real rendered Blazor WASM, actual Chromium and the approved test-only boundary; no mock-only pass, skipped mandatory tests or reduced original acceptance.

| Evidence | Required outcome |
|---|---|
| E06-R3-A / WP06-AT-04, full AT-12 | Eligible original scope; established protected recovery; independently verified original sealed operation and signed receipt; actual persisted patient row, version, sync log, audit and accepted outbox across reload. |
| E06-R3-B / WP06-AT-04 negative | Separate blocked or otherwise ineligible device denied, no unauthorized key material, ciphertext preserved, appropriate audit evidence or explicit audit-unavailable status. |
| E06-R3-C / DR-04 | Authority freshness, invalidation, duplicate/concurrency, and persistence or boundary failures comply with approved guarantees; no unauthorized release. |
| E06-R3-D / DR-02 | Reviewer-approved cryptographic lifecycle is feasible and isolation/continuity invariants hold; invalid material is rejected and encrypted pending data remains intact. |
| E06-R3-E / DR-05 | Interruption, uncertainty, rate-limit concurrency and client storage failure do not produce false success or weaken locked preservation. |
| E06-R3-F / DR-01 | Persisted authority integrity and least privilege; audit failure is fail-closed with honest evidence classification. |
| E06-R3-G / DR-03/07 | Test assembly excluded from deployable artifacts; normal runtime always unavailable; no test-only route, provider or private data in ordinary application delivery. |

Record expected and observed results separately, exact commits, environment, applicable reviewer decisions and fresh CI on the authorized final candidate. All original acceptance obligations and regressions remain intact. None of the new evidence rows is claimed passed now.

## 8. Retained restrictions and gate decision

DR-03/DR-07 remain accepted **constraints**, not evidence of implementation. Keep the normal provider `UnavailableOfflineRecoveryEscrowProvider`; no production DI override, deployable release component, cloud/provider contact, real credentials or patient records. Preserve V16, V18, OP-02, OFF-02, OFF-05, production KMS/HSM approval and key-management/restore drills, breached-password screening and P00 proof-server analyzer cleanup. No change of accepted architecture/ADRs, operational or privacy obligations, CI or engineering rules.

P03 formal acceptance remains WP01–WP05 (5/8); E06 partial; WP06-AT-04 and full WP06-AT-12 open. No P04, deployment, provider activation or protected/unified branch merge authorized.

Next gates:
1. Independent exact-Rev-3 review: check completeness and consistency with prior findings; this is not cryptographic certification.
2. Qualified human cryptographic/security decision on the actual lifecycle, authorization/effect boundary, outcome and audit contracts, threat model and evidence requirements. Provide reviewer identity/qualifications, date, exact reviewed SHA, recorded decisions, residual risk and explicit pass/hold. No self-certification by document author or AI.
3. Only after both reviews pass and the owner separately authorizes bounded synthetic implementation may implementation be considered. Implementation approval is not release approval. If any requirement remains unresolved, retain HOLD and report the specific blocker.

**Verdict now:** Rev 3 documentation remediation prepared for review; E06 implementation remains HOLD. No code, tests, provider or release path added.
