# JDC-FASTTRACK-002-R01 - isolated synthetic reconciliation

Owner authorization: 28 December 2026. Batches R0-R4, no merge, deployment, actual clinic connection, normal clinic activation, E06 recovery activation, production credentials or real data. P03 formal acceptance remains 5/8; no P04/P05 application implementation.

## R0/R1 - exact baseline and allowlist

- Accepted develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54` and FASTTRACK-001 Batch 2 `db7f0203e7972a61215bdc05cd5fd6219aae3587` reconfirmed identical to their named branch heads. Batch 2 is 19 commits ahead and zero behind develop. Prior integrated P03 `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` remains divergent conditional evidence, not a source promotion.
- Source allowlist is the 98 non-workflow paths in the exact develop-to-Batch-2 comparison, with individually pinned original blob identities and only the explicit R01 replacements/additions below. No accepted modules/contracts, database migrations, normal shell, Access/Infrastructure composition, API Program, or accepted CI/CD paths are replaced by historical P03. Keep the nine earlier branch-specific workflow files on their own historical branches rather than introducing dormant workflows. Add one R01-only proof workflow using the previous immutable action pins; accepted CI is unchanged.
- Prior exact preparation plan `a3b21de2cc5498507e45a345524c0dc735a6949e` is retained as a document. The single-parent candidate is based on accepted develop. This is bounded source reconciliation, not a history merge or new acceptance.

## R2/R3 - functionality and regression

- `JdcV17ReschedulePreview.cs`, `JdcV17RescheduleDraft.razor`, `.razor.css`: nearby rescheduling alternatives use the shared bounded synthetic chair-overlap calculation, exclude the original appointment from conflict checks and the unchanged original slot from suggestions, cap at six, require explicit review after choosing, clear stale choices on snapshot or scope changes and restore focus. These are local proposals only; no booking, write, or availability guarantee. When exclusion removes an already-capped candidate, fewer than six alternatives may appear.
- `proofs/JdcV15/fixture_server.py` and `test_fixture_server.py`: align fixed fictional-name lookup with accepted case-insensitive exact-name, whitespace and NFC behavior; reject invalid input without expanding search scope. Browser proof submits a single mixed-case/multiple-space query instead of the prior canonical query and retains the exact 16 GET request budget. No actual clinic or API endpoint changes.
- `JdcV15AcceptedApiReadTests.cs`: disposable PG18/TestServer read DTOs feed scoped clinical/mobile review eligibility and local lifecycle review, asserting original appointment DTOs remain unchanged. No normal clinic PWA integration claimed.
- `JdcFasttrackR01RescheduleTests.cs`: seven focused regression scenarios (eligibility, original-slot exclusion, conflict, stale snapshot, selection, scope change, explicit review).
- `proofs/JdcFasttrackP03/verify-browser.mjs`: additional actual browser assertions for advisory alternatives, 320px touch layout, focus, explicit review and stale proposal invalidation. The existing public synthetic receipt and deny-by-default behavior, request/no-cache and existing access checks remain required.

## R4 - verification boundary

Independent source review passed for the bounded local changes; five fixture tests and JavaScript syntax verification passed. Full exact-candidate quality and browser proof are mandatory before claiming verified reconciliation. Prior Batch 2 evidence (725 .NET tests, 185 Chromium checks, 5/5 CI jobs) is historical only. New candidate evidence, actual hosted PG18 and WASM/Chromium results must be recorded separately; normal integrated clinic two-tab E2E and JavaScript quality gates for formal P03 acceptance remain held. No release artifact or deployment authorized.

## P04/P05 owner decision preparation (parallel)

Use the existing `JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md` and `P04-D01-V16-SPECIALIST-EVIDENCE-FORM.md`. Obtain separate written, decision-specific evidence with gate ID, exact plan revision, reviewer qualification, date, non-identifying evidence reference, explicit permitted/denied/conditional answer and limitations. Do not prefill disputed policy. D01-D06 (clinical access, history T07-12/T78, chart T13-18, visit T19-24/T30-35, imaging T36-41, offline T42-54/T73-77) require dentist/operations/architecture where applicable; D07 retained closed, D08 distinct owner authority. B01-B05 (money/invoicing/payments/adjustments T02-31/T41-44) require Nepal accountant and operations; B06 offline T32-40 remains dependent on E06 and field evidence; B07 export T45-48, B08 restore T49-52 and B09 accepted contracts T01/T04/T05 need independent advisers. B10 held until prior decisions and P03/P04 acceptance. No clinical or accounting policy invented.

All gates in FASTTRACK-002 preparation remain in effect, including qualified independent E06 review of exact Rev 3, separate owner recovery authority and actual WP06-AT-04/full AT-12, V16/V18, OFF-02/05, OP-02, manual auditory access, P06 WP08/R9, WEB-01 and real media/TLS, production key handling/restore and breached-password review. No formal phase acceptance, release authority, merge or deployment.
