# E06 synthetic controlled recovery — design and security review record

25 December 2026 | Janaki Dental only | JDC-REV-012 / ADR-06 / ADR-09.
Owner approval: synthetic design and independent security review only; **no release-path implementation, develop merge, provider activation or production activity**. Review baseline `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`; no application code changes. This review assesses the candidate and proposed design from the repository evidence, not an external certification or proof of a functioning release service.

## Proposed validation boundary

Keep the normal clinic runtime and existing unavailable escrow provider unchanged. A future validation design may use a disposable, isolated synthetic environment with independently reviewed test-only trusted recovery boundary and synthetic records. Demonstrate the actual authorized path in that environment, not a mock success response. The boundary must distinguish a candidate reservation from an approved committed authorization, preserve the existing roles/device/session and receipt rules, and never rely on a browser assertion alone as authority. Only the original eligible account, original registered device and nonclinical reception partition are in scope. No replacement device, administrator override, other partitions, public route activation, cloud provisioning, real credentials/data, live key material or cost.

Keep three distinct outcomes observable: ordinary locked/sealed state; an eligible and actually authorized synthetic recovery yielding verifiable post-login reconciliation of the original pending operation; and denied/uncertain recovery remaining locked with ciphertext intact. Default fail-closed behavior stays mandatory. Provider feasibility evidence and production readiness remain separate from a synthetic validation pass.

## Independent design review findings

The existing candidate demonstrates bounded persistence and denial behavior but has no active escrow/release path. The earlier recovery proposal and escrow lifecycle review identify the right boundaries, but are explicitly proposals, not reviewed implementation authority. The following are design blockers to resolve before requesting a separate implementation approval.

| Ref | Review finding | Evidence needed / disposition |
| --- | --- | --- |
| DR-01 | Authority lifecycle unresolved. A candidate reservation is not a committed release grant; active enrollment, authorization and safe audit semantics require an approved design. | Review state/ownership/transaction model and acceptance trace. Never treat a candidate identifier or synthetic fixture as permission. **Open.** |
| DR-02 | Enrollment-to-vault authenticity and recipient possession must be demonstrated by a reviewed mechanism, not merely a client assertion or identifier. | Independent cryptographic design review, documented assurance limits and synthetic positive/negative controls. Do not invent a proof protocol to pass a test. **Open.** |
| DR-03 | Isolation/trust boundary must be specified and proven. Normal clinic principal must not see clear recovery key material or receive unintended authority from test-only wiring. | Boundary diagram, role/privilege inventory, reviewed isolation and verification plan; normal runtime remains unavailable. **Open.** |
| DR-04 | Authentication and authorization decisions must remain valid at the reviewed release boundary; revocation, expired evidence, denied device and concurrent requests must remain fail-closed. | Review exact allowed/denied evidence, audit, race and lifecycle expectations against the approved plan. No authorization broadening. **Open.** |
| DR-05 | External effects and transaction failure are not equivalent to exactly-once database writes; ambiguous outcomes must not cause blind retry or false success. | Reviewed failure/unknown-state behavior, audit and preservation criteria. **Open.** |
| DR-06 | Recovery continuity must prove the original pending operation survives and is reconciled, not only that a record count is one or a test marker is absent. | Trace the synthetic original identity/payload, ciphertext preservation prior to authorized recovery, and existing receipt/idempotency guarantees. **Open.** |
| DR-07 | Test-only validation and operational provider capabilities are distinct. Cryptographic fixture feasibility is not a production provider or real storage-durability guarantee. | Separate synthetic and production evidence, explicitly retain provider approval, OFF-02 and OFF-05. **Open.** |

## Acceptance trace and review verdict

- WP06-AT-04: require real approved synthetic controlled release/audit on eligible device and denial/audit/zero release on blocked device. Current candidate evidence is insufficient to pass.
- WP06-AT-12: current browser lockout/retention and ordinary reload pass; authorized post-key-loss reconciliation remains unproven.
- WP06-AT-20: synthetic eviction, blocked-device API and conflict evidence retained; actual installed device/OS failures remain separate obligations.
- E06: **partial; design conditional, not implementation-ready**. Proposed scope is appropriate for design investigation but is not a reviewed security protocol or blanket approval. The design owner and an independent qualified reviewer should formally disposition the open findings, then return an exact design/test proposal for owner implementation decision.
- Check normal runtime restrictions, actual real PG18 and rendered browser evidence if later approved, strict engineering gates, fresh exact-SHA CI. Do not implement release path under this approval.

No change to the review candidate's application, CI, or protected branch. Production provider selection/activation, V16, V18, OP-02, OFF-02, OFF-05, restore, operational key lifecycle and all other retained obligations remain open.
