# P03 E06 — controlled recovery acceptance decision brief

Date: 25 December 2026 | JDC-REV-012 / ADR-06 / ADR-09 | Janaki Dental only.
Status: **proposed review scope; not an approved release path**. Companion to [final acceptance evidence](P03-WP08-FINAL-ACCEPTANCE-EVIDENCE.md), [WP06 recovery protocol proposal](P03-WP06-RECOVERY-PROTOCOL-PROPOSAL.md) and [escrow lifecycle review](P03-WP06-ESCROW-LIFECYCLE-AND-PROVIDER-REVIEW.md).

## Current evidence

Final contributor candidate `4753b344fd089fb7dc1e6adc56958b6d2111d582` passed combined CI 51806597131; E01–E05, E07 and E08 are verified for scoped acceptance review. Owner completed five manual checks and supplemental NVDA on unchanged application source. E06 remains partial. The existing recovery implementation includes candidate evidence, normal encrypted outbox retention/reload, explicit recovery-required handling, and fail-closed provider behavior, but no actual active escrow/release or post-key-loss reconciliation. WP06-AT-04 explicitly requires an allowed-device wrapped response with audit and blocked-device denial without release. WP06-AT-12 requires preservation for post-login reconciliation. The detailed WP06 matrix is not superseded by the shorter integrated E06 description.

## Recommended bounded proposal

Prepare a separate, reversible, synthetic-only validation design using disposable records and a separately reviewed test-only trusted recovery boundary. Do not select or provision a production provider or expose a public recovery endpoint. Default application runtime remains fail-closed. No real patient records, cloud accounts, operational keys, provider credentials, deployment or cost. Do not grant release authority from an enrollment intent, a candidate reservation, a test fixture or a browser assertion. Architect and independent security review must approve the actual boundary, authorization, privacy, audit, failure handling and test-isolation design before implementation. This brief is not such approval.

Proposed acceptance evidence (not yet executed):
- Positive authorized controlled recovery: reviewed synthetic end-to-end recovery using only the intended eligible account/device and approved boundary, return of recipient-protected recovery material, original sealed operation reconciled after approved reauthentication, verified audited outcome.
- Negative cases: blocked or otherwise ineligible device/session/role, invalid or expired authorization, replay/concurrent requests; no key release, pending record preserved, safe audited denial. Evidence must test the actual approved boundary, not just a mocked successful response.
- Failure handling: provider unavailable, uncertain/failed operation and audit rollback; keep local vault locked and preserve pending data, do not report success. No unsafe fallback or weakening of existing receipt/role/session constraints.
- Boundary and isolation: demonstrate no raw key leakage to normal application/API/logs, no accidental live integration of test-only components, ordinary runtime retains unavailable provider. Synthetic validation does not demonstrate actual operational provider capabilities or production security.
- Preserve all existing automated and manual regressions; test with real PG18, rendered browser and actual reviewed synthetic boundary as applicable; fresh CI on exact final candidate. A fixture-only crypto test or a test-double response is insufficient to pass WP06-AT-04.

## Decision required

Recommended: owner authorizes **design and independent security review** for the bounded synthetic validation only, with implementation held until reviewed acceptance and explicit authorization. Continue current automated/manual evidence and separate candidate integration review in parallel. Production recovery provider remains open.

Alternative: hold the existing bounded technical milestone as conditional, with E06, AT-04 and full AT-12 expressly open; do not call it full P03 acceptance or merge to develop under an all-gates-passed condition. Any proposed acceptance-scope change must be explicitly reviewed and recorded, never silently waived.

Retain V16, V18, OP-02, OFF-02, OFF-05, provider/key lifecycle, restore/operational obligations and other retained pre-release checks. No change to ADRs, approval gates, unified/develop/main, production, or later phases by this review brief.
