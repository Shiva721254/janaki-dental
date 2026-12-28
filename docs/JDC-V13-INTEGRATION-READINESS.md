# JDC-V13 — accepted-application integration-readiness candidate

## Authorization and baseline

Owner approved V13 for integration-readiness assessment and isolated synthetic implementation within authorized functional boundaries, with six workstreams in parallel; no live integrations, merges or deployments.

- Accepted develop: `e9f6483fefd9e0b4e95b987b4e522005c0352e54` (push CI `52111781676`, previously verified green).
- V12 isolated proof candidate: `401a485b88611fc0a415c75a42b59391a8dba19a`, hosted workflow `52158229230` (2/2 jobs; evidence `1b6a9d4812ec46527e07cfc109e79919bbb9a3ee`). V12 browser assertions are proof evidence, not accepted application integration.
- V13 is derived from accepted develop, not from the proof branch. Test additions use real accepted P03 WP01–WP05 application ports/DTOs and existing disposable synthetic PG18 fixtures, plus actual P06 public Razor Pages TestServer paths. No production source, schema, CI workflow, permissions or deployment changes.

## Six-workstream boundary mapping

| Workstream | Isolated V13 readiness implementation | Still not integrated / accepted |
| --- | --- | --- |
| Clinic | Completed appointment review, current/expired patient assignment and reschedule/cancel registry handover through accepted ports; appointment metadata only. | Clinical charting, treatment records and E06/P04 specialist decision; actual client workflows. |
| Appointments | Cross-clinic-date/dentist transfer, optimistic version consistency, collision recovery and retry through actual management port. | Integrated reception editor, check-in workflow, UX and actual patient-facing appointment intake. |
| Mobile | Accepted offline read contract reflects cancellation/version refresh and patient scope with/without another booking; previous snapshot unchanged. | Real Blazor mobile UI, installed PWA/cache/outbox, device persistence, offline write/sync activation and actual agenda/search UI. |
| Administration/reporting | Actual appointment daily reads provide synthetic date/status/dentist scoped counts; no production report. | Billing data/amounts, financial reports, actual report generation, print and P05. |
| Public website | Actual public Request preview journeys remain within standalone synthetic scope. | Real intake, website-to-clinic bridge, actual published clinic information, WEB-01 and final P06 acceptance. |
| Verification | Independent accepted-source review of appointment/mobile scenarios; exact branch CI required. | Runtime pass only after exact candidate hosted evidence, and separate human/device/operational review gates remain. |

## Verification status before CI

Local Git blob checks verified the relevant accepted source and test inputs. The local working reconstruction is not an exact complete checkout; missing media/documentation and host environment restrictions prevent claiming a full local pass. Docker access was denied by the host. Hosted branch CI is the existing non-deployment quality gate. No gate was edited or weakened. Candidate runtime results must be recorded separately after the exact run.

## Outstanding gates (unchanged)

P00–P02 accepted; P03 conditional milestone only (formal 5/8; WP06–WP08 remain open, WP06-AT-04/full WP06-AT-12 open); E06 specialist review Rev 3 `73640a0`; P04 D01–D06/D08 held (D07 reported closed); P05 B01–B10 held; P06 standalone conditional scope, WP08/R9 held; V16 staff roles, V18 connectivity/device measurements, OP-02 EU provider/backup evidence, OFF-02 installed PWA persistence, OFF-05 OS reboot, production key management/restore and breached-password screening, WEB-01, real media/TLS performance, and manual auditory accessibility. Preserve all prior gates, including unlisted ones from PROJECT_STATE.md. No real data, real clinic bridge, clinical/billing/provider activation, production release, merge or deployment authorized.

## Next decision

Verify the exact test-only candidate. Then define a separately approved bounded P03 WP06/WP07 readiness slice against the actual Blazor client with explicit acceptance and gate dependencies, not a transfer of V12 demo state. Do not equate server-side regression success with actual clinic, reception or mobile UI availability.
