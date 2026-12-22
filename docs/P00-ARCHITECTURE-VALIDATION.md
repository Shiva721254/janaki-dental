# P00 — Architecture Validation Work Package

- **Baseline:** JDC-ARCH-001 rev 1.0 (`docs/ARCHITECTURE.md`, `docs/ROADMAP.md`, and the 170-page approved project document dated 22 Dec 2026)
- **Status:** **`P00-R01` + `JDC-SEC-003` complete (`30 PASS, 8 PARTIAL, 0 FAIL` across 38 Chrome/Edge checks; `JDC-REV-003`).** Ready for final PR merge gate into `develop` (`feature/p00-r01-remediation` → `develop`); P01 foundation (`feature/p01-solution-foundation`) starts after merge into `develop`.
- **Evidence retained:** Non-production proof harness and results retained in `proofs/p00-offline-proof/` (prototype authentication and key recovery are explicitly **non-production**).

---

## 1. Preserved Architecture Decisions (ADR-01–ADR-12)

All 12 accepted ADRs (D28–D32, pp. 163–167) are preserved without modification or contradiction:

| ADR | Accepted Decision | P00 Validation Focus |
|---|---|---|
| ADR-01 | Modular monolith, 6 closed modules (Patients, Appointments, Clinical, Billing, Catalogue, Access/activity) | Verify downward-only module contracts & closed `internal` boundaries |
| ADR-02 | C# / ASP.NET Core .NET 10 (LTS until 14 Nov 2028) | Confirm toolchain & Sonar S138 (<=10/15-line method rule) plan for P01 |
| ADR-03 | Blazor WebAssembly PWA for clinic (not Vue) | Validate persistent storage, service worker upgrade & offline crypto in Chrome and Edge (`N12`) |
| ADR-04 | Independent public website (Razor Pages) + separate DB | Confirm strict isolation (pull-only clinic bridge every minute; no website-to-clinic calls) |
| ADR-05 | Managed PostgreSQL 18; one schema per clinic module | Verify 5 provider guarantees incl. `btree_gist` for chair-overlap exclusion |
| ADR-06 | Docker Compose on EU Linux VPS; managed DB & private image storage | Confirm provider capabilities, provider-level firewall (ports 80/443 only), and budget |
| ADR-07 | Single clinic v1; DB-per-clinic only when SaaS is validated | Confirm zero SaaS onboarding/multi-tenant tables in v1 |
| ADR-08 | ASP.NET Core Identity cookie sign-in + authenticator MFA (30-day trusted device; 10-min idle lock; 12-hr re-auth) | Confirm MFA & shared-device lock/switch behavior (V16) |
| ADR-09 | Role-separated encrypted offline copy (`reception` + `clinical` parts) + per-user key locks + server recovery key | **Core P00 gate:** second synthetic offline proof (`OFF-01`–`OFF-10`) |
| ADR-10 | Single versioned REST API with client-generated UUIDs & 30-day backward compatibility | Validate lose-response retries, idempotency receipts & versioned conflict checks |
| ADR-11 | Nightly encrypted backup to 2nd EU provider (30-day immutability, offline key held by 2 named people) | Confirm 2nd provider, key custodians & quarterly restore owner |
| ADR-12 | One immutable tested Docker artifact, manual release by named person | Confirm operational owner & manual release checklist (private GitHub repo) |

---

## 2. Requirements Traceability Matrix (RTM)

Aligned with the approved requirements (`R1`–`R23`, `R29`–`R33`), MoSCoW priorities (pp. 105–108), and functional/non-functional IDs (`F*`, `N*`):

