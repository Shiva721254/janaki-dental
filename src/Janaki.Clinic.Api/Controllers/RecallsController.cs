using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/appointments/recalls")]
public sealed class RecallsController(IRecallReminderPort recalls) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = ClinicPermissions.AppointmentsRead)]
    public Task<IActionResult> ListDueAsync([FromQuery] DateOnly? upToDate, CancellationToken ct)
    {
        var cutoff = upToDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
        return HandleAsync(async () => Ok(await recalls.ListDueAsync(ActorId(), cutoff, ct)));
    }

    [HttpGet("patients/{patientId:guid}")]
    [Authorize(Policy = ClinicPermissions.AppointmentsRead)]
    public Task<IActionResult> ListByPatientAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () => Ok(await recalls.ListByPatientAsync(ActorId(), patientId, ct)));

    [HttpPost]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreateAsync([FromBody] CreateRecallReminderRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapCreateResult(await recalls.CreateAsync(ActorId(), request, ct)));

    [HttpPut("{recallId:guid}/status")]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateStatusAsync(Guid recallId, [FromBody] UpdateRecallStatusRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapStatusResult(await recalls.UpdateStatusAsync(ActorId(), recallId, request, ct)));

    private async Task<IActionResult> HandleAsync(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = "recall_access_denied", detail = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = "invalid_recall_request", detail = ex.Message }); }
    }

    private ObjectResult MapCreateResult(RecallMutationResult result) => result.Outcome switch
    {
        "accepted" when result.Recall is not null => Created($"/api/v1/appointments/recalls/{result.Recall.RecallId}", result.Recall),
        "patient_not_found" => NotFound(new { error = result.Outcome }),
        "duplicate_recall" => Conflict(new { error = result.Outcome }),
        _ => Conflict(new { error = result.Outcome })
    };

    private ObjectResult MapStatusResult(RecallMutationResult result) => result.Outcome switch
    {
        "accepted" => Ok(result.Recall),
        "not_found" => NotFound(new { error = result.Outcome }),
        _ => Conflict(new { error = result.Outcome })
    };

    private Guid ActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
