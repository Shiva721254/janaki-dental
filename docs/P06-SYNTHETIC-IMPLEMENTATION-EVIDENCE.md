# P06 initial bounded synthetic candidate — evidence and remaining work

Owner authorized WP01–WP07 only; no actual bridge, real data, provider activation, deployment or any merge. P03 conditional exact baseline recognition only, 5/8; E06/AT-04/full AT-12, V16/V18 and all retained gates OPEN.

| Package | Candidate status |
|---|---|
| WP01 | Accepted develop baseline and CI verified, feature branch independent. Existing clinic code and all original tests retained. |
| WP02 | Synthetic home, treatments, team, hours/contact, and privacy pages, shared responsive Razor layout, no real factual links; WEB-01 remains open. |
| WP03 | Public-only service/repository contracts, Npgsql and separate migration with fixture-only database constraints and least privilege; PG18 tests written, Docker inaccessible locally. |
| WP04 | Synthetic request form, predefined fixture values, warning, antiforgery, bounded inputs, same-page status; 15 public HTTP/fixture tests passed locally after preview key-provider correction. |
| WP05 | Stable ID/idempotent repeat, changed-content conflict, unknown receipt handling and documented fixture boundary. Actual clinic bridge and R9 remain held. |
| WP06 | Responsive styling, semantic navigation, labels, noindex metadata and lightweight local CSS. Initial separate-process browser attempt timed out; same-process real Chromium rerun succeeded: six pages each at 320, 360, 375 and 1280 px (24/24 status 200, no horizontal overflow), measured local navigation plus resource transferSize 5,535–7,279 bytes. Manual assistive technology, formal cold-cache/network-throttling profile and full accessibility evidence remain open. No real link/SEO facts published. |
| WP07 | Public Release build/test compile passed; 15/15 targeted HTTP tests, application service coverage 100% (12/12 lines); 9/9 action-policy tests and four previously reviewed Node24 pins. Full final candidate CI, actual PG18, formatting and retained quality gates must pass; local dotnet format could not connect to MSBuild host pipe (access denied). |
| WP08 | HOLD; not implemented. |

Quality changes: retain complete accepted develop CI tests and Access coverage, adopt four applicable immutable JDC-CI-001 action pins from reviewed P03 baseline with corresponding lock/checker/tests (no P03 code or workflow/test removals), and add dedicated ≥80% public application service line-coverage gate. Coverage excludes presentation, immutable data record, infrastructure I/O and generated code for business/application measurement only; repository behavior has separate PG18 evidence obligations. Local restore used cached dependencies with NuGet audit off only for local offline restore; hosted workflow retains dependency audit and Gitleaks. No local or hosted success inferred for unexecuted tests. No final P06 acceptance or deployment.

## R01 targeted configuration remediation

Initial hosted CI 51825473486 passed Gitleaks, runtime policy, restore, format, build, analyzer/architecture/unit tests and 49/50 integration cases; the real PG18 successful request/repeat case failed. Suspected late host configuration issue: resolve public synthetic connection settings from the final DI host instead of reading configuration before host build, keep the same local-only approved role/database guard, dispose the owned data source via the singleton repository. Added regression checks for final Testing host config enabled and Production disabled. Local targeted HTTP/config fixture suite: 17/17 passed without a real DB. Fresh full CI and actual PG18 receipt/replay test must pass before any acceptance; do not infer database success from fixture tests. No other gates or restrictions changed.
