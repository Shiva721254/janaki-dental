# JDC-V18 — clinic field evidence capture

**Status: OPEN / NOT EXECUTED.** Owner-led template only. Source baseline: `79b193194b7052d166db297601cd90bc50286624`. This is preparation for P00 AC-03 and OFF-06, not evidence, closure, policy change or release authorization.

## Scope

Clinic owner/operations performs or separately authorizes bounded measurements to an approved EU test endpoint from the actual Kathmandu clinic network. No patient information, production credentials, new paid service, intrusive network activity, or network changes. Do not send sensitive records or identities into Git. Synthetic staging measurements, simulated latency and a dashboard screenshot alone are not Kathmandu-to-EU evidence. Record blank or unknown values honestly.

## A. Measurement session

| Field | Observation |
|---|---|
| Date/time, timezone and approved observer role | |
| Clinic workstation alias and access-link type | |
| Approved EU test endpoint/region and measurement method | |
| Observation duration, sample count, interruptions or limitations | |
| Round-trip latency minimum, median, p95 and maximum (ms) | |
| Packet loss (%) | |
| Download and upload bandwidth (Mbps) | |
| Evidence reference (redacted; retain off-repo if sensitive) | |

Use additional copies of this session table for different relevant connections, time periods or workstations. Do not fill missing measurements with estimates.

## B. Outage history and workflow

| Field | Observation |
|---|---|
| Observation period and source | |
| Typical outage duration and approximate frequency | |
| Longest known outage and whether it was observed or reported | |
| Concurrent PCs during outages; need for live sharing between PCs | |
| Independently referenced evidence and known limitations | |

## C. Clinic workstation inventory

Total clinic PCs: ______

| Device alias | Shared or personal | Role/workstation pattern | OS/version | Chrome version | Edge version | Evidence reference |
|---|---|---|---|---|---|---|
| | | | | | | |

Do not record device serial numbers, credentials or patient/user names. Add a row for each in-scope clinic computer.

## D. Two-source reconciliation

| Source | Observer/role and date | Evidence reference | Findings / limitations |
|---|---|---|---|
| 1 — actual clinic measurement/observation | | | |
| 2 — independently recorded clinic staff/owner confirmation or another recorded observation | | | |

Reconcile disagreements and missing evidence explicitly. Source 2 cannot replace actual real-link measurement.

## E. Owner and architecture decision (review after evidence)

| Question | Decision / source |
|---|---|
| Actual RTT, loss, bandwidth, outage history, device count/sharing and browser versions complete from two sources? | |
| Option A (offline PWA) suitable, Option B comparison needed, or insufficient evidence? | |
| Reason; if recurring multi-hour outages require multiple live PCs, explicitly reassess Option A vs Option B | |
| Supported offline unlock window recommendation (not a policy change) | |
| Owner + architecture review record and date | |

Until a separate reviewed decision, retain the current P03 default 24-hour unlock cap, configurable only within [12h, 7d]. A filled form is evidence for review, not closure or authorization. V18, OFF-02, OFF-05, OFF-06, P03/E06, P04/P05 and other outstanding gates remain open as applicable. No real data, deployment or application implementation is approved here.

## Canonical sources

- [P00 architecture validation](P00-ARCHITECTURE-VALIDATION.md): V18, AC-03 and OFF-06.
- [P03 implementation plan](P03-IMPLEMENTATION-PLAN.md): bounded offline unlock policy and retained obligations.
- [Post-integration readiness](JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md): V18 ownership and dependencies.
- [Owner and specialist questionnaires](JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md): Part A, question 2.
