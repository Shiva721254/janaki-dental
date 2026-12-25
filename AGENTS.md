# Janaki Dental — AI development instructions

- **Project:** Janaki Dental Clinic Digital Platform
- **Policy:** `SS-STD-001 v1.0`
- **Source commit:** `5fcd88a646e4b869c2d71b426580175b7aa2eee9` (`Shiva721254/shiva-engineering`, pinned locally in `docs/engineering/`)

## Start each task
1. Read `PROJECT_STATE.md`, `docs/engineering/standards/SS-STD-001-master.md`, the applicable guide in `docs/engineering/languages/` (`csharp.md`, `typescript.md`), and only the affected architecture/roadmap/source files. If the pinned snapshot is unavailable or conflicts with project requirements, pause and report rather than inventing standards.
2. Check branch, working tree and relevant recent commits. Do not overwrite or revert another contributor's work.
3. Identify the authorized work package and acceptance tests. Do not implement production application code without explicit owner approval for the active phase.
4. Work incrementally; inspect targeted files, make the smallest coherent change, and run proportionate tests. Avoid repeated whole-repo audits or verbose logs.

## Engineering & architecture constraints (`SS-STD-001 v1.0` + `JDC-ARCH-001`)
- Preserve `ADR-01`–`ADR-12` in `docs/ARCHITECTURE.md`. Raise contradictions before changing decisions.
- Use C# / ASP.NET Core `.NET 10`, Razor Pages public website, Blazor WASM PWA clinic, PostgreSQL 18. No Vue, microservices, or SaaS onboarding in v1.
- Six closed modules: `Patients`, `Appointments`, `Clinical`, `Billing`, `Catalogue`, `Access`. Cross-module use only through `Janaki.Contracts`, never direct repositories or tables.
- Website and clinic have separate DBs, credentials and deployments; public website cannot access clinic data or API.
- Apply SOLID, DRY, KISS, YAGNI, applicable MVC/Razor conventions, thin controllers, injected service and focused repository interfaces, constructor DI, `Presentation → Application → Domain` and `Infrastructure → Application/Domain` dependencies, no `IQueryable` leakage, explicit DTO mapping, `async Task` + `CancellationToken` for I/O, and no scoped-in-singleton captures.
- **Hard 10-line method limit (`SS-STD-001` §4):** Every handwritten method, function, constructor, accessor, local function, and handwritten test MUST contain at most **10 physical implementation lines** (excluding signatures, blank lines, comment-only lines, and standalone braces; counting control lines, multiline expressions, and inline-commented lines; no statement packing or artificial micro-helpers). Generated/vendor paths excluded only via documented allowlists.
- Business rules server-side. Design offline writes with explicit versions, immutable operation IDs (with payload-hash mismatch rejection), encrypted sync receipts, retry receipts, and visible conflicts. Every clinic `/api/*` endpoint MUST emit `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.

## CI action lifecycle
- Follow JDC-CI-001 in `docs/ARCHITECTURE.md`: use only reviewed immutable action pins and supported upstream runtimes, keep `.github/action-runtime-lock.json` synchronized, run the policy tests, and review Dependabot updates before merge. Never suppress runtime deprecation warnings or bypass existing security/quality gates.

- Follow JDC-CI-002 once adopted: use fast feature feedback during development; require full checks on the exact integration/PR candidate before protected merges. Never substitute fast checks for full required status checks or bypass offline/live acceptance.

## Security and verification
- Synthetic data only. No real patient information, credentials, keys, or production snapshots in repository, CI logs, or AI prompts.
- Deny-by-default server permissions, record-level checks, audited corrections/reversals, exact-decimal billing, PostgreSQL 18 `btree_gist` enforcement for overlapping active chairs.
- Target >= 80% meaningful business/application logic line coverage (measure and report exclusions). Test authorization negatives, duplicate/tampered operations, concurrent bookings, offline eviction/failure/recovery, backup restore, and WCAG 2.2 AA accessibility where applicable.
- No production provisioning, DNS changes, releases, data migration, credentials, force-push, or merge to `main` without explicit authorization. Do not weaken existing approval gates.
- Do not claim legal compliance, security certification, or test results not actually evidenced.

## Handover
Update `PROJECT_STATE.md` only when facts change: branch/work package, files changed, tests run and results, blockers, next action. Report concisely. Ask only blocking questions.