| Req ID | Summary | MoSCoW | Module / Boundary | Governing ADR(s) | Target Phase | Key Checks / Stories |
|---|---|---|---|---|---|---|
| R1 | Real treatments, dentists, opening hours (approved before publish) | Must | Catalogue / Public Web | ADR-01, ADR-04 | P03 / P06 | F1.1–F1.2, US1, V1, V20 |
| R2 | One-tap call, email, and map links | Must | Public Web | ADR-04 | P06 | F2.1, US2 |
| R3 | Website appointment request (treatment, date, phone) | Should | Appointments / Public Web | ADR-04, ADR-10 | P06 | F3.1–F3.3, US3, V2, V3 |
| R4 | Privacy explanation beside every form + working privacy page | Must | Public Web | ADR-04 | P06 | F4.1, US4 |
| R5 | Mobile-friendly (360px/320px) & WCAG 2.2 AA accessible | Should | Public Web | ADR-04 | P06 | N1, N2, V20 |
| R6 | Personal staff accounts with roles (multi-role capable; no shared accounts) | Must | Access/activity | ADR-01, ADR-08 | P02 | F6.1–F6.4, N9, US20, **V16** |
| R7 | Register patient once; fast search by name/phone; duplicate warning | Must | Patients | ADR-01, ADR-05 | P03 | F7.1–F7.3, US7, V6 |
| R8 | Appointments per dentist & chair; refuse overlapping chair bookings | Must | Appointments | ADR-01, ADR-05 | P03 (proof P00) | F8.1–F8.4, N3, N4, US6, V5, V15 |
| R9 | Convert website request to appointment without retyping | Should | Appointments | ADR-04, ADR-10 | P06 | F9.1–F9.3, US5, V3 |
| R10 | Tooth chart for adult (assumed 11–48) and milk teeth | Must | Clinical | ADR-01 | P04 | F10.1–F10.2, US14, V7 |
| R11 | Visit diagnosis, treatment, notes; append-only corrections | Must | Clinical | ADR-01, ADR-05 | P04 | F11.1–F11.2, US13, V7, V8, **V16** |
| R12 | Multi-visit treatment plans with progress & total estimate | Should | Clinical / Catalogue | ADR-01 | P04 | F12.1–F12.2, US15, V9 |
| R13 | Attach digital X-ray images to patient & visit (private storage) | Could | Clinical | ADR-01, ADR-06 | P04 | F13.1, US19, V12 |
| R14 | Bills, part payments, exact balances, visible reversals, discount approval | Must | Billing | ADR-01, ADR-05 | P05 | F14.1–F14.5, US9, V13 |
| R15 | Append-only record of who opened or changed a patient record | Must | Access/activity | ADR-01, ADR-05 | P02 | F15.1, N9, US21, **V16** |
| R16 | Daily backup, quarterly restore drill, full app-independent export | Must | Operations / All | ADR-06, ADR-11 | P05 / P07 | F16.1, N7, N13, US23, **V18** |
| R17 | Offline operation (full day+, 7-day cache, outbox, conflict UI) | Must | Clinic PWA / All | ADR-03, ADR-09, ADR-10 | **P00 proof** → P03 | F17.1–F17.3, N5, N6, N8, N12, US8, **V18** |
| R18 | English first, Nepali later (externalized text) | Won't now (Nepali) | Cross-cutting | ADR-03, ADR-04 | Post-v1 | N10, V20 |
| R19 | Western dates first, Bikram Sambat display later (UTC + `Asia/Kathmandu`) | Won't now (BS) | Cross-cutting | ADR-05 | Post-v1 | N11 |
| R20 | Manual entry of old paper visits with original date & "From paper" mark | Should | Clinical | ADR-01 | P04 | F20.1, US22, V19 |
| R21 | Approved price ranges on website ("final price after examination") | Should | Catalogue / Public Web | ADR-04 | P06 | F21.1, US1, V9 |
| R22 | Record QR payments with reference & filterable daily list (no online processing) | Should | Billing | ADR-01 | P05 | F22.1, US10, V14 |
| R23 | Allergies, illnesses, medicines visible before treatment ("not asked" vs "none") | Must | Clinical | ADR-01 | P04 | F23.1–F23.2, US16, V6 |
| R29 | Website failed-request notice, keep answers, idempotent retry | High | Public Web / Appointments | ADR-04, ADR-10 | P06 | Slow-connection test (p. 133) |
| R30 | Dentist NMC registration number + link to Council search | High | Catalogue / Public Web | ADR-04 | P06 | Clinic facts checklist |
| R31 | Request a visit for someone else (child/parent) | High | Public Web / Appointments | ADR-04 | P06 | Usability task 5 |
| R32 | Public website first load ≤ 200 KB (empty browser) | High | Public Web | ADR-04 | P06 | Core Web Vitals / 1.6 Mbps check |
| R33 | Search basics (Google Business Profile, titles/meta, structured data, hreflang) | High | Public Web | ADR-04 | P06 | SEO / structured data check |
| R24–R28, R34 | **Out of v1 scope** (Lab orders, Plan agreement, Recall list, Owner summary, Arrival status, Private visit link) | Deferred | — | — | Post-interview / Later | Excluded unless formally approved |

