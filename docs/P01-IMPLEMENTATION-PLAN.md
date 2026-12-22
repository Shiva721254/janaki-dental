# P01 — Implementation Plan (Solution Foundation, CI & Module Boundaries)

- **Status:** Draft for explicit owner & architect approval (**do not start P01 coding until `P00-R01` and this plan are approved**).
- **Preserved Baseline:** All 12 accepted ADRs (`ADR-01`–`ADR-12` in `docs/ARCHITECTURE.md`) + `P00-R01` security findings.
- **Out of Scope for P01:** P02/P03 business features, live patient data, paid hosting provisioning, production deployment, or merge to `main`.

---

## 1. Solution & Project Topology (`.NET 10`)

Strictly follows ADR-01 (modular monolith, 6 closed modules), ADR-02 (`.NET 10`), ADR-03 (Blazor WASM PWA for clinic), ADR-04 (separate Razor Pages public website + separate DB), and ADR-05 (PostgreSQL 18, one schema per clinic module):

```text
JanakiDental.sln
├── Directory.Build.props          # .NET 10, nullable, TreatWarningsAsErrors, analyzer rules
├── Directory.Packages.props       # Central Package Management (pinned exact versions)
├── src/
│   ├── Janaki.Public.Web/         # ASP.NET Core Razor Pages (MVC/PageModel conventions, isolated DB, ZERO clinic references)
│   ├── Janaki.Clinic.Api/         # ASP.NET Core .NET 10 modular monolith host (Controllers/Endpoints, DI composition root, mandatory no-store middleware)
│   ├── Janaki.Clinic.Client/      # Blazor WebAssembly PWA (offline shell, service worker, no Vue)
│   ├── Janaki.Clinic.UI/          # Shared Razor class library (reusable components; future Windows hybrid ready)
│   ├── Janaki.Contracts/          # Cross-module contract interfaces & immutable DTOs ONLY (no EF/DB types)
│   ├── Janaki.Infrastructure/     # Shared PostgreSQL 18 Npgsql/EF plumbing, clock (UTC + Asia/Kathmandu), migration runner, crypto/no-store middleware
│   ├── Janaki.Modules.Patients/   # Schema: patients     (all domain/repo/service implementations internal)
│   ├── Janaki.Modules.Appointments/ # Schema: appointments (chair overlap EXCLUDE USING gist / btree_gist)
│   ├── Janaki.Modules.Clinical/   # Schema: clinical     (notes/chart/allergies never leave module)
│   ├── Janaki.Modules.Billing/    # Schema: billing      (exact-decimal currency, server bill numbers)
│   ├── Janaki.Modules.Catalogue/  # Schema: catalogue    (treatments, approved prices, dentists, chairs)
│   └── Janaki.Modules.Access/     # Schema: access       (accounts, roles, devices, append-only activity)
├── tests/
│   ├── Janaki.Architecture.Tests/ # Automated module-boundary, downward-dependency, internal-visibility & public-web isolation tests
│   ├── Janaki.Fixtures/           # Deterministic synthetic data builders (zero real patient data)
│   ├── Janaki.Unit.Tests/         # Pure domain rule unit tests (xUnit)
│   └── Janaki.Integration.Tests/  # PostgreSQL 18 Testcontainers harness (verifies schema isolation + btree_gist chair-overlap constraint!)
├── deploy/
│   ├── docker-compose.yml         # Local dev/CI stack: PostgreSQL 18 (2 isolated DBs), Janaki.Clinic.Api, Janaki.Public.Web
│   ├── Dockerfile.clinic          # Multi-stage immutable artifact for Clinic API + Blazor WASM
│   └── Dockerfile.public          # Multi-stage immutable artifact for Public Razor Pages website
└── .github/workflows/
    └── ci.yml                     # Build, unit/architecture/PG18 integration tests, analyzer checks, secret scan (NO auto-deploy)
```

---

## 2. Engineering Principles & Standards (`SS-STD-001 v1.0`, SHA `5fcd88a`)

