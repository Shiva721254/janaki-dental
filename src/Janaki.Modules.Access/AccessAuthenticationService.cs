using Janaki.Contracts;
using Microsoft.AspNetCore.Identity;

namespace Janaki.Modules.Access;

internal sealed class AccessAuthenticationService(
    IStaffAccountStore accountStore,
    ISessionStore sessionStore,
    IDeviceStore deviceStore,
    IAuthorizationPort authorization,
    ITotpCodeProvider totpProvider,
    ITotpReplayGuard replayGuard,
    IPasswordHasher<StaffAccountRecord> passwordHasher,
    IActivityAuditPort audit,
    IClinicClock clock) : IAccessAuthenticationPort
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan AbsoluteTimeout = TimeSpan.FromHours(12);
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private const int MaxFailedAttempts = 5;

    public async Task<LoginResultDto> LoginAsync(
        LoginRequest request,
        string? existingSessionToken,
        CancellationToken cancellationToken)
    {
        await RevokeExistingSessionAsync(existingSessionToken, cancellationToken);
        var device = await deviceStore.FindByIdAsync(request.DeviceId, cancellationToken);
        if (device is null || device.IsBlocked)
        {
            return await FailLoginAsync(null, request.DeviceId, "device_blocked", cancellationToken);
        }
        if (request.RememberMfa && device.IsSharedWorkstation)
        {
            return await FailLoginAsync(null, request.DeviceId, "remembered_mfa_forbidden", cancellationToken);
        }
        return await AuthenticateAccountAsync(request, cancellationToken);
    }

    public async Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sessionToken)) return;
        var hash = OpaqueTokenGenerator.HashSecret(sessionToken);
        var session = await sessionStore.FindByTokenHashAsync(hash, cancellationToken);
        if (session is null) return;
        await sessionStore.RevokeByIdAsync(session.SessionId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(session.AccountId, "auth.logout", "session", session.SessionId.ToString(), "allowed", cancellationToken);
    }

    public async Task<SessionValidationResult> ValidateSessionAsync(
        string sessionToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sessionToken)) return InvalidSession("missing_session");
        var session = await sessionStore.FindByTokenHashAsync(OpaqueTokenGenerator.HashSecret(sessionToken), cancellationToken);
        var sessionError = CheckSessionTiming(session);
        if (sessionError is not null) return InvalidSession(sessionError);
        return await ValidateLivePrincipalAsync(session!, cancellationToken);
    }

    public async Task<bool> VerifyStepUpMfaAsync(Guid accountId, string mfaCode, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(accountId, cancellationToken);
        if (account is null || !account.IsActive) return false;
        var valid = ValidateFreshTotp(account, mfaCode);
        await audit.RecordAsync(accountId, "auth.step_up_mfa", "account", accountId.ToString(), valid ? "allowed" : "denied", cancellationToken);
        return valid;
    }

    private async Task<LoginResultDto> AuthenticateAccountAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByUsernameAsync(request.Username.Trim(), cancellationToken);
        if (account is null || !account.IsActive)
        {
            return await FailLoginAsync(account?.AccountId, request.Username, "invalid_credentials", cancellationToken);
        }
        if (account.LockoutEndUtc.HasValue && account.LockoutEndUtc.Value > clock.UtcNow)
        {
            return await FailLoginAsync(account.AccountId, account.Username, "account_locked", cancellationToken);
        }
        return await VerifyPasswordAndMfaAsync(account, request, cancellationToken);
    }

    private async Task<LoginResultDto> VerifyPasswordAndMfaAsync(
        StaffAccountRecord account,
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var pwResult = passwordHasher.VerifyHashedPassword(account, account.PasswordHash, request.Password);
        if (pwResult == PasswordVerificationResult.Failed)
        {
            return await HandleFailedPasswordAsync(account, cancellationToken);
        }
        var mfaOk = await VerifyMfaFactorAsync(account, request, cancellationToken);
        if (!mfaOk) return await FailLoginAsync(account.AccountId, account.Username, "invalid_mfa", cancellationToken);
        return await IssueSessionAsync(account, request.DeviceId, cancellationToken);
    }

    private async Task<LoginResultDto> HandleFailedPasswordAsync(
        StaffAccountRecord account,
        CancellationToken cancellationToken)
    {
        var attempts = account.FailedLoginCount + 1;
        var lockout = attempts >= MaxFailedAttempts ? clock.UtcNow.Add(LockoutDuration) : (DateTimeOffset?)null;
        var updated = account with { FailedLoginCount = attempts, LockoutEndUtc = lockout };
        await accountStore.UpdateAsync(updated, cancellationToken);
        var code = lockout.HasValue ? "account_locked" : "invalid_credentials";
        return await FailLoginAsync(account.AccountId, account.Username, code, cancellationToken);
    }

    private async Task<bool> VerifyMfaFactorAsync(
        StaffAccountRecord account,
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.IsRecoveryCode)
        {
            return ValidateFreshTotp(account, request.MfaCode);
        }
        var hash = OpaqueTokenGenerator.HashSecret(request.MfaCode.Trim());
        var unused = await accountStore.GetUnusedRecoveryCodesAsync(account.AccountId, cancellationToken);
        var match = unused.FirstOrDefault(c => string.Equals(c.CodeHash, hash, StringComparison.Ordinal));
        if (match is null) return false;
        await accountStore.MarkRecoveryCodeUsedAsync(match.CodeId, clock.UtcNow, cancellationToken);
        return true;
    }

    private bool ValidateFreshTotp(StaffAccountRecord account, string code)
    {
        if (!totpProvider.ValidateCode(account.TotpSecretBase32, code, clock.UtcNow)) return false;
        var step = clock.UtcNow.ToUnixTimeSeconds() / 30;
        return replayGuard.TryConsume(account.AccountId, code, step);
    }

    private async Task<LoginResultDto> IssueSessionAsync(
        StaffAccountRecord account,
        string deviceId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var rawToken = OpaqueTokenGenerator.GenerateSessionToken();
        var session = new SessionRecord(
            Guid.NewGuid(), OpaqueTokenGenerator.HashSecret(rawToken), account.AccountId, deviceId,
            now, now, now.Add(AbsoluteTimeout), null, now);
        await accountStore.UpdateAsync(account with { FailedLoginCount = 0, LockoutEndUtc = null }, cancellationToken);
        await sessionStore.CreateAsync(session, cancellationToken);
        await audit.RecordAsync(account.AccountId, "auth.login", "session", session.SessionId.ToString(), "allowed", cancellationToken);
        var permissions = authorization.ResolvePermissions(account.Roles);
        return new LoginResultDto(true, null, rawToken, session.SessionId, account.AccountId, account.Roles, permissions);
    }

    private async Task<SessionValidationResult> ValidateLivePrincipalAsync(
        SessionRecord session,
        CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(session.AccountId, cancellationToken);
        if (account is null || !account.IsActive) return InvalidSession("account_inactive");
        var device = await deviceStore.FindByIdAsync(session.DeviceId, cancellationToken);
        if (device is null || device.IsBlocked) return InvalidSession("device_blocked");
        await sessionStore.TouchAsync(session.SessionId, clock.UtcNow, cancellationToken);
        var permissions = authorization.ResolvePermissions(account.Roles);
        return new SessionValidationResult(
            true, null, session.SessionId, account.AccountId, device.DeviceId,
            account.Roles, permissions, session.MfaVerifiedUtc);
    }

    private string? CheckSessionTiming(SessionRecord? session)
    {
        if (session is null || session.RevokedUtc.HasValue) return "session_revoked";
        var now = clock.UtcNow;
        if (now >= session.ExpiresUtc) return "session_expired";
        if (now - session.LastSeenUtc >= IdleTimeout) return "session_idle_expired";
        return null;
    }

    private async Task RevokeExistingSessionAsync(string? existingToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(existingToken)) return;
        var existing = await sessionStore.FindByTokenHashAsync(OpaqueTokenGenerator.HashSecret(existingToken), cancellationToken);
        if (existing is not null && !existing.RevokedUtc.HasValue)
        {
            await sessionStore.RevokeByIdAsync(existing.SessionId, clock.UtcNow, cancellationToken);
        }
    }

    private async Task<LoginResultDto> FailLoginAsync(
        Guid? actorId,
        string resourceId,
        string errorCode,
        CancellationToken cancellationToken)
    {
        await audit.RecordAsync(actorId, "auth.login", "account", resourceId, $"denied:{errorCode}", cancellationToken);
        return new LoginResultDto(false, errorCode, null, null, null, [], []);
    }

    private static SessionValidationResult InvalidSession(string reason) =>
        new(false, reason, null, null, null, [], [], null);
}
