using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Route("api/v1/access/devices")]
[Authorize(Policy = ClinicPermissions.AccessAccountsManage)]
public sealed class DevicesController(IDeviceRegistryPort devicePort) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DeviceSummaryDto>>> ListAsync(CancellationToken cancellationToken) =>
        Ok(await devicePort.ListDevicesAsync(cancellationToken));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<DeviceEnrollmentDto>> RegisterAsync(
        [FromBody] RegisterDeviceRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var actorId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var device = await devicePort.RegisterDeviceAsync(actorId, request, cancellationToken);
            return Created($"/api/v1/access/devices/{device.DeviceId}", device);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); }
    }

    [HttpPost("{deviceId}/block")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BlockAsync(string deviceId, CancellationToken cancellationToken)
    {
        var actorId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await devicePort.BlockDeviceAsync(actorId, deviceId, cancellationToken);
        return NoContent();
    }

    [HttpPost("{deviceId}/reactivate")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<DeviceEnrollmentDto>> ReactivateAsync(
        string deviceId,
        [FromBody] StepUpMfaRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var actorId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await devicePort.ReactivateDeviceAsync(actorId, deviceId, request.StepUpMfaCode, cancellationToken);
            return Ok(result);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
    }
}

[ApiController]
[Route("api/v1/access/activity")]
[Authorize(Policy = ClinicPermissions.AccessActivityRead)]
public sealed class ActivityAuditController(IActivityAuditPort auditPort) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ActivityAuditEntry>>> ListAsync(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default) =>
        Ok(await auditPort.GetRecentAsync(limit, cancellationToken));
}