- **Authoritative Standard Confirmed:** `SS-STD-001 v1.0` pinned in `docs/engineering/` (source commit `5fcd88a646e4b869c2d71b426580175b7aa2eee9`, recorded in `docs/engineering/BASELINE.md`).
- **SOLID, DRY, KISS, YAGNI:** Single-responsibility classes, focused domain names (`Appointment`, `TreatmentPlan`, `Bill`), zero speculative abstractions or multi-tenant SaaS scaffolding (ADR-07).
- **Strict Layering & DI (`SS-STD-001` §3, `languages/csharp.md`):**
  - Runtime flow: `Controller/Endpoint → IService → Service → IRepository → Repository → PostgreSQL 18`.
  - Compile-time dependencies: `Presentation → Application → Domain`; `Infrastructure → Application/Domain`. `Domain` MUST NOT depend on infrastructure, web framework, or database packages.
  - Focused application persistence ports (`IRepository` contracts in Application/Domain; implementations in Infrastructure; no redundant generic ORM wrappers; never expose `IQueryable` across boundaries).
  - Constructor DI registered at composition root (`Add<Module>Module`); never capture scoped dependencies in singletons.
  - Explicit DTO mapping, nullable reference types enabled, `async Task` + `CancellationToken` for all I/O (no `async void` except event handlers).
- **Applicable MVC / Razor Conventions:**
  - `Janaki.Public.Web`: Standard ASP.NET Core Razor Pages (`Pages/`, thin `PageModel` handlers, tag helpers, anti-forgery tokens, `<= 200 KB` first-load budget for R32).
  - `Janaki.Clinic.Api`: Versioned REST API (`/api/v1/...`) with thin controllers/endpoints delegating to service contracts, uniform safe ProblemDetails error envelope, and global `Cache-Control: no-store, no-cache, must-revalidate` + `Pragma: no-cache` middleware on all `/api/*` responses.
- **Hard 10-Line Method Limit (`SS-STD-001` §4 & `quality-gates/method-length/SPEC.md`):**
  - **Maximum 10 physical implementation lines** per handwritten method, function, constructor, accessor, local function, and handwritten test (excluding signatures, blank lines, comment-only lines, and standalone braces; counting control lines, multiline expressions, and inline-commented lines; detecting statement packing).
  - Enforced via a custom **syntax-aware Roslyn 10-line analyzer** (`tools/Janaki.Analyzers`) validated against `docs/engineering/quality-gates/method-length/SPEC.md` golden fixtures (`0/1/10/11` lines, comments/braces, constructors, expression bodies, accessors, local/nested functions, multiline calls, compressed statements, generated-code allowlist, fail-closed on parse errors).

---

## 3. Automated Verification & P01 Exit Gate

| Check | Tooling | Pass Criterion |
|---|---|---|
| Formatting & static analysis | `dotnet format --verify-no-changes` + `dotnet build` (`TreatWarningsAsErrors`, nullable) | 0 formatting diffs, 0 warnings/errors |
| Roslyn 10-line analyzer | `tools/Janaki.Analyzers` + golden fixture tests (`SPEC.md`) | All golden fixtures pass (`10` pass, `11` fail, anti-evasion, fail-closed); 0 violations in `src/` and `tests/` |
| Module-boundary tests | `Janaki.Architecture.Tests` (xUnit + NetArchTest/reflection) | 100% pass: `Presentation → Application → Domain`, `Infrastructure → Application/Domain`, zero cross-module internal access, zero `Janaki.Public.Web` → clinic refs |
| Mandatory `no-store` API test | `Janaki.Integration.Tests` (`WebApplicationFactory`) | Every `/api/*` response emits `Cache-Control: no-store` |
| PostgreSQL 18 `btree_gist` proof | `Janaki.Integration.Tests` (Testcontainers `postgres:18`) | Real PostgreSQL 18 schema-per-module migration + `EXCLUDE USING gist` rejects overlapping active chair bookings at DB level (closing `OFF-09` partial gap) |
| Coverage reporting | `coverlet` / `dotnet test --collect:"XPlat Code Coverage"` | Coverage artifact generated; >= 80% target tracked for business/application logic with documented exclusions |
| Security & hygiene | `dotnet list package --vulnerable --include-transitive` + Gitleaks | 0 critical/high vulnerabilities; 0 leaked secrets; synthetic fixtures only |
| Docker & GitHub Actions CI | `docker build` + `.github/workflows/ci.yml` | Reproducible immutable container builds; pinned action SHAs; zero live secrets; manual release gate (ADR-12) |

---

## 4. Explicit Approvals Needed Before Starting P01

1. Owner & architect approval of corrected `P00-R01` evidence and residual risks (`docs/P00-ARCHITECTURE-VALIDATION.md`).
2. Owner & architect approval of this `SS-STD-001 v1.0`-aligned `P01` implementation plan (`docs/P01-IMPLEMENTATION-PLAN.md`).
