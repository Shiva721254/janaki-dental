# Quality-gate implementation roadmap
Status: planned, not installed. No other repository was modified for this baseline.

| Phase | Deliverable | Acceptance evidence |
|---|---|---|
| QG-01 | Inventory project languages, branches and existing checks | Read-only matrix; owner approval to proceed |
| QG-02 | Shared ten-line rule fixtures and per-language analyzers | Golden fixtures: 10 pass, 11 fail, comments/braces, constructors, nested functions, expression bodies, generated/vendor exclusions, statement packing; tests pass |
| QG-03 | Stack-specific formatting, build, static analysis, architecture and unit/integration checks | Isolated test runs, intentional failure demonstrates gate |
| QG-04 | Secrets/dependencies/security and duplication checks | Synthetic leak/vulnerability fixture fails; no real secret; false-positive process |
| QG-05 | Coverage scope and 80% target reporting | Coverage artifact, exclusions and baseline documented |
| QG-06 | Reusable workflows with least-privilege permissions and pinned dependencies | Tested on isolated sample project, no deployment |
| QG-07 | Pilot one product repository on a dedicated branch with PR | Read-only audit, initial findings and remediation plan; approved PR |
| QG-08 | Enable required checks and phased adoption | Owner-approved branch settings; verified block on failing PR; rollback documented |

## Initial gate policy
A new or touched handwritten method over ten lines fails once its language analyzer is validated. Legacy violations are recorded and scheduled for remediation, not concealed with broad exclusions. Build/test, lint/static analysis, dependency boundaries, secrets and critical security defects are blocking when configured and applicable. Coverage target is measured for application/domain and reviewed with a meaningful baseline. No release-ready claim if applicable gates are skipped or failing.

## Implementation caution
This roadmap is not executable CI and does not imply analyzers, reusable workflows, required checks or branch protections already exist. Private consumers must receive policy snapshots using authorized access, not credentials committed to source. No changes to other repositories without separate approval.
