using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Route("api/v1/appointments")]
public sealed class AppointmentsController(IAppointmentManagementPort appointments) : ControllerBase
{
    [HttpGet("{appointmentId:guid}")]
    [Authorize(Policy = ClinicPermissions.AppointmentsRead)]
    public Task<IActionResult> GetAsync(Guid appointmentId, CancellationToken ct) =>
        HandleAsync(async () =>
        {
            var appointment = await appointments.GetAsync(ActorId(), appointmentId, ct);
            return appointment is null ? NotFound(new { error = "not_found" }) : Ok(appointment);
        });

    [HttpGet]
    [Authorize(Policy = ClinicPermissions.AppointmentsRead)]
    public Task<IActionResult> ListAsync([FromQuery] DateOnly clinicDate, CancellationToken ct) =>
        HandleAsync(async () => Ok(await appointments.ListDayAsync(ActorId(), clinicDate, ct)));

    [HttpGet("dentists")]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    public Task<IActionResult> ListDentistsAsync(CancellationToken ct) =>
        HandleAsync(async () => Ok(await appointments.ListBookableDentistsAsync(ActorId(), ct)));

    [HttpPost]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreateAsync([FromBody] CreateAppointmentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapResult(await appointments.CreateAsync(ActorId(), request, ct), created: true));

    [HttpPut("{appointmentId:guid}")]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RescheduleAsync(Guid appointmentId, [FromBody] RescheduleAppointmentRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapResult(await appointments.RescheduleAsync(ActorId(), appointmentId, request, ct), created: false));

    [HttpPost("{appointmentId:guid}/status")]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ChangeStatusAsync(Guid appointmentId, [FromBody] ChangeAppointmentStatusRequest request, CancellationToken ct) =>
        HandleAsync(async () => MapResult(await appointments.ChangeStatusAsync(ActorId(), appointmentId, request, ct), created: false));

    private async Task<IActionResult> HandleAsync(Func<Task<IActionResult>> operation)
    {
        try
        {
            return await operation();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403, new { error = "appointment_access_denied" }); }
        catch (ArgumentException) { return BadRequest(new { error = "invalid_appointment_request" }); }
    }

    private IActionResult MapResult(AppointmentMutationResult result, bool created) => result.Outcome switch
    {
        "accepted" when created => Created($"/api/v1/appointments/{result.Appointment!.AppointmentId}", result.Appointment),
        "accepted" => Ok(result.Appointment),
        "not_found" => NotFound(new { error = result.Outcome }),
        "invalid_patient" or "invalid_dentist" or "invalid_treatment" => BadRequest(new { error = result.Outcome }),
        _ => Conflict(new { error = result.Outcome, chairConflict = result.ChairConflict })
    };

    private Guid ActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
