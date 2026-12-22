# JDC-ARCH-001 — concise architecture baseline

Source: Janaki Dental Clinic complete project documents.pdf (170 physical pages, 22 December 2026), requirements pp. 13–23, decisions pp. 47–49, quality pp. 93–97, priorities pp. 107–110, architecture and ADRs pp. 137–167. Detailed implementation blueprint: https://chatgpt.com/space/page_32ac471ad6d48191b488235ae27cd075 (private owner access).

The source's 12 ADRs are accepted. This compact repository summary is not a new sign-off, and implementation details remain proposals.

## ADRs
1. Modular monolith with six closed modules.
2. C# and ASP.NET Core .NET 10.
3. Blazor WebAssembly PWA, not Vue, for clinic.
4. Independent public website program and database (Razor Pages).
5. Managed PostgreSQL 18; one schema per clinic module.
6. Docker Compose on European Linux VPS for apps; managed DB and image storage.
7. Single clinic now; database per clinic only when SaaS expansion is validated.
8. Browser cookie identity with authenticator MFA.
9. Role-separated encrypted offline copy plus recovery key; pending second proof.
10. Versioned REST API, repeatable operations.
11. Independent encrypted backup at second European provider.
12. One tested artifact, manual release.

## Boundaries
- Public website: approved catalogue/content, contact and appointment requests. Separate DB and login; never access clinic API or clinical DB.
- Clinic: Blazor PWA + server API; six modules own their data. Separate contract interfaces; no cross-module table reads.
- Clinic-side worker pulls public requests and acknowledges after durable import. Unique external request ID, idempotency, no automatic appointment confirmation. Publish approved content back through restricted bridge.
- Managed private object storage for clinical imaging, authorized access and audit; no public clinical object address.
- Future native Kotlin/Swift clients share API; no v1 mobile apps.

## Modules and traceability
Patients R7; appointments R3/R8/R9/R17/R29/R31; clinical R10–R13/R20/R23; billing R14/R22; catalogue R1/R12/R21/R30/R33; access/activity R6/R15. Cross-cutting R4/R5/R16–R19/R32–R33. R24–R28/R34 are proposals, not accepted scope.

## Data/sync
UUID entity/operation IDs, exact-decimal currency and server bill numbering, UTC instants with clinic timezone Asia/Kathmandu, immutable corrections/reversals, append-only audit, PostgreSQL chair overlap constraints. All online writes enforce role and record permissions.
Offline seven-day role-filtered encrypted cache, durable encrypted outbox, local lock, explicit pending/conflict/accepted states, idempotency receipts, reconciliation after authenticated connection. No silent overwrite, lose-response tests, no old image cache. Two disconnected computers do not share live changes. Browser storage eviction and disk loss remain risks. Validate key wrapping/recovery, shared-device permissions and real clinic connectivity before production coding.

## Security and operation
Private separate DB roles, migration role, HTTPS, MFA, minimized data, sensitive logs excluded, no standing vendor access, independent recovery tests, immutable versioned artifacts, manual approval. No real patient data in development.
Draft roles reception/dentist/assistant/admin/owner require V16 staff validation; V18 outage/shared device confirmation. EU hosting is not proof of legal compliance. Provider capabilities, budget and retention decisions remain open.

## Proposed solution
src/Janaki.Public.Web, Janaki.Clinic.Api, Janaki.Clinic.Client, Janaki.Clinic.UI, Janaki.Contracts, Janaki.Modules.{Patients,Appointments,Clinical,Billing,Catalogue,Access}, Janaki.Infrastructure.
tests/ unit, architecture, integration, permissions, contracts, offline, E2E and accessibility.
deploy/ configuration and recovery; .github/workflows/ CI and gated release. Create projects only at approved P01.
