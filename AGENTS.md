# Janaki Dental — AI development instructions

## Start each task
1. Read PROJECT_STATE.md, the relevant architecture/roadmap section and only the affected files.
2. Check branch, working tree and relevant recent commits. Do not overwrite or revert another contributor's work.
3. Identify the authorized work package and acceptance tests. If P00 is not approved, do not implement production application code.
4. Work incrementally; inspect targeted files, make the smallest coherent change, and run proportionate tests. Avoid repeated whole-repo audits or verbose logs.

## Architecture constraints
- Preserve ADR-01–ADR-12 in docs/ARCHITECTURE.md. Raise contradictions before changing decisions.
- Use C# .NET 10, Razor Pages public program, Blazor WASM PWA clinic, PostgreSQL 18. No Vue, microservices or SaaS onboarding in v1.
- Six closed modules: Patients, Appointments, Clinical, Billing, Catalogue, Access/activity. Cross-module use only through contracts, not direct repositories/tables.
- Website and clinic have separate DBs, credentials and deployments; public program cannot access clinic data or API.
- Business rules server-side. Design offline writes with explicit versions, immutable operation IDs, retry receipts and visible conflicts.
- Keep methods normally <=10 lines, preferred <=15; document reasonable exceptions without packing multiple actions onto one line.
- Use clear domain names, focused classes, deterministic tests and dependency inversion where justified. Avoid speculative abstractions.

## Security and verification
- Synthetic data only. No patient information, credentials, keys, or production snapshots in repository, CI logs or AI prompts.
- Deny-by-default server permissions, record-level checks, audited corrections/reversals, exact-decimal billing, database enforcement for overlapping active chairs.
- Test authorization negatives, duplicate operations, concurrent bookings, offline failure/recovery, backup restore, and accessibility where applicable.
- No production provisioning, DNS changes, releases, data migration, credentials or merge to main without explicit authorization. Do not weaken existing approval gates.
- Do not claim legal compliance, security certification or test results not evidenced.

## Handover
Update PROJECT_STATE.md only when facts change: branch/work package, files changed, tests run and results, blockers, next action. Report concisely. Ask only blocking questions. Do not re-read long source documents unless a decision needs the original evidence.
