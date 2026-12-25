# JDC-AG-19 — Consolidated Owner & Specialist Decision Questionnaires

**Status:** Template for owner-led routing only. No external outreach performed; no specialist decisions inferred.  
**Baseline:** `develop` @ `de66f3a118e93bd61ef89ca541d46469cd04a295` (PR #9 merged; CI `51839242962` PASS); P03 formal acceptance remains **5/8**.

---

## Part A — Clinic Owner & Operations Questionnaire (`V16`, `V18`, `WEB-01`, `OFF-02`/`OFF-05`, `D08`/`B10`)

- **Reviewer Name / Role / Date:** `____________________________`

1. **`V16` (Two-Source Role Confirmation):** Confirm the exact operational permissions for each of the 5 clinic roles (`Receptionist`, `Dentist`, `Dental Assistant`, `Administrator`, `Owner`) across Patients, Appointments, Clinical Records, and Billing. Explicitly note any restricted/denied actions.
2. **`V18` (Connectivity & Shared-Device Field Data):** Record typical Kathmandu clinic internet outage duration/frequency, whether front-desk PCs are shared across shifts, and whether the default 24-hour offline unlock cap (configurable `[12h, 7d]`) fits clinic operations. Use the [V18 field evidence capture form](JDC-V18-FIELD-EVIDENCE-FORM.md) for the actual two-source connectivity, outage and device evidence before review.
3. **`OFF-02` & `OFF-05` (Clinic PC Field Checks):** Confirm which real clinic workstation(s) (Chrome & Edge) will run (a) installed-PWA `navigator.storage.persist()` verification (`OFF-02`) and (b) full OS reboot outbox durability verification (`OFF-05`).
4. **`WEB-01` (Public Website Content):** Provide verified clinic display name, phone, email, address/landmark, map link, weekly opening hours, callback policy, public treatment categories, and written consent for any photos.
5. **Phase Authorization Gates (`D08`, `B10`):** Confirm that no P04 or P05 application code begins until specialist questionnaires (Parts B–D) and prerequisite phase acceptances are formally closed.

---

## Part B — Qualified Dentist / Clinical Lead Questionnaire (`P04 D01–D06`, `V16`, `WEB-01`)

- **Reviewer Name / NMC Registration No. / Qualification / Date:** `____________________________`

1. **`D01` (Clinical Access & `V16`):** Should a dentist view only assigned patients or all clinic patients during coverage/handover? What exact read/write scope (if any) should Dental Assistants have on medical history, tooth charts, visit notes, and images? What minimal treatment summary (if any) may Reception see?
2. **`D02` (Medical History):** Confirm minimum required fields (allergies, systemic illnesses, current medications, pregnancy/bleeding flags), exact state vocabulary (`Unknown` / `Not Asked` / `None Reported` / `Present`), and who may record or update history.
3. **`D03` (Tooth Charting):** Confirm preferred numbering system (FDI two-digit vs. Universal) for adult and primary dentition, tooth surface codes, standard finding/procedure vocabulary, and how charting errors must be corrected (append-only correction event vs. strike-through).
4. **`D04` (Visit Notes & Paper Records):** Confirm draft-to-finalization rules (who finalizes, time window), immutable correction lineage (no deletion of finalized notes), and required provenance fields when transcribing historical paper records (original visit date, source, transcriber).
5. **`D05` (Clinical Imaging):** Confirm accepted X-ray/photo file formats (e.g., JPEG/PNG/DICOM), max file size, diagnostic resolution requirements, and retention period.
6. **`D06` (Clinical Offline Scope):** Confirm whether offline clinical writes should be restricted strictly to current visit-note drafts (excluding historical image downloads and cross-patient browsing).
7. **`WEB-01` (Clinical Public Copy):** Review and sign off public treatment descriptions, indicative NPR ranges (if shown), non-medical-advice disclaimer, and dentist NMC profile text.

---

## Part C — Qualified Nepal Accountant & Privacy/Legal Adviser Questionnaire (`P05 B01–B07`, `WEB-01`)

- **Reviewer Name / Qualification / Date:** `____________________________`

1. **`B01` (NPR Scale, Tax & Invoice Wording):** Confirm exact NPR decimal scale/rounding rules, whether VAT/health-service tax fields apply, mandatory invoice/receipt headings, and discount display rules under applicable Nepal accounting standards.
2. **`B02` (Invoice Numbering & Cancellations):** Confirm sequential numbering scope (fiscal year reset vs. continuous), server-only final number assignment, handling of cancelled/voided invoices (never reused), and issue-date rules.
3. **`B03` (Billing Roles & Overpayments):** Confirm which roles may issue bills, record payments, issue credits/refunds, or view financial reports, and how overpayments/partial payments must be represented.
4. **`B04` (Payment Methods & Manual QR):** Confirm permitted payment methods (cash, bank transfer, manual Fonepay/eSewa/Khalti QR reference entry) and duplicate-reference handling (no automated gateway integration in v1).
5. **`B05` (Discounts & Reversals):** Confirm maker-checker approval thresholds for discounts and reversals, mandatory reason codes, and immutable original-record retention.
6. **`B06` (Offline Billing Boundaries):** Confirm whether temporary offline receipts are permitted during outages and required wording/reconciliation rules before final server numbering.
7. **`B07` & `WEB-01` (Exports & Privacy Notice):** Confirm full-export scope/retention, fresh-MFA owner delivery requirements, clinical/financial data separation, and exact wording for the public website privacy notice (`Privacy.cshtml`).

---

## Part D — Qualified Cryptographic & Security/Ops Reviewer Questionnaire (`E06`, `OP-02`, `B08–B09`, `D06`)

- **Reviewer Name / Qualification / Date:** `____________________________`

1. **`E06` (`a31a202` / `73640a0` Specialist Intake — `WP06-AT-04`, full `WP06-AT-12`):** Review the E06 Rev 3 controlled offline recovery design. Confirm whether key-wrapping, step-up authorization, candidate reservation, auditability, and fail-closed boundaries are cryptographically sound, or list mandatory changes. *(Note: design sign-off does not authorize implementation or close E06; separate owner implementation authorization, actual synthetic implementation & technical verification of `WP06-AT-04` and full `WP06-AT-12`, and separate formal P03 8/8 acceptance remain mandatory.)*
2. **`OP-02` (EU Hosting, PG18 & Backup Provider):** Verify written provider guarantees for PostgreSQL 18 hosting, KMS/key-wrapping, and a second independent immutable EU backup provider.
3. **`B08` (Backup/Restore Targets):** Confirm target RPO/RTO, encrypted backup verification cadence, and restore-drill acceptance criteria.
4. **`B09` & `D06` (Architecture Boundaries):** Confirm cross-module contract boundaries between P03, P04 Clinical, and P05 Billing, and offline threat-model alignment for P04 WP08 / P05 WP06.
