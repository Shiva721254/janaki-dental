# JDC-V21 - functional completion plan

Baseline: V20 isolated candidate `d1f326076088a2ca40ec4f7212c71c3b82ac450d`; 619 automated tests and 143 real Chromium checks passed in V20. Accepted develop baseline `e9f6483fefd9e0b4e95b987b4e522005c0352e54` is separate. This workspace is an isolated source copy, not a release or phase acceptance.

## Six workstreams

| Track | V21 authorized scope | Remaining boundary |
|---|---|---|
| Clinic | Explicit selected scoped patient-to-advisory booking handoff | No clinical records or patient mutations |
| Appointment | Show original/proposed slot comparison in reviewed reschedule; desktop reveals incoming mobile selection | No appointment mutations, availability guarantees or real server integration |
| Mobile | Explicit eligible visible-slot handoff to both local reviews | No native app, persistence, real identity or write requests |
| Administration | Preserve independent worklist/date/chair/time regression checks | Operational authorizations held |
| Public | Preserve isolated fictional review/receipt and default-denied submission checks | WP08/R9, bridge, real submission held |
| QA | Independent source review and targeted regression; actual hosted full quality/browser checks still required | No release gates closed by synthetic checks |

## Remaining effort estimate

Planning estimates, not measured percent complete or promised dates. Engineer-days represent work, not calendar days. With parallel work and decisions available, indicative elapsed time is 3-6 working weeks; waiting for specialists, owner approvals, real-device measurements or providers is excluded.

| Scope | Engineer-days | Status |
|---|---:|---|
| Connected authorized synthetic workflow consolidation | 2-4 | Active |
| P03 outstanding WP06-WP08 verification and acceptance preparation | 3-6 | Mixed; decisions and manual checks held |
| P04 clinical records and dental charting | 8-15 | Held; D01-D06/D08 and dentist review |
| P05 billing and backup/export | 7-12 | Held; B01-B10 and authorization |
| P06 outstanding public website/bridge scope | 3-6 | WP08/R9 held; WP02/WP06 partial |
| P07 pilot, security, migration and release readiness | 5-10 | Held; explicit release approval |
| Total indicative remaining effort | 28-53 | Conditional |

P00-P02 accepted; P03 conditional 5/8; P06 standalone WP01-WP07 slice conditionally accepted (owner-reported disposition). Do not reinterpret phase count as effort completion. P04 and P05 implementation is held.

All outstanding architecture, acceptance, operational, security and manual gates remain open, including WP06-WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, architecture V16/V18 (not iteration labels), OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review. No live integrations, actual clinic bridge, real patient data, merges, deployments or new acceptance.
