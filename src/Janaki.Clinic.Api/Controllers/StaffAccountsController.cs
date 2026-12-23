using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

public sealed record StepUpMfaRequest(string StepUpMfaCode);

public sealed record UpdateRolesRequest(
    IReadOnlyCollection<ClinicRole> Roles,
    string StepUpMfaCode);

public sealed record AdminResetPasswordRequest(
    string NewPassword,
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
        try
        {
            var created = await accountPort.CreateAccountAsync(GetActorId(), request, cancellationToken);
            return Created($"/api/v1/access/accounts/{created.AccountId}", created);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("{accountId:guid}/deactivate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateAsync(
        Guid accountId,
        [FromBody] StepUpMfaRequest request,
        CancellationToken cancellationToken) =>
        await ExecutePrivilegedAsync(() => accountPort.DeactivateAccountAsync(GetActorId(), accountId, request.StepUpMfaCode, cancellationToken));

    [HttpPut("{accountId:guid}/roles")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateRolesAsync(
        Guid accountId,
        [FromBody] UpdateRolesRequest request,
        CancellationToken cancellationToken) =>
        await ExecutePrivilegedAsync(() => accountPort.UpdateRolesAsync(GetActorId(), accountId, request.Roles, request.StepUpMfaCode, cancellationToken));

    [HttpPost("{accountId:guid}/reset-mfa")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<MfaResetResultDto>> ResetMfaAsync(
        Guid accountId,
        [FromBody] StepUpMfaRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await accountPort.ResetMfaAsync(GetActorId(), accountId, request.StepUpMfaCode, cancellationToken);
            return Ok(result);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
    }

    [HttpPost("{accountId:guid}/reset-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPasswordAsync(
        Guid accountId,
        [FromBody] AdminResetPasswordRequest request,
        CancellationToken cancellationToken) =>
        await ExecutePrivilegedAsync(() => accountPort.AdminResetPasswordAsync(GetActorId(), accountId, request.NewPassword, request.StepUpMfaCode, cancellationToken));

    private async Task<IActionResult> ExecutePrivilegedAsync(Func<Task> action)
    {
        try
        {
            await action();
            return NoContent();
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    private Guid GetActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
