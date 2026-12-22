# Delivery roadmap

| Phase | Scope | Gate |
|---|---|---|
| P00 | Architecture validation, V16/V18, second offline proof, staff/ops owner | Owner reviews evidence before production coding |
| P01 | Private repo structure, CI, synthetic fixtures, .NET solution and module boundaries | Build and boundary tests pass |
| P02 | Accounts, role permissions, MFA and activity | Allowed/refused API tests |
| P03 | Patients, catalogue, appointments, offline workflows | Collision and sync tests |
| P04 | Clinical records, chart, medical history, corrections, images | Dentist review and access checks |
| P05 | Billing, payments, QR record, backup/export | Exact balances, idempotency, restore |
| P06 | Public website and restricted request bridge | Accessibility, page size, retry and isolation |
| P07 | Pilot, security review, acceptance, migration and release | Explicit owner production approval |

P06 may run earlier after P00 approval, isolated from clinical data. R18/R19 English and Western first, Nepali and Bikram Sambat later. Native mobile and SaaS later. No automatic diagnosis, online payment processing, or patient/lab accounts in v1.

## P00 evidence checklist
- Confirm reception/assistant permissions and common device usage (V16); internet outage duration and real Kathmandu-to-Europe connection (V18).
- Using synthetic data: role-partition separation, persistent browser storage, shared-device recovery, forgotten secret, restart, full-week data, notes/payments, retry/duplicate, conflicting booking, upgrade with queued entries.
- Record cases, expected and actual outcomes, residual risk and decision. The existing eleven-check booking trial is not sufficient acceptance.
- Establish operational owner and provider capability verification process.
- Explicit approval required before P01.
