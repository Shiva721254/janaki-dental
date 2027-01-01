using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

public sealed record ReviewPulledRequestBody(bool ConvertedToDraft, string? Note);

[ApiController]
[Authorize]
[Route("api/v1/appointments/public-requests")]
public sealed class PublicRequestInboxController(IPublicRequestInboxPort inbox) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = ClinicPermissions.AppointmentsRead)]
    public Task<IActionResult> ListPendingAsync(CancellationToken ct) =>
        HandleAsync(async () => Ok(await inbox.ListPendingAsync(ActorId(), ct)));

    [HttpPost("pull")]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PullAsync([FromBody] PulledPublicRequestInput request, CancellationToken ct) =>
        HandleAsync(async () => MapPullResult(await inbox.PullAndAcknowledgeAsync(ActorId(), request, ct)));

    [HttpPost("{externalRequestId:guid}/review")]
    [Authorize(Policy = ClinicPermissions.AppointmentsWrite)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ReviewAsync(Guid externalRequestId, [FromBody] ReviewPulledRequestBody body, CancellationToken ct) =>
        HandleAsync(async () => MapReviewResult(
            await inbox.MarkReviewedAsync(ActorId(), externalRequestId, body.ConvertedToDraft, body.Note, ct)));

    private async Task<IActionResult> HandleAsync(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { error = "public_request_access_denied", detail = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = "invalid_public_request", detail = ex.Message }); }
    }

    private ObjectResult MapPullResult(PublicRequestPullResult result) => result.Outcome switch
    {
        "accepted" when result.Request is not null => Created($"/api/v1/appointments/public-requests/{result.Request.ExternalRequestId}", result.Request),
        "idempotent_replay" => Ok(result.Request),
        "payload_hash_mismatch" => Conflict(new { error = result.Outcome }),
        _ => Conflict(new { error = result.Outcome })
    };

    private ObjectResult MapReviewResult(PublicRequestPullResult result) => result.Outcome switch
    {
        "accepted" => Ok(result.Request),
        "not_found" => NotFound(new { error = result.Outcome }),
        "invalid_state" => Conflict(new { error = result.Outcome, request = result.Request }),
        _ => Conflict(new { error = result.Outcome })
    };

    private Guid ActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
