using System.Security.Claims;
using System.Text.Encodings.Web;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Janaki.Clinic.Api.Security;

public sealed class JanakiSessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAccessAuthenticationPort authenticationPort)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "JanakiSession";
    public const string SessionCookieName = "janaki_session";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(SessionCookieName, out var token) || string.IsNullOrWhiteSpace(token))
        {
            return AuthenticateResult.NoResult();
        }
        var validation = await authenticationPort.ValidateSessionAsync(token, Context.RequestAborted);
        if (!validation.IsValid || !validation.AccountId.HasValue)
        {
            return AuthenticateResult.Fail(validation.FailureReason ?? "invalid_session");
        }
        var principal = BuildPrincipal(validation);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    private static ClaimsPrincipal BuildPrincipal(SessionValidationResult validation)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, validation.AccountId!.Value.ToString()),
            new("device_id", validation.DeviceId ?? string.Empty)
        };
        claims.AddRange(validation.Roles.Select(r => new Claim(ClaimTypes.Role, r.ToString())));
        claims.AddRange(validation.Permissions.Select(p => new Claim("permission", p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (IsSyncRequest() && Request.Cookies.ContainsKey(SessionCookieName))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        return base.HandleChallengeAsync(properties);
    }

    private bool IsSyncRequest() => Request.Path.StartsWithSegments("/api/v1/sync") || Request.Path.StartsWithSegments("/api/v1/offline-copy");
}
