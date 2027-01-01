using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/clinical")]
public sealed class ClinicalController(IClinicalManagementPort clinical) : ControllerBase
{
    [HttpGet("patients/{patientId:guid}/history")]
    [Authorize(Policy = ClinicPermissions.ClinicalRead)]
    public Task<IActionResult> ListHistoryAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await clinical.ListMedicalHistoryAsync(ActorId(), patientId, ct)));

    [HttpPost("history")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RecordHistoryAsync([FromBody] RecordMedicalHistoryRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await clinical.RecordMedicalHistoryAsync(ActorId(), request, ct),
            d => $"/api/v1/clinical/patients/{d.PatientId}/history"));

    [HttpGet("patients/{patientId:guid}/chart")]
    [Authorize(Policy = ClinicPermissions.ClinicalRead)]
    public Task<IActionResult> ListChartAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await clinical.ListDentalChartAsync(ActorId(), patientId, ct)));

    [HttpPost("chart")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RecordChartAsync([FromBody] RecordDentalChartEntryRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await clinical.RecordDentalChartEntryAsync(ActorId(), request, ct),
            d => $"/api/v1/clinical/patients/{d.PatientId}/chart"));

    [HttpGet("patients/{patientId:guid}/visits")]
    [Authorize(Policy = ClinicPermissions.ClinicalRead)]
    public Task<IActionResult> ListVisitsAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await clinical.ListVisitsAsync(ActorId(), patientId, ct)));

    [HttpPost("visits")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreateVisitAsync([FromBody] CreateClinicalVisitRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await clinical.CreateVisitAsync(ActorId(), request, ct),
            d => $"/api/v1/clinical/patients/{d.PatientId}/visits"));

    [HttpPut("visits/{visitId:guid}")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateVisitDraftAsync(Guid visitId, [FromBody] UpdateClinicalVisitDraftRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await clinical.UpdateVisitDraftAsync(ActorId(), visitId, request, ct)));

    [HttpPost("visits/{visitId:guid}/finalize")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> FinalizeVisitAsync(Guid visitId, [FromBody] FinalizeClinicalVisitRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await clinical.FinalizeVisitAsync(ActorId(), visitId, request, ct)));

    [HttpPost("visits/{visitId:guid}/amendments")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AppendAmendmentAsync(Guid visitId, [FromBody] AppendVisitAmendmentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await clinical.AppendVisitAmendmentAsync(ActorId(), visitId, request, ct),
            d => $"/api/v1/clinical/patients/{d.PatientId}/visits"));

    [HttpGet("patients/{patientId:guid}/plans")]
    [Authorize(Policy = ClinicPermissions.ClinicalRead)]
    public Task<IActionResult> ListPlansAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await clinical.ListTreatmentPlansAsync(ActorId(), patientId, ct)));

    [HttpPost("plans")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreatePlanAsync([FromBody] CreateTreatmentPlanRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await clinical.CreateTreatmentPlanAsync(ActorId(), request, ct),
            d => $"/api/v1/clinical/patients/{d.PatientId}/plans"));

    [HttpPut("plans/{planId:guid}/steps/{stepId:guid}")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> UpdatePlanStepAsync(Guid planId, Guid stepId, [FromBody] UpdateTreatmentPlanStepRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await clinical.UpdateTreatmentPlanStepAsync(ActorId(), planId, stepId, request, ct)));

    [HttpGet("patients/{patientId:guid}/images")]
    [Authorize(Policy = ClinicPermissions.ClinicalRead)]
    public Task<IActionResult> ListImagesAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await clinical.ListImagesAsync(ActorId(), patientId, ct)));

    [HttpPost("images")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RegisterImageAsync([FromBody] RegisterClinicalImageRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(
            await clinical.RegisterImageAsync(ActorId(), request, ct),
            d => $"/api/v1/clinical/patients/{d.PatientId}/images"));

    [HttpPut("images/{imageId:guid}/link")]
    [Authorize(Policy = ClinicPermissions.ClinicalWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CorrectImageLinkAsync(Guid imageId, [FromBody] CorrectClinicalImageLinkRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await clinical.CorrectImageLinkAsync(ActorId(), imageId, request, ct)));

    private async Task<IActionResult> HandleAsync(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = "clinical_access_denied", detail = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = "invalid_clinical_request", detail = ex.Message }); }
    }

    private ObjectResult MapMutation<T>(ClinicalMutationResult<T> result, Func<T, string>? createdLocation = null) =>
        result.Outcome switch
        {
            "accepted" when createdLocation is not null && result.Data is not null => Created(createdLocation(result.Data), result.Data),
            "accepted" or "replayed" => Ok(result.Data),
            "not_found" or "patient_not_found" => NotFound(new { error = result.Outcome, detail = result.Detail }),
            "validation_failed" or "integrity_check_failed" => BadRequest(new { error = result.Outcome, detail = result.Detail }),
            var o when o.StartsWith("invalid_", StringComparison.Ordinal) => BadRequest(new { error = o, detail = result.Detail }),
            var o when o.Contains("forbidden", StringComparison.Ordinal) => StatusCode(403, new { error = o, detail = result.Detail }),
            _ => Conflict(new { error = result.Outcome, detail = result.Detail })
        };

    private Guid ActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
