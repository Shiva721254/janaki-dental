# P04 D01 / V16 — clinical access decision evidence form

**Status: OPEN / NOT EXECUTED — blank decision capture, not a permission specification.** Scope: documentation-only specialist review preparation for P04 D01 (clinical permissions and assignment) and its clinical contribution to V16. No clinical implementation, review outreach, actual records, execution, or acceptance is authorized. No new clinical requirements or permissions are proposed.

## Source and use

- [P04 preparation plan, exact review-branch revision 474f39bf](https://github.com/Shiva721254/janaki-dental/blob/474f39bf03c69ca4330aa4f45cdb8cec62170e2a/docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md), §§5, 11, 13 (D01), 15 and 16. The plan is on a separate review branch, not incorporated by this document. It already enumerates the questions; this form captures concrete answers to its requested role/capability/record-condition matrix for later verification.
- [P00 architecture validation](P00-ARCHITECTURE-VALIDATION.md), V16 and AC-02: two-source role and shared-device confirmation, clinic owner sign-off.
- [Owner and specialist decision questionnaires](JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md), Parts A and B; [post-integration readiness pack](JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md), §3.1–3.2.

The owner-reported November 26 general discussion described in P04 plan §15 is not specific evidence for the current plan; do not prefill any result from it. D01 remains open; this form cannot close the complete cross-module V16 gate, D06, E06, P03, D08, or clinical acceptance. D07 remains unchanged (billing P05; prescriptions excluded). P04 code remains held. The reviewer must use the exact current plan revision, and the architect must later reconcile the approved decisions against the exact formally accepted P03 baseline.

## 1. Review context and source provenance

Use fictional record labels only, not actual clinic records or images. Record non-identifying role/qualification, date, and source reference. Keep any confidential supporting information in the separately approved review channel; never put it in this repository.

| Item | Evidence (blank until confirmed) |
|---|---|
| Exact plan SHA and version reviewed | |
| Source 1 — qualified dentist / clinical lead function, qualification, date, evidence reference | |
| Source 2 — clinic operations confirmation or other independent clinic observation, function, date, evidence reference | |
| Owner review / decision date and evidence reference | |
| Independent architect/security reconciliation reference and date | |
| Shared-device policy confirmation reference; discrepancies between sources | |
| Unresolved conditions / owner-routed follow-up | |

If the sources disagree, leave the affected decision unresolved rather than selecting a convenient answer. The V16 owner/clinic sign-off is not inferred from a filled table alone.

## 2. Capability decisions — record one decision per cell

Codes: **A** = explicitly allowed for the stated record conditions; **D** = denied; **U** = undecided/unreviewed. A blank is unreviewed, never allowed. For every A, record the exact permitted record scope, assignment relation, and qualifying conditions in §3; unrestricted permission must not be inferred. For a conditional policy, give its evidence reference and mark unreviewed conditions U. The plan's proposed conservative defaults remain unchanged; this is a reviewer response form, not a change to the existing permission matrix.

| Capability from P04 §13 D01 | Dentist | Dental Assistant | Receptionist | Administrator | Owner |
|---|---|---|---|---|---|
| Read medical history | | | | | |
| Read chart, visits and plan detail | | | | | |
| Create/edit visit note draft | | | | | |
| Finalize visit/note | | | | | |
| Append correction | | | | | |
| Record/update medical history | | | | | |
| Record historical paper entry | | | | | |
| Read clinical image | | | | | |
| Attach image (including metadata) | | | | | |
| Receive clinical offline partition | | | | | |
| Write permitted offline note draft | | | | | |
| Receive minimum plan summary | | | | | |
| Read permitted activity metadata (not clinical details) | | | | | |

Do not treat permitted read access as write, finalization, correction, imaging, or offline authority. A clinical permission is not itself assignment evidence; booking access is not clinical access. Do not grant roles or expand offline scope through this worksheet.

## 3. Record-condition decision entries

Add one row for each applicable capability in §2 and each role/condition combination; record A, D or U explicitly and link to source evidence. No number of completed examples substitutes for the complete agreed policy. The examples below are just condition labels from the existing P04 plan, not expected outcomes; repeat the blank row as needed.

| Condition ID / fictional record situation | Capability / role | A / D / U | Exact permitted condition or denial reason | Source reference / open issue |
|---|---|---|---|---|
| C1 — current authorized assignment | | | | |
| C2 — record unassigned to acting dentist | | | | |
| C3 — prior visit after assignment ends / historical access | | | | |
| C4 — patient reassigned from one dentist to another | | | | |
| C5 — unassigned emergency / exceptional access question; no assumed override | | | | |
| C6 — assistant scope on specifically assigned patient | | | | |
| C7 — actor with multiple roles; no implicit privilege union | | | | |
| C8 — shared device after lock or user switch; no previous actor's clinical state | | | | |
| C9 — revoked or blocked account/device; specify independently reviewed boundary | | | | |
| C10 — inactive/historical patient and booking-specific lookup distinction | | | | |

Document what establishes assignment, when it begins/ends, who may review historical records, and any requested changes requiring separate architecture/scope approval. Preserve existing fail-closed boundaries. Any exception that would weaken an accepted constraint must remain U pending review; do not implement it.

## 4. Purpose-bound summary and audit evidence

| Decision | Reviewer response / permitted purpose and precise fields | Denied fields / unresolved questions | Source reference |
|---|---|---|---|
| Reception-facing treatment-plan summary, if approved | | | |
| Administrator activity metadata, if approved by existing audit policy | | | |
| Owner activity metadata, if approved by existing audit policy | | | |
| Shared-device lock/switch experience and multi-role policy | | | |

Keep diagnosis, clinical notes and medical history out of reception datasets; activity metadata is not clinical content. Do not claim a clinical requirement, implicit exception, or access right from an unanswered field. The billing manifestation of V16, including discount/financial choices, remains out of scope and elsewhere under its canonical gates.

## 5. Handoff to existing planned acceptance tests (not executed)

For each signed-off role/capability/record-condition decision, the future authorized implementation and QA review must preserve the evidence reference, expected allowed/denied result, exact accepted source SHA, and independently observed outcome. The existing P04 test catalogue remains the source of truth; these links identify where this worksheet supplies expected-result inputs, not new tests or renamed IDs.

| Existing planned P04 tests | Evidence supplied by this form |
|---|---|
| T11, T39 | History/image role and record conditions; current permission on retrieval |
| T28, T56 | Exact purpose-bound summary and absent clinical detail outside Clinical |
| T42, T43, T47 | Clinical offline eligibility, reception exclusion and shared-device switch policy; D06 remains separate |
| T55, T57, T59 | Complete parameterized role / route / record conditions; no previous actor's state |
| T70, T71 | Booking lookup/general permissions alone are insufficient; approved assignment, patient and visit relationship controls |

**Disposition:** [ ] complete evidence for independent review [ ] conditional / outstanding evidence [ ] changes needed [ ] not reviewed.

Unresolved decisions / source disagreement: ____________________

Next action / responsible qualified function: ____________________

Formal gate decision reference (only if issued separately under canonical governance): ____________________

Nothing in this blank document grants permission, records a specialist acceptance, replaces the existing P04 plan, or authorizes D08. All D01/D06/V16, P03/E06, P04/P05, field, privacy, release and production obligations remain governed by their canonical decisions. The document may be completed only with owner-routed qualified evidence and no real patient information.
