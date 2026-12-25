# JDC-AG-20 — Reproducible Manual Accessibility Evidence Forms

> **STATUS: TEMPLATE ONLY — NOT EXECUTED.**  
> No manual auditory screen-reader test has been executed yet. Do not mark `P06-AT02` or WCAG 2.2 AA fully passed until Forms A–C below are completed with real observations by a human reviewer.

- **Target Application:** `Janaki.Public.Web` (synthetic preview)
- **Baseline Reference:** `develop` @ `1fd998ac9f452a8f62bf4dec885b36a3c4606958` (CI `51834317295` PASS)
- **Local Startup Command (synthetic only, no real data):**
  ```powershell
  dotnet run --project src/Janaki.Public.Web/Janaki.Public.Web.csproj -c Release --no-launch-profile --urls http://127.0.0.1:5299
  ```

---

## Form A — Desktop Auditory Screen-Reader Verification (Windows Narrator / NVDA)

- **Reviewer:** `____________________` | **Date:** `____________` | **Commit SHA:** `____________________`
- **OS Version:** `____________________` | **Browser + Version:** `____________________`
- **Screen Reader + Version:** `[ ] Windows Narrator (Win+Ctrl+Enter)` / `[ ] NVDA` — Version: `____________`

| Route | Landmarks Announced (`banner`, `nav`, `main`, `aside`, `footer`) | Skip Link Focuses `<main>` | Headings Logical (`H1` -> `H2`) | Controls / Links Spoken Clearly | Result (`PASS`/`FAIL`/`NOT RUN`) | Observed Notes |
|---|---|---|---|---|---|---|
| `/` | `[ ]` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |
| `/Treatments` | `[ ]` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |
| `/Team` | `[ ]` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |
| `/Contact` | `[ ]` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |
| `/Request` | `[ ]` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |
| `/Privacy` | `[ ]` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |

### Form A.1 — `/Request` Form-Specific Auditory Checks
| Check | Expected Spoken Behavior | Result (`PASS`/`FAIL`/`NOT RUN`) | Observed Notes |
|---|---|---|---|
| Label association | Every `<select>` and `<input type="date">` announces its visible label and current value | `NOT RUN` | |
| Date input Tab stops | Spinbuttons (month/day/year) and calendar picker button announce cleanly and allow keyboard entry | `NOT RUN` | |
| Empty/invalid submit | Error summary/message is announced and keyboard-reachable without focus loss | `NOT RUN` | |
| Synthetic valid submit | Status confirmation message is announced clearly | `NOT RUN` | |
| Footer `Privacy` link | Announced as link, visible focus ring, `44×44` px target reachable via Tab | `NOT RUN` | |

---

## Form B — Mobile Auditory Screen-Reader Verification (TalkBack / VoiceOver)

- **Reviewer:** `____________________` | **Date:** `____________` | **Commit SHA:** `____________________`
- **Device & OS:** `____________________` | **Browser:** `____________________`
- **Screen Reader:** `[ ] Android TalkBack` / `[ ] iOS VoiceOver`

| Route | Swipe Order Logical | Touch Target Size Comfortable (incl. Footer `Privacy`) | Form Controls Usable (on `/Request`) | Result (`PASS`/`FAIL`/`NOT RUN`) | Observed Notes |
|---|---|---|---|---|---|
| `/` | `[ ]` | `[ ]` | `N/A` | `NOT RUN` | |
| `/Treatments` | `[ ]` | `[ ]` | `N/A` | `NOT RUN` | |
| `/Team` | `[ ]` | `[ ]` | `N/A` | `NOT RUN` | |
| `/Contact` | `[ ]` | `[ ]` | `N/A` | `NOT RUN` | |
| `/Request` | `[ ]` | `[ ]` | `[ ]` | `NOT RUN` | |
| `/Privacy` | `[ ]` | `[ ]` | `N/A` | `NOT RUN` | |

---

## Form C — Defects, Limitations & Reviewer Sign-Off

| Defect ID | Route | Severity (`Blocker`/`Major`/`Minor`) | Description | Remediation Owner |
|---|---|---|---|---|
| *(none recorded — tests not yet executed)* | | | | |

- **Overall Manual AT Gate Disposition:** `[ ] OPEN (NOT EXECUTED)` / `[ ] CLOSED — PASS` / `[ ] FAILED — REMEDIATION REQUIRED`
- **Reviewer Signature / Date:** `________________________________________`
