using System.Security.Cryptography;
using System.Text;
using Janaki.Contracts;
using Microsoft.AspNetCore.Identity;

namespace Janaki.Modules.Access;

internal sealed class AccessAuthenticationService(
    IStaffAccountStore accountStore,
    ISessionStore sessionStore,
    IDeviceStore deviceStore,
    IAuthorizationPort authorization,
    ITotpCodeProvider totpProvider,
    ISecretProtector secretProtector,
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
        var (device, deviceError) = await ValidateDeviceForLoginAsync(request, cancellationToken);
        if (deviceError is not null || device is null)
        {
            return await FailLoginAsync(null, request.DeviceId, deviceError ?? "device_untrusted", cancellationToken);
        }
        return await AuthenticateAccountAsync(request, device, cancellationToken);
    }

    public async Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sessionToken)) return;
        var session = await sessionStore.FindByTokenHashAsync(OpaqueTokenGenerator.HashSecret(sessionToken), cancellationToken);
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
        var timingError = CheckSessionTiming(session);
        if (timingError is not null) return InvalidSession(timingError);
        return await ValidateLivePrincipalAsync(session!, cancellationToken);
    }

    public async Task<bool> VerifyStepUpMfaAsync(Guid accountId, string mfaCode, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(accountId, cancellationToken);
        if (account is null || !account.IsActive || IsLockedOut(account)) return false;
        var valid = await TryConsumeFreshTotpAsync(account, mfaCode, cancellationToken);
        if (!valid)
            await accountStore.RecordFailedAttemptAsync(accountId, MaxFailedAttempts, clock.UtcNow.Add(LockoutDuration), cancellationToken);
        else
            await accountStore.ResetFailedAttemptsAsync(accountId, cancellationToken);
        await audit.RecordAsync(accountId, "auth.step_up_mfa", "account", accountId.ToString(), valid ? "allowed" : "denied", cancellationToken);
        return valid;
    }

    private async Task<(RegisteredDeviceRecord? Device, string? Error)> ValidateDeviceForLoginAsync(
        LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId) || string.IsNullOrWhiteSpace(request.DeviceCredential))
            return (null, "device_untrusted");
        var device = await deviceStore.FindByIdAsync(request.DeviceId, cancellationToken);
        if (device is null || !CredentialMatches(request.DeviceCredential, device.CredentialHash)) return (null, "device_untrusted");
        if (device.IsBlocked) return (null, "device_blocked");
        if (request.RememberMfa && device.IsSharedWorkstation) return (null, "remembered_mfa_forbidden");
        return (device, null);
    }

    private async Task<LoginResultDto> AuthenticateAccountAsync(
        LoginRequest request, RegisteredDeviceRecord device, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByUsernameAsync(request.Username.Trim(), cancellationToken);
        if (account is null || !account.IsActive)
            return await FailLoginAsync(account?.AccountId, request.Username, "invalid_credentials", cancellationToken);
        if (IsLockedOut(account))
            return await FailLoginAsync(account.AccountId, account.Username, "account_locked", cancellationToken);
        return await VerifyPasswordAndMfaAsync(account, request, device, cancellationToken);
    }

    private async Task<LoginResultDto> VerifyPasswordAndMfaAsync(
        StaffAccountRecord account, LoginRequest request, RegisteredDeviceRecord device, CancellationToken cancellationToken)
    {
        var pwResult = passwordHasher.VerifyHashedPassword(account, account.PasswordHash, request.Password);
        if (pwResult == PasswordVerificationResult.Failed)
            return await RecordFailureAndDenyAsync(account, "invalid_credentials", cancellationToken);
        var mfaOk = await VerifyMfaFactorAsync(account, request, cancellationToken);
        if (!mfaOk) return await RecordFailureAndDenyAsync(account, "invalid_mfa", cancellationToken);
        return await IssueSessionAsync(account, device, cancellationToken);
    }

    private async Task<LoginResultDto> RecordFailureAndDenyAsync(
        StaffAccountRecord account, string baseError, CancellationToken cancellationToken)
    {
        var outcome = await accountStore.RecordFailedAttemptAsync(
            account.AccountId, MaxFailedAttempts, clock.UtcNow.Add(LockoutDuration), cancellationToken);
        var code = outcome.LockoutEndUtc.HasValue && outcome.LockoutEndUtc.Value > clock.UtcNow ? "account_locked" : baseError;
        return await FailLoginAsync(account.AccountId, account.Username, code, cancellationToken);
    }

    private Task<bool> VerifyMfaFactorAsync(StaffAccountRecord account, LoginRequest request, CancellationToken cancellationToken)
    {
        if (!request.IsRecoveryCode) return TryConsumeFreshTotpAsync(account, request.MfaCode, cancellationToken);
        var hash = OpaqueTokenGenerator.HashSecret(request.MfaCode.Trim());
        return accountStore.TryConsumeRecoveryCodeAsync(account.AccountId, hash, clock.UtcNow, cancellationToken);
    }

    private Task<bool> TryConsumeFreshTotpAsync(StaffAccountRecord account, string code, CancellationToken cancellationToken)
    {
        var secret = secretProtector.Unprotect(account.TotpSecretProtected);
        if (!totpProvider.TryValidateCode(secret, code, clock.UtcNow, out var matchedStep))
            return Task.FromResult(false);
        return accountStore.TryConsumeTotpStepAsync(account.AccountId, account.SecurityStamp, matchedStep, clock.UtcNow, cancellationToken);
    }

    private async Task<LoginResultDto> IssueSessionAsync(
        StaffAccountRecord account, RegisteredDeviceRecord device, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var rawToken = OpaqueTokenGenerator.GenerateSessionToken();
        var session = new SessionRecord(
            Guid.NewGuid(), OpaqueTokenGenerator.HashSecret(rawToken), account.AccountId,
            account.SecurityStamp, device.DeviceId, device.CredentialVersion, now, now, now.Add(AbsoluteTimeout), null, now);
        if (!await sessionStore.TryCreateIfAccountValidAsync(session, cancellationToken))
            return await FailLoginAsync(account.AccountId, account.Username, "account_state_changed", cancellationToken);
        await accountStore.ResetFailedAttemptsAsync(account.AccountId, cancellationToken);
        await audit.RecordAsync(account.AccountId, "auth.login", "session", session.SessionId.ToString(), "allowed", cancellationToken);
        return new LoginResultDto(true, null, rawToken, session.SessionId, account.AccountId, account.Roles, authorization.ResolvePermissions(account.Roles));
    }

    private async Task<SessionValidationResult> ValidateLivePrincipalAsync(
        SessionRecord session, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(session.AccountId, cancellationToken);
        if (account is null || !account.IsActive) return InvalidSession("account_inactive");
        if (!string.Equals(account.SecurityStamp, session.AccountSecurityStamp, StringComparison.Ordinal)) return InvalidSession("security_stamp_mismatch");
        var device = await deviceStore.FindByIdAsync(session.DeviceId, cancellationToken);
        if (device is null || device.IsBlocked) return InvalidSession("device_blocked");
        if (device.CredentialVersion != session.DeviceCredentialVersion) return InvalidSession("device_credential_rotated");
        await sessionStore.TouchAsync(session.SessionId, clock.UtcNow, cancellationToken);
        return new SessionValidationResult(
            true, null, session.SessionId, account.AccountId, device.DeviceId,
            account.Roles, authorization.ResolvePermissions(account.Roles), session.MfaVerifiedUtc);
    }

    private bool IsLockedOut(StaffAccountRecord account) =>
        account.LockoutEndUtc.HasValue && account.LockoutEndUtc.Value > clock.UtcNow;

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
            await sessionStore.RevokeByIdAsync(existing.SessionId, clock.UtcNow, cancellationToken);
    }

    private async Task<LoginResultDto> FailLoginAsync(
        Guid? actorId, string resourceId, string errorCode, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(actorId, "auth.login", "account", resourceId, $"denied:{errorCode}", cancellationToken);
        return new LoginResultDto(false, errorCode, null, null, null, [], []);
    }

    private static bool CredentialMatches(string rawCredential, string storedHash)
    {
        var computed = OpaqueTokenGenerator.HashSecret(rawCredential);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(storedHash));
    }

    private static SessionValidationResult InvalidSession(string reason) =>
        new(false, reason, null, null, null, [], [], null);
}