---

## 3. Unresolved Requirements & Open Decisions

Per D18 (p. 47), legal review is handled by the owner and does **not** block P00/P01 gates, though legal/retention items remain tracked before live patient data enters. Per p. 111, checks **V5, V13, V16, and V18** require **two sources** (e.g., staff interview + observation) to close.

### 3.1 P01-Blocking Open Items

| ID | Topic | Open Question / Assumption to Validate | Impacted Area | Owner |
|---|---|---|---|---|
| **V16** | Role boundaries & shared devices (2 sources) | Validate draft role table (p. 103) and the 5 explicit clinic choices (p. 104): (1) May reception see allergies? *(proposed: No)*; (2) May assistant write clinical notes? *(proposed: No, only X-rays/lab)*; (3) May non-dentist owner read clinical notes? *(proposed: No)*; (4) May admin enter old paper visits? *(proposed: Not by default)*; (5) May reception give discounts? *(proposed: No, admin/owner)*. Also confirm border where reception sees treatment name (`"Root canal, visit 2 of 3"`) and tooth number on bills, and confirm shared-device lock/switch flow. | Access, Clinical, Billing, ADR-08, ADR-09 | Clinic Owner + Staff |
| **V18** | Connectivity, outages & devices (2 sources) | Measure real Kathmandu-to-EU RTT, packet loss, and bandwidth; confirm typical & worst-case outage duration (if outages regularly last hours with multi-PC live sharing, Option B vs. Option A must be re-evaluated); confirm exact clinic computer count, shared vs. personal devices, and Chrome/Edge versions. | Offline PWA, ADR-03, ADR-09 | Clinic Staff / Owner |
| **OP-01** | Named operational owner | Assign the named person responsible for VPS patching, monitoring, quarterly backup restores, and manual production releases (plus 2nd backup-key custodian per ADR-11). | ADR-06, ADR-11, ADR-12 | Project Owner |
| **OP-02** | EU provider capability & budget | Confirm monthly hosting budget and obtain written verification of the 5 managed PostgreSQL points (p. 140): (1) PostgreSQL 18, (2) `btree_gist` extension, (3) encryption at rest, (4) EU storage, (5) point-in-time recovery to a chosen minute; plus private S3-compatible image storage and 2nd EU immutable backup provider. | ADR-05, ADR-06, ADR-11 | Ops Owner |
| **SEC-01** | Offline key wrapping & residual risk acceptance | Validate ADR-09 design (`reception` + `clinical` encrypted partitions, per-user personal locks on each part's data key, server-held per-computer recovery key released only after full online sign-in, 7-day offline lock, lost-computer revocation) and record explicit owner acceptance of residual risks (browser eviction, disk loss, dismissed-user offline access, open-screen risk). | ADR-09, Threat T3/T5 | Architect + Owner |

### 3.2 Downstream Open Items (Do Not Block P01; Block P03–P07)

| ID | Topic | Key Open Checks | Blocks Phase |
|---|---|---|---|
| **WF-01** | Core clinic workflows | V5 (fixed visit lengths vs. queue, 2 sources), V7 (tooth numbering 11–48), V11 (lab work), V13 (billing/part payments, 2 sources), V1–V4, V6, V8–V10, V12, V14–V15, V17, V19–V20 | P03–P05 |
| **WEB-01** | Clinic website facts | Real treatments & approved price ranges (R21), dentist names/qualifications/NMC numbers/photos (R30), landmark/floor/lift, callback SLA, Google Business Profile owner (R33), domain/hosting control (D9) | P06 |
| **VOL-01** | Data & device volumes | Patient count, daily/busy-day visits, X-ray image sizes, concurrent chairs, active staff accounts, GitHub repo plan (release approval mechanics) | P03–P05 |
| **LEG-01** | Legal & retention settings | Retention periods per record type (configurable setting, nothing auto-deleted until set), Nepal Cloud Directive (L12), GDPR processor DPA & Nepal transfer safeguards (E4, E7) | P07 (before live data) |

---

## 4. Synthetic Offline Validation Plan (Second Offline Proof — ADR-09)

The first 11-check booking trial (22 Dec 2026) used one unpartitioned copy, one passphrase, no recovery key, Chrome only, and did not test Edge, full-week records, clinical notes/payments, persistent storage, or upgrades with queued entries. It is **not** sufficient for P00 acceptance.

### 4.1 Synthetic Dataset & Environment
- **Zero real patient data**, credentials, or production exports.
- **Dataset:** 200 synthetic patients (`Test Patient 001`–`200`), 3 active chairs, 5 draft role accounts, 7 full clinic days of appointments (~210 slots), synthetic clinical notes & allergies, catalogue items, and exact-decimal bills/payments in `NPR` (UTC instants + `Asia/Kathmandu` timezone).
- **Exclusions:** No historical X-ray images cached offline.
- **Browsers:** **Chrome and Edge** (`N12`), installed as PWA from the browser.
- **Network profiles:** Offline toggle, simulated/measured V18 Kathmandu-to-EU RTT & loss, and fault-injected post-commit HTTP response drop.

### 4.2 Validation Scenarios (`OFF-01`–`OFF-10`)

Covers all 7 open questions from p. 161 plus the P00 checklist in `docs/ROADMAP.md`:

| ID | Scenario | Synthetic Test Steps | Measurable Pass Criteria |
|---|---|---|---|
| **OFF-01** | Role-partition separation & autofill hygiene | Sync on shared browser as `dentist` (`reception` + `clinical` parts), then lock/switch to `reception`. Inspect IndexedDB, CacheStorage, and browser autofill files on disk. | Separate encrypted `reception` and `clinical` partitions; `reception` cannot decrypt or view clinical notes/allergies; **0** plaintext patient names or clinical fields in browser storage or autofill (verifying first-trial autofill fix). |
| **OFF-02** | Persistent browser storage (Chrome & Edge) | Install PWA in Chrome and Edge; request `navigator.storage.persist()`; inspect quota with 7-day dataset; simulate storage eviction/non-persistent state. | Persistence result recorded for both Chrome and Edge; non-persistent or evicted state surfaces explicit UI warning and clean re-sync prompt without silent data loss. |
| **OFF-03** | Shared-device handoff & lock | Receptionist A queues offline entries on shared PC, locks screen (manual + 10-min idle timeout per `N9`); Receptionist B unlocks the `reception` part with their personal key lock and syncs. | In-memory keys zeroized on lock; Receptionist B unlocks and transmits waiting entries cleanly; server audit records both offline author and authenticated transmitting session (p. 153). |
| **OFF-04** | Forgotten local secret & recovery key | Queue offline entries; simulate forgotten password; complete full online sign-in to retrieve server-held recovery key for that computer; also test lost-computer block. | Valid online re-auth releases recovery key and recovers queued entries without server corruption; blocked/lost computer receives **no** recovery key and **no** new data. |
| **OFF-05** | Browser & OS restart durability | Queue offline appointment, clinical note, and part payment (`pending` / "Waiting to send"); hard-close browser and reboot machine; reopen offline, then reconnect. | 100% of queued encrypted outbox entries survive restart intact, remain readable offline after unlock, and reconcile on reconnection. |
| **OFF-06** | Full 7-day dataset load & V18 latency | Hydrate full 7-day synthetic dataset (~200 patients, ~210 appointments, notes, bills) over V18 Kathmandu-to-EU link profile; open today's schedule & search offline. | Today's schedule opens in **≤ 2s** on clinic PC (`N4`); initial 7-day sync time, storage footprint, and Kathmandu-to-EU RTT recorded; 7-day offline expiry lock verified. |
| **OFF-07** | Offline notes & exact-decimal payments | Create offline clinical note and NPR 3,000 part payment on NPR 9,000 bill (temporary receipt); reconnect and sync. | UUID entity + immutable operation IDs preserved; explicit `pending` state shown; exact decimal balance (`NPR 6,000.00`) preserved; server assigns final unique bill number + `accepted` receipt. |
| **OFF-08** | Lose-response & retry idempotency | Submit queued booking and payment; fault-inject HTTP response drop *after* server DB commit; client retries same operation ID; also verify 2-day sent-entry replay after restore. | Server returns idempotency receipt; **0** duplicate bookings, payments, or bill numbers; client transitions cleanly to `accepted`. |
| **OFF-09** | Conflicting chair booking (2 disconnected PCs) | Disconnect PC-A and PC-B; both book Chair 1 at 14:00 (provisional); reconnect PC-A first, then PC-B. | PC-A commits (`accepted`); PC-B triggers PostgreSQL `btree_gist` exclusion constraint, receives explicit `conflict` state showing both bookings; **0** silent overwrites; reception manually resolves cleanly. |
| **OFF-10** | App/schema upgrade with queued outbox | Queue 3 offline outbox entries on PWA v1; deploy PWA v2 (service worker + local schema bump + 30-day API compatibility); reload offline, then reconnect. | All 3 queued encrypted entries survive upgrade without corruption or loss and reconcile against v2 server cleanly. |

### 4.3 Recorded Proof Evidence (`P00-R01`, Executed 22 Dec 2026)

Executed via isolated disposable **non-production** harness (`proofs/p00-offline-proof/`, `.NET 10` server + Web Crypto `PBKDF2-SHA256` / `AES-GCM-256` + IndexedDB + Service Worker) against **Google Chrome** and **Microsoft Edge** on Windows 11. **Result: `30 PASS, 8 PARTIAL, 0 FAIL (38 executed)`**; raw log in `proofs/p00-offline-proof/proof-results.json`.

> **Non-Production Prototype Disclaimers:**
> - Prototype cookie authentication (`p00_session`), hardcoded synthetic passwords, and in-memory recovery-key map are **non-production** (not ASP.NET Core Identity, MFA, or KMS).
> - **Mandatory P01+ Security Rule (Verified in `OFF-01`):** Every clinic `/api/*` endpoint must emit `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache` to prevent browser HTTP disk-cache plaintext leaks.

#### Core Scenarios (`OFF-01`–`OFF-10`) — Overstated Claims Corrected

| Scenario ID | Chrome Actual Outcome | Edge Actual Outcome | Honest Status | Corrected Claim / Outstanding Risk | Owner Sign-Off |
|---|---|---|---|---|---|
| **OFF-01** | `reception` clinical read=`part_not_unlocked`; raw IDB leaks=0; profile disk leaks=0 (with `no-store`) | Same: clinical read denied; raw IDB leaks=0; profile disk leaks=0 | **Pass** | Open-screen / OS-level malware on unlocked workstation remains | Accepted by owner (22 Dec 2026) |
| **OFF-02** | **`persist()` DENIED** (`already=false`, `requested=false`); usage=196.8 KB / 10.7 GB quota | **`persist()` DENIED** (`already=false`, `requested=false`); usage=200.4 KB / 10.7 GB quota | **Partial** *(Persistence Denied)* | **Persistent storage was denied** in headless non-installed mode. Interactive installed-PWA persistence on real clinic PCs is unproven; UI warning banner mandatory. | Accepted by owner (22 Dec 2026) |
| **OFF-03** | JS key references cleared on lock; colleague (`reception2`) unlocked & synced `reception1` outbox (`accepted`); audit `reception1 -> reception2` | Same: JS key refs cleared; colleague sync `accepted`; audit `reception1 -> reception2` | **Pass** *(with caveat)* | **Clearing JS key references (`unlockedDeks = {}`) is NOT guaranteed physical memory zeroization.** Offline author is self-reported until synced. | Accepted by owner (22 Dec 2026) |
| **OFF-04** | Wrong password rejected; online recovery unwrapped & re-wrapped new password; blocked/lost device returned HTTP 403 | Same: wrongPass rejected, recovery ok, blocked device HTTP 403 | **Pass** *(prototype)* | Prototype recovery store is in-memory without KMS; dismissed staff could unlock old copy on permanently offline PC (mitigated by OS disk encryption + locked room + 7-day lock). | Accepted by owner (22 Dec 2026) |
| **OFF-05** | Encrypted outbox survived hard browser kill (`SIGKILL`) & relaunch; synced `accepted` | Same: survived browser kill & relaunch; synced `accepted` | **Partial** *(Browser Restart Only)* | **Browser restart is NOT a full OS reboot.** OS-level reboot & disk-failure recovery remain untested. | Accepted by owner (22 Dec 2026) |
| **OFF-06** | Simulated link (180 ms RTT / 1.6 Mbps): sync=973 ms; offline read=5 ms (200 patients, 212 appts, 40 notes); 7-day lock enforced | Simulated link: sync=965 ms; offline read=6 ms (200 patients, 218 appts, 41 notes); 7-day lock enforced | **Partial** *(Simulated Link)* | **Simulated latency is NOT real Kathmandu-to-EU connectivity.** Real V18 network measurement from Kathmandu remains open. | Accepted by owner (22 Dec 2026) |
| **OFF-07** | Offline clinical note `accepted`; NPR 3,000 QR part payment on NPR 9,000 bill → server bill `JDC-2026-1001`, exact balance `NPR 6000` | Offline note `accepted`; server bill `JDC-2026-1004`, exact balance `NPR 6000` | **Pass** | Temporary receipt only until server assigns final bill number. | Accepted by owner (22 Dec 2026) |
| **OFF-08** | 1st attempt (post-commit HTTP drop) → `pending_retry`; 2nd retry → `accepted`, `idempotentReplay=true`, balance `NPR 6000` | Same: drop → `pending_retry`, retry → `accepted`, `idempotentReplay=true`, balance `NPR 6000` | **Pass** | None noted within 30-day idempotency retention. | Accepted by owner (22 Dec 2026) |
| **OFF-09** | In-memory conflict: PC-A `accepted`, PC-B HTTP 409 `conflict` (`Test Patient 004`); 0 silent overwrites | Same: PC-A `accepted`, PC-B HTTP 409 `conflict` (`Test Patient 004`) | **Partial** *(In-Memory Only)* | **In-memory appointment conflicts do NOT prove PostgreSQL 18 `EXCLUDE USING gist` (`btree_gist`) constraints.** Must be proven with real PostgreSQL 18 (Testcontainers) in P01/P03. | Accepted by owner (22 Dec 2026) |
| **OFF-10** | IndexedDB schema v1 → v2 while 3 ops queued; all 9 stored ops preserved; 3/3 v1 queued ops `accepted` by v2 server | Same: schema v2, preserved=9, 3/3 v1 queued ops `accepted` | **Pass** | Offline clients >30 days old must update before syncing. | Accepted by owner (22 Dec 2026) |

#### Added Negative & Lifecycle Tests (`NEG-01a`–`NEG-01d`, `NEG-02`–`NEG-06`)

| Test ID | Target | Chrome Actual Outcome | Edge Actual Outcome | Result |
|---|---|---|---|---|
| **NEG-01a** | Successful direct online switch (`dentist1` → `reception1`, no manual `lockScreen()`) | `loginAndSync()` auto-cleared prior keys; local clinical=`part_not_unlocked`; `PUT /api/v1/clinical/notes/*` → HTTP `403` | Same: auto-cleared; local denied; clinical API → HTTP `403` | **Pass** |
| **NEG-01b** | Failed online switch from authenticated `dentist1` (`JDC-SEC-003`) | `POST /api/v1/auth/login` invalidated prior `p00_session` cookie & returned `401`; local clinical=`part_not_unlocked`; `PUT /api/v1/clinical/notes/*` → `401`; `GET /api/v1/offline-copy` → `401` | Same: login `401`, local denied, clinical API `401`, offline-copy API `401` | **Pass** |
| **NEG-01c** | Direct offline role switch (`dentist1` → `reception1`, no manual `lockScreen()`) | `unlockOffline()` auto-cleared prior keys; opened `[reception]`; local clinical=`part_not_unlocked`; local reception=`ok` | Same: opened `[reception]`, local clinical denied, reception ok | **Pass** |
| **NEG-01d** | Failed offline unlock while `dentist1` was unlocked | Wrong offline password returned `invalid_secret_or_no_lock`; both `clinical` and `reception` partitions locked (`part_not_unlocked`) | Same: wrong password rejected; both partitions locked (`part_not_unlocked`) | **Pass** |
| **NEG-02** | Encrypted sync receipts in IndexedDB `outbox` | `plaintextReceiptLeaks=0` (no bill no., conflict name, or balance in raw IDB); `encryptedReceiptPresent=true` | Same: `plaintextReceiptLeaks=0`; `encryptedReceiptPresent=true` | **Pass** |
| **NEG-03** | Offline storage eviction detection | IndexedDB deleted offline → `evictedDetected=true`, explicit warning returned; online re-sync succeeded | Same: `evictedDetected=true`, warning returned; re-sync succeeded | **Pass** |
| **NEG-04** | Recovery key authorization negatives | Unauth GET → `401`; `reception1` GET `clinical` → `403`; `reception1` POST `clinical` → `403` | Same: unauth `401`, cross-role GET `403`, cross-role POST `403` | **Pass** |
| **NEG-05** | Operation-ID payload mismatch | 1st payment (`NPR 3000`) → `200 accepted`; tampered replay with same `operationId` (`NPR 5000`) → `409 operation_id_payload_mismatch` | Same: 1st `200`, tampered replay `409 operation_id_payload_mismatch` | **Pass** |
| **NEG-06** | Actual Service Worker v1 → v2 update activation | `swBefore=[p00-proof-cache-v1]` → `swAfter=[p00-proof-cache-v2]`, old v1 cache purged, `activated=true` | Same: v1 purged, v2 activated (`activated=true`) | **Pass** |

---

## 5. Measurable P00 Acceptance Criteria (Exit Gate to P01)

P00 passes **only** when all criteria below are evidenced:

- **AC-01 (ADR integrity):** All 12 ADRs preserved with 0 unresolved contradictions.
- **AC-02 (V16 sign-off):** Draft role-permission table (5 roles × functions) + 5 clinic choices + shared-device policy confirmed from 2 sources and signed off by clinic owner.
- **AC-03 (V18 measurements):** Kathmandu-to-EU RTT/loss/bandwidth, worst-case outage duration, and clinic device/browser list confirmed from 2 sources and verified compatible with Option A (7-day offline copy).
- **AC-04 (Offline proof execution):** 10/10 synthetic scenarios (`OFF-01`–`OFF-10`) executed on Chrome and Edge with recorded outcomes achieving:
  - 0 cross-role decryption leaks or plaintext/autofill leaks (`OFF-01`, `OFF-03`);
  - 0 silent overwrites on chair collision (`OFF-09`);
  - 0 duplicate server commits under lose-response retries (`OFF-08`);
  - 100% outbox durability across browser/OS restart and PWA upgrade (`OFF-05`, `OFF-10`);
  - Today's schedule load ≤ 2s offline (`OFF-06`); exact-decimal balances & server bill numbering (`OFF-07`).
- **AC-05 (Residual risk acceptance):** Browser eviction, physical disk loss (with OS disk encryption + locked room requirement), dismissed-staff offline access, and disconnected multi-PC divergence documented with explicit owner sign-off.
- **AC-06 (Operations & provider readiness):** Named operational owner + 2nd backup-key custodian assigned; written confirmation of the 5 managed PostgreSQL 18 points, private image storage, and 2nd EU immutable backup provider.
- **AC-07 (Blocker closure):** All P01 blockers (`V16`, `V18`, `OP-01`, `OP-02`, `SEC-01`) closed or formally deferred by owner.
- **AC-08 (Explicit approval):** Written owner approval of P00 recorded in `PROJECT_STATE.md` authorizing P01.

---

## 6. Named Dependencies

| Dependency | Responsible Party | Unblocks |
|---|---|---|
| V16 role table, 5 clinic choices & shared-device confirmation (2 sources) | Clinic Owner + Staff | AC-02, OFF-01/OFF-03 |
| V18 Kathmandu-to-EU network measurement, outage duration & device list (2 sources) | Clinic Staff / Owner | AC-03, OFF-06 |
| Operational owner & 2nd backup-key custodian assignment; EU provider written offer | Project / Ops Owner | AC-06, OP-01, OP-02 |
| ADR-09 key-wrapping & residual risk acceptance | Architect + Owner | AC-05, SEC-01 |
| Execution of disposable non-production offline proof (`OFF-01`–`OFF-10`) | Dev / Architect (upon owner go-ahead) | AC-04 |
| Clinic website facts & staff workflow interviews (`V1`–`V20`) | Clinic Owner + Staff | P03–P06 (downstream) |
