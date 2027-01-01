using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

public sealed record DeactivatePatientRequest(long ExpectedRowVersion);

[ApiController]
[Authorize]
[Route("api/v1/patients")]
public sealed class PatientsController(IPatientManagementPort patients) : ControllerBase
{
    [HttpGet("{patientId:guid}")]
    public Task<IActionResult> GetAsync(Guid patientId, CancellationToken ct) =>
        HandleAsync(async () =>
        {
            var patient = await patients.GetAsync(ActorId(), patientId, ct);
            return patient is null ? NotFound(new { error = "not_found" }) : Ok(patient);
        });

    [HttpGet]
    public Task<IActionResult> SearchAsync([FromQuery] string? search, CancellationToken ct) =>
        HandleAsync(async () => Ok(await patients.SearchAsync(ActorId(), search ?? string.Empty, ct)));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreateAsync([FromBody] CreatePatientRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await patients.CreateAsync(ActorId(), request, ct), created: true));

    [HttpPut("{patientId:guid}")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateAsync(Guid patientId, [FromBody] UpdatePatientRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await patients.UpdateAsync(ActorId(), patientId, request, ct), created: false));

    [HttpPost("{patientId:guid}/deactivate")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> DeactivateAsync(Guid patientId, [FromBody] DeactivatePatientRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapMutation(await patients.DeactivateAsync(ActorId(), patientId, request.ExpectedRowVersion, ct), created: false));

    private async Task<IActionResult> HandleAsync(Func<Task<IActionResult>> operation)
    {
        try
        {
            return await operation();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403, new { error = "patient_access_denied" }); }
        catch (ArgumentException) { return BadRequest(new { error = "invalid_patient_request" }); }
    }

    private IActionResult MapMutation(PatientMutationResult result, bool created) => result.Outcome switch
    {
        "accepted" when created => Created($"/api/v1/patients/{result.Patient!.PatientId}", result.Patient),
        "accepted" => Ok(result.Patient),
        "not_found" => NotFound(new { error = result.Outcome }),
        _ => Conflict(new { error = result.Outcome, duplicatePatientIds = result.DuplicatePatientIds })
    };

    private Guid ActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
