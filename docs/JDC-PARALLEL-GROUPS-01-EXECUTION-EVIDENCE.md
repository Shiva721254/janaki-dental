# JDC-PARALLEL-GROUPS-01 — independent review outputs

Date: 2026-12-27. Owner authorized the three parallel groups, restricted staging subject to all existing checks, and preparation of P03 integration. This record is readiness evidence, not a deployment, implementation, merge or formal acceptance.

## Group A — release/website readiness

Independent review confirmed PR #41 merged into develop b33827ac76cd966f55fcf8851356e63b7e48acd3, post-merge workflow 52042564158 all four jobs green, artifact 17948734793 unexpired when inspected. Local original ZIP SHA-256 4cd52ff8d10877e9e0c2f4e5ac82434f7ecd24eeb315fab2337488dd08ab6de2 independently recomputed; contained image archive SHA-256 d14cc1b8896736b35ba498a88cbda56eea62ecfd310156a96ae9062bc42aa877 independently recomputed. Embedded provenance matches source, workflow/attempt and image ID sha256:5d89b1e60fab62cc67f61797b805218d16afd929106bebcddc0c01a0b40f2aa0. Not a new live image observation.

CI exact-candidate smoke and PG18 Compose verification passed (job 160914476370); separate rollback CI job 160914476224 used disposable fixture images, not PR #41 candidate-specific or operational rollback proof. Independent visual review matched public app tree 52a6c05df9d89dc811155af650cf355939df1596, 12 bounded actual 200% zoom records and 6 bounded 400% horizontal reflow records with zero overflow, 24 card geometry records with clear flags, isolated homepage 186,967 bytes / 200,000-byte budget, hero 70,798 encoded bytes. Manual auditory accessibility, real network and other open gates are not accepted by those observations.

Live deployment BLOCKED: current authorized server console unavailable in this session; local Docker API denied access. Fresh operator baseline, exact rollback tag identity, candidate-specific controlled rehearsal and independent exact-release handoff review remain required. Do not execute prior release-specific script unchanged. Once every applicable prerequisite passes, use existing approved restricted staging procedure for the exact artifact only and verify fresh authenticated routes, hero, performance, disabled request, response headers, anonymous protection and Boekhouding continuity. No server, unrelated service, DNS/OS changes, production release or gate closure. No live action performed.

## Group B — P03 integration preparation

Latest develop and full conditional a9b4d4eb39fa95f3c83b2c27d2ef64377011417f both branch from 46f559dcc6d3f6fbdf040cf426e10a3935ff70ef. Candidate 96 commits / 199 changed paths versus develop 147 commits / 115 changed paths. Eight overlaps, six divergent: current action lock, ci.yml, PROJECT_STATE.md, Clinic.Api/Program.cs, Clinic.Client/App.razor and Clinic.Client/wwwroot/index.html. Two shared identical action-runtime checks. Tree SHA comparison is not a merge prediction.

Recommended narrower first integration: exact historically accepted WP01–WP05 snapshot 64ce38c01c61b9ccb8ef80929a8267e0c6393610; verified historical exact-head CI 51649754430 2/2 successful. Historical state reports 308/308 tests and line coverage (Access 96.32%, Patients 94.51%, Catalogue 88.61%, Appointments 97.54%); not rerun on current baseline. This ancestor is 23 commits / 95 changed paths divergent from common baseline, only three divergent shared paths: ci.yml, PROJECT_STATE.md, Clinic.Api/Program.cs. Full candidate has 73 later commits / 115 additional changed paths to inspect only under later gated review.

Proposed next packet (separate explicit implementation/integration authority, no merge implied):
1. Reverify current develop and preserve existing untracked desktop work. Prepare an isolated candidate based on current develop; inventory exact accepted WP01–05 deltas first, do not wholesale merge full a9b4d4eb.
2. Stage WP01 contract/schema/transaction foundations; WP02 audited patient registry; WP03 catalogue; WP04 scheduling and PG18 conflict rules; WP05 atomic idempotent sync/receipt contract. Reconcile composition root and shared infrastructure with the current source, not historical overwrites.
3. Preserve current four CI jobs, runtime locks, tests, coverage thresholds, rollback fixtures and PROJECT_STATE.md acceptance record. Only add compatible existing P03 quality evidence as needed. Run exact combined candidate CI, targeted unit/integration/architecture tests, PostgreSQL 18 concurrency and rollback, coverage, dependency, Gitleaks and Docker checks; obtain independent review.
4. WP06–WP08 remain gated; inspect separately; never infer functional acceptance or merge/full approval from the historical CI. No public-to-clinic bridge or live appointments.

## Group C — branded PWA and P05 readiness

Remote tree comparison: develop has 17 Clinic.Client/UI blobs vs full P03 34. Six identical, five same-path changed (App.razor, Program.cs, index.html, manifest.webmanifest, UI/_Imports.razor), 23 candidate-only, six develop-only branding files. Preserve current approved assets, manifest/icons and startup regression; B owns common composition and reconciliation. C owns test/readiness matrix, not shared source edits.

Lanes: (C1) exact integrated shell/startup, manifest/icons and synthetic responsive/keyboard/installed-device checks; (C2) rerun bounded WP06/WP07 .NET/JS, PG18 API and real multi-tab browser evidence against subsequently authorized exact candidate, retaining E06 specialist decision then separate implementation authority and actual WP06-AT-04/full WP06-AT-12/formal 8/8 acceptance; (C3) P05 specialist worksheets with existing B01–B10 and acceptance scenarios, fictional amounts only. OFF-02 actual installed Chrome/Edge storage/persistence and eviction evidence; OFF-05 actual OS reboot using synthetic data; OFF-06 real V18 link; two-source V16/V18 field evidence. No simulation substituted for field acceptance, no native mobile apps in v1 without approved architecture change.

Billing is still scaffold: P05 review candidate cf1562ff billing module files are identical to develop and P03. B01–B10 remain held: use the existing specialist worksheet, route to responsible qualified functions, no invented financial/tax policy. No actual payment initiation/provider activation or application code.

## Antigravity — separate operator-independent runtime evidence assignment

AG-RUNTIME-41: use the existing downloaded PR #41 artifact and only an isolated disposable local Docker environment, if accessible. Do not fetch it repeatedly, make any live VPS connection, touch existing containers, use actual data, change source or server state, or modify CI. Reuse existing reviewed candidate-specific validation workflow; record actual local runtime and controlled rollback rehearsal evidence for exact release and exact preserved previous-image identity only if available, comparing to existing expected behavior. Where previous image or local runtime unavailable, stop and mark NOT RUN; fixture evidence is not an operational rollback pass. Report exact input identities, actual evidence, limits, and independent review needed. Do not deploy or suggest the old release script unchanged. Owner will handle live baseline and field/specialist evidence through existing authorized workflow.

## Gate disposition

P00–P02 accepted. P03 remains 5/8 formal (WP01–WP05); WP06–WP08, E06 specialist review, WP06-AT-04, full WP06-AT-12, V16/V18 and all other original gates remain open. P04 and P05 held per D/B decisions; P06 standalone synthetic WP01–07 conditional; WP08/R9 held. Readiness reports completed; implementation, candidate integration, fresh CI, live staging release and clinical/production acceptance are not completed. No code change, merge, server update, new acceptance decision, real patient data or payment activation in this record.

Sources: PR #41 and workflows 52042564158, 51649754430, 51815445472; GitHub exact tree comparisons; local release archive SHA verification; previous project state and existing readiness documents.