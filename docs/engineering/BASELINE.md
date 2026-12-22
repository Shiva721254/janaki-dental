# Engineering Standard Baseline — Janaki Dental

- **Standard:** SannaSoft Software Engineering Standard (`SS-STD-001 v1.0`, approved baseline 2026-12-22)
- **Source repository:** `https://github.com/Shiva721254/shiva-engineering` (private)
- **Source commit SHA:** `5fcd88a646e4b869c2d71b426580175b7aa2eee9`
- **Pinned local snapshot:** `docs/engineering/`
  - `docs/engineering/standards/*.md` (`SS-STD-001-master.md` and topic standards)
  - `docs/engineering/languages/{README,csharp,typescript}.md`
  - `docs/engineering/quality-gates/{ROADMAP,method-length/SPEC}.md`
  - Root `.editorconfig` copied from source commit
- **Precedence:** Per `SS-STD-001` §1, applicable law, platform constraints, and explicitly approved Janaki Dental ADRs (`ADR-01`–`ADR-12` in `docs/ARCHITECTURE.md`) take precedence. Zero conflicts exist between `ADR-01`–`ADR-12` and `SS-STD-001 v1.0`.
- **Documented non-production baseline exclusions:**
  - `proofs/p00-offline-proof/` — Disposable non-production P00 proof harness retained solely as P00-R01 evidence. Contains prototype methods > 10 lines; excluded from production `SS-STD-001` refactoring. All production code (`src/`, `tests/`) created from P01 onward MUST comply with `SS-STD-001 v1.0`, including the hard 10-line method limit.
- **Automated enforcement status:** Policy pinned; automated Roslyn 10-line analyzer, architecture boundary tests, formatting, coverage (`>= 80%`), and security/secrets CI gates are planned for implementation and validation in **P01** (not yet installed or enforced).
