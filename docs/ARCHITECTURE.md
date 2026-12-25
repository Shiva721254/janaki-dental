# JDC-ARCH-001 — concise architecture baseline

Source: Janaki Dental Clinic complete project documents.pdf (170 physical pages, 22 December 2026), requirements pp. 13–23, decisions pp. 47–49, quality pp. 93–97, priorities pp. 107–110, architecture and ADRs pp. 137–167. Detailed implementation blueprint: https://chatgpt.com/space/page_32ac471ad6d48191b488235ae27cd075 (private owner access).

The source's 12 ADRs are accepted. This compact repository summary is not a new sign-off, and implementation details remain proposals.

## ADRs
1. Modular monolith with six closed modules.
2. C# and ASP.NET Core .NET 10.
3. Blazor WebAssembly PWA, not Vue, for clinic.
4. Independent public website program and database (Razor Pages).
5. Managed PostgreSQL 18; one schema per clinic module.
6. Docker Compose on European Linux VPS for apps; managed DB and image storage.
7. Single clinic now; database per clinic only when SaaS expansion is validated.
8. Browser cookie identity with authenticator MFA.
9. Role-separated encrypted offline copy plus recovery key; pending second proof.
10. Versioned REST API, repeatable operations.
11. Independent encrypted backup at second European provider.
12. One tested artifact, manual release.

## Boundaries
- Public website: approved catalogue/content, contact and appointment requests. Separate DB and login; never access clinic API or clinical DB.
- Clinic: Blazor PWA + server API; six modules own their data. Separate contract interfaces; no cross-module table reads.
- Clinic-side worker pulls public requests and acknowledges after durable import. Unique external request ID, idempotency, no automatic appointment confirmation. Publish approved content back through restricted bridge.
- Managed private object storage for clinical imaging, authorized access and audit; no public clinical object address.
- Future native Kotlin/Swift clients share API; no v1 mobile apps.

## Modules and traceability
Patients R7; appointments R3/R8/R9/R17/R29/R31; clinical R10–R13/R20/R23; billing R14/R22; catalogue R1/R12/R21/R30/R33; access/activity R6/R15. Cross-cutting R4/R5/R16–R19/R32–R33. R24–R28/R34 are proposals, not accepted scope.

## Data/sync
UUID entity/operation IDs, exact-decimal currency and server bill numbering, UTC instants with clinic timezone Asia/Kathmandu, immutable corrections/reversals, append-only audit, PostgreSQL chair overlap constraints. All online writes enforce role and record permissions.
Offline seven-day role-filtered encrypted cache, durable encrypted outbox, local lock, explicit pending/conflict/accepted states, idempotency receipts, reconciliation after authenticated connection. No silent overwrite, lose-response tests, no old image cache. Two disconnected computers do not share live changes. Browser storage eviction and disk loss remain risks. Validate key wrapping/recovery, shared-device permissions and real clinic connectivity before production coding.

## Security and operation
Private separate DB roles, migration role, HTTPS, MFA, minimized data, sensitive logs excluded, no standing vendor access, independent recovery tests, immutable versioned artifacts, manual approval. No real patient data in development.
Draft roles reception/dentist/assistant/admin/owner require V16 staff validation; V18 outage/shared device confirmation. EU hosting is not proof of legal compliance. Provider capabilities, budget and retention decisions remain open.

## Proposed solution
src/Janaki.Public.Web, Janaki.Clinic.Api, Janaki.Clinic.Client, Janaki.Clinic.UI, Janaki.Contracts, Janaki.Modules.{Patients,Appointments,Clinical,Billing,Catalogue,Access}, Janaki.Infrastructure.
tests/ unit, architecture, integration, permissions, contracts, offline, E2E and accessibility.
deploy/ configuration and recovery; .github/workflows/ CI and gated release. Create projects only at approved P01.

## CI action runtime lifecycle — JDC-CI-001 (25 December 2026)

GitHub Actions' JavaScript execution runtime (`runs.using` in the upstream action manifest) is distinct from the project Node.js version installed by `setup-node`. The current project test runtime stays Node.js 22; every reviewed JavaScript action must declare the supported Node.js 24 runtime. Never suppress a deprecation warning with a runtime override. Do not move to a new major solely to eliminate a warning; review released behavior, runner requirements, and security impact.

- Lock each external action to an immutable full 40-character commit SHA, documented release version and exact upstream manifest runtime in `.github/action-runtime-lock.json`. Inspect the upstream release and action.yml at that SHA; do not infer runtime from the action's version tag. No unreviewed action, floating tag, or stale lock entry.
- `deploy/check_action_runtime.py` and its negative tests enforce the reviewed lock in CI. Workflow files must use canonical single-line `uses: owner/repo@full-sha` syntax; dynamic references, reusable/local/composite actions or alternate YAML representation require explicit policy review and extension before adoption. The checker is a conservative repository-format guard, not a general YAML parser or verification of arbitrary hostile workflow changes. Lock metadata is reviewed evidence, not automatically fetched from the network on every run.
- Weekly Dependabot GitHub Actions updates target `develop`; each PR must be reviewed, refresh the lock and run the complete CI including Gitleaks. Dependabot configuration is effective once present on the repository's default branch. No auto-merge and no bypass flags. Review the upstream runner deprecation notices and runtime lock at least quarterly; the lock has a mandatory review deadline (initially 25 March 2027). Update supported runtime policy and pins before any announced retirement. For self-hosted runners, Node.js 24 actions require runner version at least 2.327.1; verify the installed version before adoption.
- Existing history scans, exact-fingerprint exceptions, test/coverage gates, minimum privileges, full-history checkout and artifact behavior remain unchanged. Preserve protected-branch and release approval gates. The workflow and runtime lock are local implementation policy under the existing accepted architecture, not a revision of the 12 ADRs or the pinned engineering standard.

## Tiered CI validation — JDC-CI-002 (owner-approved pilot, 25 December 2026)

- **Fast feature feedback**: `.github/workflows/fast-ci.yml` runs on `feature/**` pushes. Its distinct `fast-build-and-tests` and `fast-secrets-scan` jobs enforce runtime policy, strict method limits, formatting/build, focused offline JS and Analyzer/Architecture/Unit tests and full-history Gitleaks. Superseded fast runs on the same ref may be cancelled; a green fast run is never integration evidence. npm download cache uses the pinned JS lockfile; no unreviewed NuGet cache or action dependency is introduced.
- **Full integration acceptance**: `.github/workflows/ci.yml` retains both existing required job names (`build-test-and-gates`, `secrets-scan`) and their complete steps unchanged. It runs for every PR targeting develop/main, pushes to develop/main and `integration/**`, and explicit workflow dispatch (available once the workflow is on the default branch). No path filter, skipped-job substitute or cancellation of full runs is introduced. To run full validation on an unmerged work package, use a temporary integration branch referencing the exact reviewed candidate, or an available manual dispatch; final PR checks must also pass on its exact candidate and current target base.
- **Release**: all full checks plus independent phase acceptance, field/production obligations, owner approval and existing manual release gate. Full CI has no deployment steps. No branch protection settings are changed. Fast status names must never replace full required status names. Existing separately required live WASM/API browser acceptance is not replaced by the offline browser gate.
- **Pilot**: run the same isolated commit as a feature push and integration push, record measured durations, and independently verify both pass, including full Gitleaks, PG18, coverage, dependency scan and Docker. Only then consider adopting the policy on the unified branch with explicit documented results. No documentation-only path filtering, full-run concurrency, full-suite parallelization or NuGet caching during the initial pilot; evaluate separately after safety and timing evidence.
