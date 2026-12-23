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

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    IAccessAuthenticationPort authenticationPort,
    IStaffAccountManagementPort accountPort,
    IAntiforgery antiforgery) : ControllerBase
{
    [HttpGet("csrf")]
    [AllowAnonymous]
    public ActionResult GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken });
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
        var result = await authenticationPort.LoginAsync(request, priorToken, cancellationToken);
        if (!result.Succeeded || string.IsNullOrWhiteSpace(result.SessionToken))
        {
            return MapLoginFailure(result.ErrorCode);
        }
        WriteSessionCookie(result.SessionToken);
        return Ok(new LoginResponseDto(result.AccountId!.Value, result.Roles, result.Permissions));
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
        if (errorCode is "device_blocked" or "remembered_mfa_forbidden")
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
