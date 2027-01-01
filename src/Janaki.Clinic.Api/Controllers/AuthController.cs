using System.Security.Claims;
using Janaki.Clinic.Api.Security;
using Janaki.Contracts;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

public sealed record AuthMeResponse(
    Guid AccountId,
    string Username,
    string DisplayName,
    IReadOnlyCollection<ClinicRole> Roles,
    IReadOnlyCollection<string> Permissions);

public sealed record LoginResponseDto(
    Guid AccountId,
    IReadOnlyCollection<ClinicRole> Roles,
    IReadOnlyCollection<string> Permissions);

public sealed record RememberedDeviceResponse(string? DeviceId);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    string StepUpMfaCode);

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    IAccessAuthenticationPort authenticationPort,
    IStaffAccountManagementPort accountPort,
    IAntiforgery antiforgery,
    RememberedDeviceCookie rememberedDevice,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("csrf")]
    [AllowAnonymous]
    public ActionResult GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken });
    }

    [HttpPost("bootstrap-owner")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<BootstrapCompletedDto>> BootstrapOwnerAsync(
        [FromBody] BootstrapOwnerRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var created = await accountPort.BootstrapInitialOwnerAsync(request, configuration["JANAKI_BOOTSTRAP_TOKEN"], cancellationToken);
            return Created($"/api/v1/access/accounts/{created.Owner.AccountId}", created);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<LoginResponseDto>> LoginAsync(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(JanakiSessionAuthenticationHandler.SessionCookieName, out var priorToken);
        DeleteSessionCookie();
        var login = rememberedDevice.Complete(Request, request);
        var result = await authenticationPort.LoginAsync(login, priorToken, cancellationToken);
        if (!result.Succeeded || string.IsNullOrWhiteSpace(result.SessionToken)) return MapLoginFailure(result.ErrorCode);
        WriteSessionCookie(result.SessionToken);
        if (request.RememberDevice) rememberedDevice.Write(Response, login);
        return Ok(new LoginResponseDto(result.AccountId!.Value, result.Roles, result.Permissions));
    }

    [HttpGet("device")]
    [AllowAnonymous]
    public ActionResult<RememberedDeviceResponse> GetRememberedDevice() =>
        Ok(new RememberedDeviceResponse(rememberedDevice.ReadDeviceId(Request)));

    [HttpPost("device/forget")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ForgetDevice()
    {
        RememberedDeviceCookie.Forget(Response);
        return NoContent();
    }

    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LogoutAsync(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(JanakiSessionAuthenticationHandler.SessionCookieName, out var token);
        await authenticationPort.LogoutAsync(token, cancellationToken);
        DeleteSessionCookie();
        return NoContent();
    }

    [HttpPost("change-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePasswordAsync(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var actorId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await accountPort.ChangePasswordAsync(actorId, request.CurrentPassword, request.NewPassword, request.StepUpMfaCode, cancellationToken);
            DeleteSessionCookie();
            return NoContent();
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("me")]
    public async Task<ActionResult<AuthMeResponse>> MeAsync(CancellationToken cancellationToken)
    {
        var accountId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var summary = await accountPort.GetAccountSummaryAsync(accountId, cancellationToken);
        if (summary is null) return Unauthorized();
        return Ok(new AuthMeResponse(summary.AccountId, summary.Username, summary.DisplayName, summary.Roles, summary.Permissions));
    }

    private ActionResult<LoginResponseDto> MapLoginFailure(string? errorCode)
    {
        if (errorCode is "device_blocked" or "device_untrusted") RememberedDeviceCookie.Forget(Response);
        if (errorCode is "device_blocked" or "device_untrusted" or "remembered_mfa_forbidden")
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = errorCode });
        }
        return Unauthorized(new { error = errorCode ?? "invalid_credentials" });
    }

    private void WriteSessionCookie(string token) =>
        Response.Cookies.Append(JanakiSessionAuthenticationHandler.SessionCookieName, token, BuildCookieOptions());

    private void DeleteSessionCookie() =>
        Response.Cookies.Delete(JanakiSessionAuthenticationHandler.SessionCookieName, BuildCookieOptions());

    private static CookieOptions BuildCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true
    };
}
