# Janaki Dental Clinic Digital Platform

Private SannaSoft project for the Kathmandu clinic: mobile-friendly public website and offline-capable staff application.

**Current phase: P00 — architecture validation.** No application implementation or production deployment is authorized by this repository initialization.

## Baseline
- C# / ASP.NET Core .NET 10; Razor Pages for public website; Blazor WASM PWA for clinic staff.
- Modular monolith, six modules; separate public and clinical databases in managed PostgreSQL 18.
- European VPS running independently deployed containers; private image storage; independent encrypted backups.
- See [architecture](docs/ARCHITECTURE.md), [roadmap](docs/ROADMAP.md), [project state](PROJECT_STATE.md), [AI development rules](AGENTS.md).

## Development
Use `develop` as integration branch; create focused `feature/` or `docs/` branches and review changes via PR. `main` is the release baseline; no automated live deployment.
No real patient data, credentials, production exports or keys in Git, CI, AI tools or tests.

## Start here
Read AGENTS.md and PROJECT_STATE.md. Complete P00 acceptance evidence and obtain explicit owner approval before starting P01.
