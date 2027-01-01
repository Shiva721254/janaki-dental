# JDC-NEPAL-MVP-002 — construction readiness and isolated regression proof

29 December 2026. Owner requested continued construction; the standing authorization is bounded synthetic work only, preserving all outstanding gates. No live integrations, merge or deployment. This is a test-only companion candidate, not an expansion of functional scope.

## Verified parent and evidence

Accepted develop: `e9f6483fefd9e0b4e95b987b4e522005c0352e54` (unchanged). Parent: `45a0eea94bbc111ec45016dd6d2830c095fb5633`. Exact parent hosted quality run [52500700920](https://github.com/Shiva721254/janaki-dental/actions/runs/52500700920) succeeded: 14 architecture, 30 analyzer, 154 unit, 597 integration tests, 795/795 in total. Coverage: Access 96.32%, Patients 95.33%, Catalogue 88.61%, Appointments 97.54%. Compose PG18 and disposable runtime smoke passed. Four quality jobs succeeded. Exact parent [browser run 52500700947](https://github.com/Shiva721254/janaki-dental/actions/runs/52500700947) succeeded: 204/204 actual compiled WASM Chromium checks, exactly 16 allowed fixture GETs, no external/write requests or browser runtime errors. Five jobs total. Parent evidence does not transfer to a descendant. Local targeted test execution lost connectivity and is not counted.

## Construction scope disposition

Independent workstream review found no substantive further unblocked application feature: scoped patient registry and appointment handoff, appointment lifecycle/reschedule advisory review, mobile agenda/navigation, catalogue, administration and fictional public requests are substantively implemented in the bounded synthetic slice. Do not invent minor iterations as phase completion. Current amendment targets the remaining useful compiled-browser regression proof: malformed duplicate normalized clinic-number response with HTTP 200 must result in the same unavailable/cleared UI and explicit recovery as the existing 503 test. Original 503 proof remains distinct; per-run fixture request budget unchanged. Malformed appointment DTOs remain covered by the exact parent automated integration cases; additional stateful appointment fixture fault injection is not required in this batch.

## P04/P05 source dependency reconciliation

Compare original planning reference `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`, accepted develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54`, candidate `45a0eea94bbc111ec45016dd6d2830c095fb5633` by exact Git tree blob SHA. These are source identity observations, not acceptance or professional sign-off.

| Path | Original planning blob | Accepted develop blob | Verified candidate blob |
|---|---|---|---|
| `src/Janaki.Contracts/P03ModuleContracts.cs` | `c8f0ed7da94cbc9b91511fe9595895f5cf69ab13` | `c8f0ed7da94cbc9b91511fe9595895f5cf69ab13` | `c8f0ed7da94cbc9b91511fe9595895f5cf69ab13` |
| `src/Janaki.Contracts/PatientManagementContracts.cs` | `3af8b3bb341ac8fc7dd234fa0160a3b94541cf42` | `3af8b3bb341ac8fc7dd234fa0160a3b94541cf42` | `3af8b3bb341ac8fc7dd234fa0160a3b94541cf42` |
| `src/Janaki.Contracts/AppointmentContracts.cs` | `ac58d7e1eb24e3d2b55ca9535cbfb9785d246bab` | `ac58d7e1eb24e3d2b55ca9535cbfb9785d246bab` | `ac58d7e1eb24e3d2b55ca9535cbfb9785d246bab` |
| `src/Janaki.Contracts/AccessContracts.cs` | `4a745616c9cb1dc678defbdc6c7a81f4f80be5b2` | `4a745616c9cb1dc678defbdc6c7a81f4f80be5b2` | `4a745616c9cb1dc678defbdc6c7a81f4f80be5b2` |
| `src/Janaki.Contracts/ClinicTransactionContracts.cs` | `de61c33a1697a1447b4c6fc939250d79d34cdccf` | `de61c33a1697a1447b4c6fc939250d79d34cdccf` | `de61c33a1697a1447b4c6fc939250d79d34cdccf` |
| `src/Janaki.Contracts/PlatformContracts.cs` | `fcf7e19dca88feba78c89cd6b8979383be3892ad` | `fcf7e19dca88feba78c89cd6b8979383be3892ad` | `fcf7e19dca88feba78c89cd6b8979383be3892ad` |
| `src/Janaki.Contracts/OfflineCopyContracts.cs` | `0630e365d1b72a54383d2f810318327e24d61f7f` | `0630e365d1b72a54383d2f810318327e24d61f7f` | `0630e365d1b72a54383d2f810318327e24d61f7f` |
| `src/Janaki.Contracts/SyncMutationContracts.cs` | `9592f8978816f034aaa4c4ddf3b819ae21bd8148` | `9592f8978816f034aaa4c4ddf3b819ae21bd8148` | `9592f8978816f034aaa4c4ddf3b819ae21bd8148` |
| `src/Janaki.Contracts/SyncFingerprintContracts.cs` | `d1df4414fa2eae2cc50b74e43325a27edfacf93f` | `d1df4414fa2eae2cc50b74e43325a27edfacf93f` | `d1df4414fa2eae2cc50b74e43325a27edfacf93f` |
| `src/Janaki.Contracts/SyncOperationLogContracts.cs` | `95d8c21df8ae98edb64cb1adb79d8c8367bfd0c6` | `95d8c21df8ae98edb64cb1adb79d8c8367bfd0c6` | `95d8c21df8ae98edb64cb1adb79d8c8367bfd0c6` |
| `src/Janaki.Contracts/SyncReceiptContracts.cs` | `7e10828e3c96d59ca422058b00752e5e0b3f6ce0` | `7e10828e3c96d59ca422058b00752e5e0b3f6ce0` | `7e10828e3c96d59ca422058b00752e5e0b3f6ce0` |
| `src/Janaki.Modules.Clinical/Janaki.Modules.Clinical.csproj` | `d96cdd26f80d819bf8b0903ca96d1740c23ff283` | `d96cdd26f80d819bf8b0903ca96d1740c23ff283` | `d96cdd26f80d819bf8b0903ca96d1740c23ff283` |
| `src/Janaki.Modules.Billing/Janaki.Modules.Billing.csproj` | `d96cdd26f80d819bf8b0903ca96d1740c23ff283` | `d96cdd26f80d819bf8b0903ca96d1740c23ff283` | `d96cdd26f80d819bf8b0903ca96d1740c23ff283` |
| `deploy/check-coverage-gate.py` | `603e86d0abf089e12800547dd1e65fd2d985b4db` | `603e86d0abf089e12800547dd1e65fd2d985b4db` | `603e86d0abf089e12800547dd1e65fd2d985b4db` |
| `.github/workflows/ci.yml` | `54c81d26fb6deb2e2277285b06e8c34af76c64d9` | `c2c6ea9e399494ba5d38fae118f18dab7517795f` | `c2c6ea9e399494ba5d38fae118f18dab7517795f` |

Fourteen contract/project/coverage-policy files are byte-identical. The common CI workflow changed between original planning and accepted partial-scope baseline. Original planning CI explicitly included JS method/offline gate, migration parity and WP08 actual HTTPS/PG18/WASM acceptance; those explicit steps are absent from accepted develop/candidate CI. Current synthetic browser proof is not equivalent to actual WP08 verification. Keep this as an open reconciliation/acceptance dependency; do not transplant or activate held tests without separate reviewed authorization.

## Next construction entry requirements (parallel)

| Entry | Necessary evidence / owner decision | Current disposition |
|---|---|---|
| P03 | Independent qualified E06 specialist exact Rev3 `a31a20224db0229907d82c40a75679c5a16122d6` row-level verdict; separate owner recovery authority; actual WP06-AT04/full AT12 and accepted WP06–08 | Formal 5/8; held work not activated |
| P04 | Dentist confirms/amends D01–D06, clinic/operations V16 roles, architecture/security concurrence where required; D07 unchanged; exact accepted P03; separate D08 authorization | Research-prefilled forms are unsigned proposals. No clinical contract, migration, code or test execution |
| P05 | Qualified Nepal accountant confirms/amends B01–B05 (actual PAN/VAT, catalogue classification, fiscal rules, rounding, numbering, payment role and adjustment limits); B06–B09 technical/privacy/operational source review; exact accepted P03/P04 and separate B10 authorization | Research-prefilled forms unsigned. No billing code, migrations, tests, official invoice, provider or payment activation |
| V16/V18 | Two independent actual clinic sources for role permissions; authorized clinic measurements and workstation evidence | Open; national sources are not site evidence |
| P06/P07 | Existing WP08/R9, WEB-01/media/TLS and explicit pilot/release authorization | Held |

Private completed forms and signed evidence remain private. All prior gates preserved, including OFF-02/05, OP-02, manual auditory/device verification, production key handling/restore and breached-password review. EU synthetic hosting only; production eligibility unresolved. No real data, real clinic/provider connection, clinical or recovery activation, merges/deployments. No claim of whole-project completion.
