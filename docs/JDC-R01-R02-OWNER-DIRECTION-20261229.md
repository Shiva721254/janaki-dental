# JDC R01/R02 owner direction and implementation readiness

29 December 2026 — owner-approved direction for preparation only; no gate closure, no production implementation, no hosting changes. Supplements [regulatory reconciliation](JDC-REGULATORY-RECONCILIATION-20261229.md) and existing canonical specialist forms and plans. Preserve SS-STD-001, ADR-01–ADR-12, six closed modules, MVC/SOLID/DRY and the ten-line method rule.

## Baselines and functional disposition

Reverified accepted develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`, isolated FASTTRACK-004 candidate `0a4a517babe9a4d7d941d2eff97b08150481708b`, evidence `e12694c17fd23650863aa5f5c54f506a032f51e8` and reconciliation parent `fe1a274c9162c150d6122954ced55b509c1e84bf`. Earlier candidate evidence: 768/768 .NET, 204/204 browser checks, five CI jobs; both candidate push workflows currently report success (runs 52404347626 and 52404347701). No new application test run or transfer of acceptance to a new code candidate. Independent authorization, architecture and fiscal research reviews performed; these are not specialist approvals.

FASTTRACK-004 scope audit did not establish another substantive unblocked functional gap. Clinic/patient registry, appointment review and local lifecycle/reschedule comparison, mobile agenda/navigation/handoff, catalogue/admin summary and public website remain within their existing verified synthetic scope; exactly 16 permitted fixture GETs; no actual clinic activation, persistent offline store, live connection or new mutation. Do not generate speculative code or cosmetic iterations to claim progress.

## R01 — EU now, portable architecture later

Owner direction: retain current EU synthetic hosting; design with interfaces and configuration so a different approved hosting location, including Nepal if required, does not require rewriting domain rules. This is not a determination that EU production hosting is permissible for regulated invoicing. R01 remains open for binding IRD clause, taxpayer scope, lawful residency, backup, access and operational decisions. No provider choice/change or migration.

- Current baseline: BillingModule contains only status repository/service contracts; no implemented invoice or payment repository. Infrastructure composition uses externally configured ClinicDb/NpgsqlDataSource and IClinicTransactionScope. Do not add a generic hosting-provider interface or speculative fiscal implementation to this placeholder.
- After P05 authorization, follow the existing P05 plan: thin endpoint/presentation -> typed billing application service -> domain policy -> focused invoice/payment/adjustment repository interfaces -> infrastructure adapters selected at composition root. Proposed policy port: an effective-dated fiscal-policy abstraction; names/signatures are design candidates, not approved code. Public cross-module contracts only in Janaki.Contracts where a consumer is justified; no direct access to other modules' tables or repositories.
- Region and provider belong in external deployment/database/storage configuration and infrastructure, not domain rules. Keep one deployable application artifact where feasible and preserve existing shared transaction scope for approved same-store work. Approved configuration must be explicit; no automatic region failover, second writes or cross-border transfer. Keep the public website isolated.
- A full approved application/database relocation is a portability design goal, not a guarantee of simple migration. A Nepal-only regulated billing store while clinic remains in EU changes transaction, audit, sync, numbering/receipt idempotency, privacy, backups and restoration boundaries. Require architect and specialist evidence/ADR review (B02/B08/B09, OP-02/P07), minimal approved identity references and valid cross-boundary design before separate authorization. ADR-11's EU secondary backup may require revision for regulated Nepal records. No microservices introduced by this record.

## R02 — presently documented Health Equity Fee exemption

Owner direction: follow current applicable Nepal rules, not a historical or hypothetical default. Official parliamentary written answer (Finance Act 2083 section 18(1)) confirms the Cabinet decision 2083/04/06 granting exemption and publication in the Gazette. Department of Printing's publication report identifies extraordinary issue 31, Part 5, 2083/04/06. The earlier IRD invoice-format notice dated 29 Asar 2083 predates the exemption. Parliamentary answer also describes returning pre-decision amounts within 15 days, depositing unreturned amounts with the Federal Consolidated Fund and reporting to IRD offices. These are source findings, not an instruction to execute refunds or transfers.

- Proposed synthetic prospective reference case as of this review: Health Equity Fee exempt/not charged; distinguish exempt from zero-rated, VAT, PAN invoice classification, and old tax repeal. No active 3% charge in this proposed scenario. Keep dated, versioned fiscal policy inputs; no universal fee/VAT defaults.
- Actual applicability, operative date boundaries, later amendments, original Gazette language, historical adjustment/refund obligations, invoice format, NPR rounding, taxable mixed retail and clinic accounting must be confirmed by qualified Nepal accountant against current authoritative requirements. Direct Gazette notice was not retrieved; limited searches found no subsequent reversal, not conclusive. No real invoice, fee calculation, refund or accounting transfer.
- Proposed implementation after B01/B10 and prerequisites: preserve policy version/effective date with immutable issued invoice record, assess permitted corrections as separate audited events, do not retroactively recalculate an issued record, decline issuance if fiscal policy is unknown/unapproved. No hardcoded current or historical tax rate.

Official evidence links:
- Parliamentary written response: https://na.parliament.gov.np/uploads/attachments/dhiumyioosmoiogw.pdf#page=10
- Department of Printing publication register: https://giwmscdnone.gov.np/media/pdf_upload/PR-2083-04-Shrawan_nszx4hd.pdf#page=2
- Earlier IRD invoice-format notice: https://ird.gov.np/content/13577/public-notice-regarding-format-of-invoice/
- IRD electronic invoice procedure listing (R01; detailed residency clause still requires direct authoritative verification): https://ird.gov.np/content/5490/tax-laws-16910453028/

## Deferred acceptance cases (not implemented or executed)

| Case | Expected evidence after separately authorized implementation |
|---|---|
| R01-P01 | Application/domain assembly contains no region/provider-specific dependency; infrastructure config selects approved adapter; same synthetic fixture contract suite for location-neutral approved adapters. |
| R01-P02 | Missing, invalid or unapproved region/provider configuration fails closed; no network fallback or dual writes. |
| R01-P03 | Same-store atomic business fact/receipt/audit/sync, restoration, numbering and replay invariants preserved; relocated or split architecture needs separately approved design and test evidence. |
| R02-F01 | Approved effective-dated current exemption fixture does not charge Health Equity Fee; VAT/other classifications remain independent. |
| R02-F02 | Historical boundary cases only from accountant-confirmed effective dates; ambiguous/unknown policy prevents issuance. |
| R02-F03 | Policy changes do not reprice issued records; approved corrections/refunds audited independently; exact decimal/rounding checked against accountant-approved examples. |

Keep existing P05 acceptance matrix unchanged; these are supplemental proposed cases. Independent automated, integration and responsive functional verification remains required when code is authorized.

## Gate and decision routing

Preserve P03 formal 5/8; E06 recovery design review/activation; WP06–08 acceptance, actual WP06-AT-04/full AT-12, V16/V18, OFF-02/05, OP-02 and manual auditory/device verification; P04 D01–D06 open, D07 closed scope only, D08 held; P05 B01–B10 pending/held; WEB-01 and real media/TLS; P06 WP08/R9; production key handling/restore and breached-password review; P07 authority. Owner's direction is not accountant, privacy, clinical or architecture approval and does not authorize implementation of held packages.

Next: qualified Nepal accountant confirms R01/R02 and B01–B05 on canonical forms (private return); architect/privacy review records impact and portability constraints with B08/B09; P04 dentist decisions and E06 independent specialist review continue in parallel. Obtain separate milestone-level implementation authorization when prerequisites are met. No new source code, actual patient data, production credentials, live integrations, merge or deployment.
