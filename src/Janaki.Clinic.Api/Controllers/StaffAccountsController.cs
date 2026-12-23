using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

public sealed record UpdateRolesRequest(
    IReadOnlyCollection<ClinicRole> Roles,
    string StepUpMfaCode);

[ApiController]
[Route("api/v1/access/accounts")]
[Authorize(Policy = ClinicPermissions.AccessAccountsManage)]
public sealed class StaffAccountsController(IStaffAccountManagementPort accountPort) : ControllerBase
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<CreatedStaffAccountDto>> CreateAsync(
        [FromBody] CreateStaffAccountRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetActorId();
        var created = await accountPort.CreateAccountAsync(actorId, request, cancellationToken);
        return Created($"/api/v1/access/accounts/{created.AccountId}", created);
    }

    [HttpPost("{accountId:guid}/deactivate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await accountPort.DeactivateAccountAsync(GetActorId(), accountId, cancellationToken);
        return NoContent();
    }

    [HttpPut("{accountId:guid}/roles")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateRolesAsync(
        Guid accountId,
        [FromBody] UpdateRolesRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await accountPort.UpdateRolesAsync(GetActorId(), accountId, request.Roles, request.StepUpMfaCode, cancellationToken);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "step_up_mfa_required" });
        }
    }

    [HttpPost("{accountId:guid}/reset-mfa")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<MfaResetResultDto>> ResetMfaAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var result = await accountPort.ResetMfaAsync(GetActorId(), accountId, cancellationToken);
        return Ok(result);
    }

    private Guid GetActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
