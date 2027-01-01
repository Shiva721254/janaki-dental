namespace Janaki.Contracts;

public enum ClinicRole
{
    Receptionist = 1,
    Dentist = 2,
    DentalAssistant = 3,
    Administrator = 4,
    Owner = 5
}

public static class ClinicPermissions
{
    public const string AppointmentsRead = "appointments.read";
    public const string AppointmentsWrite = "appointments.write";
    public const string ClinicalRead = "clinical.read";
    public const string ClinicalWrite = "clinical.write";
    public const string BillingPaymentWrite = "billing.payment.write";
    public const string BillingDiscountOrReversal = "billing.discount_or_reversal";
    public const string AccessAccountsManage = "access.accounts.manage";
    public const string AccessActivityRead = "access.activity.read";
    public const string ExportFull = "export.full";
    public const string CatalogueRead = "catalogue.read";
    public const string CatalogueWrite = "catalogue.write";
}

public sealed record StaffAccountRecord(
    Guid AccountId,
    string Username,
    string DisplayName,
    string PasswordHash,
    string SecurityStamp,
    string TotpSecretProtected,
    long LastTotpStep,
    bool IsActive,
    int FailedLoginCount,
    DateTimeOffset? LockoutEndUtc,
    IReadOnlyCollection<ClinicRole> Roles)
{
    public override string ToString() =>
        $"StaffAccountRecord {{ AccountId = {AccountId}, Username = {Username}, IsActive = {IsActive}, Secrets = [REDACTED] }}";
}

public sealed record SessionRecord(
    Guid SessionId,
    string TokenHash,
    Guid AccountId,
    string AccountSecurityStamp,
    string DeviceId,
    int DeviceCredentialVersion,
    DateTimeOffset IssuedUtc,
    DateTimeOffset LastSeenUtc,
    DateTimeOffset ExpiresUtc,
    DateTimeOffset? RevokedUtc,
    DateTimeOffset MfaVerifiedUtc)
{
    public override string ToString() =>
        $"SessionRecord {{ SessionId = {SessionId}, AccountId = {AccountId}, DeviceId = {DeviceId}, Secrets = [REDACTED] }}";
}

public sealed record RegisteredDeviceRecord(
    string DeviceId,
    string Label,
    string CredentialHash,
    int CredentialVersion,
    bool IsSharedWorkstation,
    bool IsBlocked,
    DateTimeOffset LastContactUtc)
{
    public override string ToString() =>
        $"RegisteredDeviceRecord {{ DeviceId = {DeviceId}, IsBlocked = {IsBlocked}, CredentialVersion = {CredentialVersion}, Secrets = [REDACTED] }}";
}

public sealed record RecoveryCodeRecord(
    Guid CodeId,
    Guid AccountId,
    string CodeHash,
    DateTimeOffset? UsedUtc)
{
    public override string ToString() =>
        $"RecoveryCodeRecord {{ CodeId = {CodeId}, AccountId = {AccountId}, CodeHash = [REDACTED] }}";
}

public sealed record ActivityAuditEntry(
    Guid ActivityId,
    DateTimeOffset OccurredUtc,
    Guid? ActorAccountId,
    Guid? TransmittingAccountId,
    string Action,
    string ResourceType,
    string ResourceId,
    string Outcome);

public sealed record CreateStaffAccountRequest(
    string Username,
    string DisplayName,
    string InitialPassword,
    IReadOnlyCollection<ClinicRole> Roles,
    string StepUpMfaCode = "")
{
    public override string ToString() =>
        $"CreateStaffAccountRequest {{ Username = {Username}, Roles = {Roles.Count}, Secrets = [REDACTED] }}";
}

public sealed record BootstrapOwnerRequest(
    string BootstrapToken,
    string Username,
    string DisplayName,
    string InitialPassword,
    string InitialDeviceId = "clinic-bootstrap-01",
    string InitialDeviceLabel = "Primary Clinic Workstation",
    bool InitialDeviceIsShared = true)
{
    public override string ToString() =>
        $"BootstrapOwnerRequest {{ Username = {Username}, InitialDeviceId = {InitialDeviceId}, Secrets = [REDACTED] }}";
}

public sealed record CreatedStaffAccountDto(
    Guid AccountId,
    string Username,
    string DisplayName,
    string TotpSecretBase32,
    string OtpAuthUri,
    IReadOnlyCollection<string> RecoveryCodes,
    IReadOnlyCollection<ClinicRole> Roles)
{
    public override string ToString() =>
        $"CreatedStaffAccountDto {{ AccountId = {AccountId}, Username = {Username}, Secrets = [REDACTED] }}";
}

public sealed record BootstrapCompletedDto(
    CreatedStaffAccountDto Owner,
    DeviceEnrollmentDto InitialDevice);

public sealed record StaffAccountSummaryDto(
    Guid AccountId,
    string Username,
    string DisplayName,
    bool IsActive,
    IReadOnlyCollection<ClinicRole> Roles,
    IReadOnlyCollection<string> Permissions);

public sealed record BookableDentistDto(Guid AccountId, string DisplayName);

public sealed record LoginRequest(
    string Username,
    string Password,
    string MfaCode,
    string DeviceId,
    string DeviceCredential,
    bool IsRecoveryCode = false,
    bool RememberMfa = false,
    bool RememberDevice = false)
{
    public override string ToString() =>
        $"LoginRequest {{ Username = {Username}, DeviceId = {DeviceId}, Secrets = [REDACTED] }}";
}

public sealed record LoginResultDto(
    bool Succeeded,
    string? ErrorCode,
    string? SessionToken,
    Guid? SessionId,
    Guid? AccountId,
    IReadOnlyCollection<ClinicRole> Roles,
    IReadOnlyCollection<string> Permissions)
{
    public override string ToString() =>
        $"LoginResultDto {{ Succeeded = {Succeeded}, ErrorCode = {ErrorCode}, AccountId = {AccountId}, SessionToken = [REDACTED] }}";
}

public sealed record SessionValidationResult(
    bool IsValid,
    string? FailureReason,
    Guid? SessionId,
    Guid? AccountId,
    string? DeviceId,
    IReadOnlyCollection<ClinicRole> Roles,
    IReadOnlyCollection<string> Permissions,
    DateTimeOffset? MfaVerifiedUtc);

public sealed record MfaResetResultDto(
    Guid AccountId,
    string TotpSecretBase32,
    string OtpAuthUri,
    IReadOnlyCollection<string> RecoveryCodes)
{
    public override string ToString() =>
        $"MfaResetResultDto {{ AccountId = {AccountId}, Secrets = [REDACTED] }}";
}

public sealed record RegisterDeviceRequest(
    string DeviceId,
    string Label,
    bool IsSharedWorkstation,
    string StepUpMfaCode = "")
{
    public override string ToString() =>
        $"RegisterDeviceRequest {{ DeviceId = {DeviceId}, IsSharedWorkstation = {IsSharedWorkstation}, StepUpMfaCode = [REDACTED] }}";
}

public sealed record DeviceEnrollmentDto(
    string DeviceId,
    string Label,
    bool IsSharedWorkstation,
    bool IsBlocked,
    string DeviceCredential)
{
    public override string ToString() =>
        $"DeviceEnrollmentDto {{ DeviceId = {DeviceId}, IsBlocked = {IsBlocked}, DeviceCredential = [REDACTED] }}";
}

public sealed record DeviceSummaryDto(
    string DeviceId,
    string Label,
    bool IsSharedWorkstation,
    bool IsBlocked,
    DateTimeOffset LastContactUtc);

public sealed record FailedAttemptOutcome(int FailedLoginCount, DateTimeOffset? LockoutEndUtc);

public interface ISecretProtector
{
    string Protect(string plaintext);

    string Unprotect(string protectedValue);
}

public interface IStaffAccountStore
{
    Task<bool> TryBootstrapInitialOwnerAndDeviceAsync(
        StaffAccountRecord owner,
        IReadOnlyCollection<RecoveryCodeRecord> recoveryCodes,
        RegisteredDeviceRecord initialDevice,
        ActivityAuditEntry bootstrapAuditEntry,
        DateTimeOffset completedUtc,
        CancellationToken cancellationToken);

    Task<StaffAccountRecord?> FindByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BookableDentistDto>> ListActiveDentistsAsync(CancellationToken cancellationToken);

    Task CreateAsync(StaffAccountRecord account, IReadOnlyCollection<RecoveryCodeRecord> recoveryCodes, CancellationToken cancellationToken);

    Task<FailedAttemptOutcome> RecordFailedAttemptAsync(
        Guid accountId, int maxAttempts, DateTimeOffset lockoutUntilUtc, CancellationToken cancellationToken);

    Task ResetFailedAttemptsAsync(Guid accountId, CancellationToken cancellationToken);

    Task<bool> TryConsumeTotpStepAsync(
        Guid accountId,
        string expectedSecurityStamp,
        long matchedStep,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken);

    Task DeactivateAsync(Guid accountId, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken cancellationToken);

    Task UpdatePasswordAsync(Guid accountId, string newPasswordHash, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken cancellationToken);

    Task ResetMfaAtomicAsync(
        Guid accountId,
        string newProtectedSecret,
        string newSecurityStamp,
        IReadOnlyCollection<RecoveryCodeRecord> newRecoveryCodes,
        DateTimeOffset revokedUtc,
        CancellationToken cancellationToken);

    Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, string newSecurityStamp, DateTimeOffset revokedUtc, CancellationToken cancellationToken);

    Task<bool> TryConsumeRecoveryCodeAsync(Guid accountId, string codeHash, DateTimeOffset usedUtc, CancellationToken cancellationToken);
}

public interface ISessionStore
{
    Task<bool> TryCreateIfAccountValidAsync(SessionRecord session, CancellationToken cancellationToken);

    Task<SessionRecord?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task TouchAsync(Guid sessionId, DateTimeOffset lastSeenUtc, CancellationToken cancellationToken);

    Task RevokeByIdAsync(Guid sessionId, DateTimeOffset revokedUtc, CancellationToken cancellationToken);

    Task RevokeByAccountAsync(Guid accountId, DateTimeOffset revokedUtc, CancellationToken cancellationToken);

    Task RevokeByDeviceAsync(string deviceId, DateTimeOffset revokedUtc, CancellationToken cancellationToken);
}

public interface IDeviceStore
{
    Task<RegisteredDeviceRecord?> FindByIdAsync(string deviceId, CancellationToken cancellationToken);

    Task<bool> TryCreateAsync(RegisteredDeviceRecord device, CancellationToken cancellationToken);

    Task SetBlockedAsync(string deviceId, bool isBlocked, CancellationToken cancellationToken);

    Task ReactivateWithNewCredentialAsync(string deviceId, string newCredentialHash, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<RegisteredDeviceRecord>> ListAsync(CancellationToken cancellationToken);
}

public interface IActivityAuditStore
{
    Task AppendAsync(ActivityAuditEntry entry, CancellationToken cancellationToken);

    Task<IReadOnlyList<ActivityAuditEntry>> ListRecentAsync(int limit, CancellationToken cancellationToken);
}

public interface IAuthorizationPort
{
    IReadOnlyCollection<string> ResolvePermissions(IReadOnlyCollection<ClinicRole> roles);

    bool HasPermission(IReadOnlyCollection<ClinicRole> roles, string permission);
}

public interface IActivityAuditPort
{
    Task RecordAsync(
        Guid? actorAccountId,
        string action,
        string resourceType,
        string resourceId,
        string outcome,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken cancellationToken);
}

public interface ITotpCodeProvider
{
    string GenerateSecretBase32();

    string GenerateCode(string secretBase32, DateTimeOffset utcNow);

    bool TryValidateCode(string secretBase32, string code, DateTimeOffset utcNow, out long matchedStep);

    string BuildOtpAuthUri(string issuer, string username, string secretBase32);
}

public interface IAccessAuthenticationPort
{
    Task<LoginResultDto> LoginAsync(
        LoginRequest request,
        string? existingSessionToken,
        CancellationToken cancellationToken);

    Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken);

    Task<SessionValidationResult> ValidateSessionAsync(
        string sessionToken,
        CancellationToken cancellationToken);

    Task<bool> VerifyStepUpMfaAsync(
        Guid accountId,
        string mfaCode,
        CancellationToken cancellationToken);
}

public interface IStaffAccountManagementPort
{
    Task<BootstrapCompletedDto> BootstrapInitialOwnerAsync(
        BootstrapOwnerRequest request,
        string? configuredBootstrapToken,
        CancellationToken cancellationToken);

    Task<CreatedStaffAccountDto> CreateAccountAsync(
        Guid actorAccountId,
        CreateStaffAccountRequest request,
        CancellationToken cancellationToken);

    Task DeactivateAccountAsync(
        Guid actorAccountId,
        Guid targetAccountId,
        string stepUpMfaCode,
        CancellationToken cancellationToken);

    Task UpdateRolesAsync(
        Guid actorAccountId,
        Guid targetAccountId,
        IReadOnlyCollection<ClinicRole> roles,
        string stepUpMfaCode,
        CancellationToken cancellationToken);

    Task<MfaResetResultDto> ResetMfaAsync(
        Guid actorAccountId,
        Guid targetAccountId,
        string stepUpMfaCode,
        CancellationToken cancellationToken);

    Task ChangePasswordAsync(
        Guid actorAccountId,
        string currentPassword,
        string newPassword,
        string stepUpMfaCode,
        CancellationToken cancellationToken);

    Task AdminResetPasswordAsync(
        Guid actorAccountId,
        Guid targetAccountId,
        string newPassword,
        string stepUpMfaCode,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<BookableDentistDto>> ListActiveDentistsAsync(CancellationToken cancellationToken);

    Task<StaffAccountSummaryDto?> GetAccountSummaryAsync(
        Guid accountId,
        CancellationToken cancellationToken);
}

public interface IDeviceRegistryPort
{
    Task<DeviceEnrollmentDto> RegisterDeviceAsync(
        Guid actorAccountId,
        RegisterDeviceRequest request,
        CancellationToken cancellationToken);

    Task BlockDeviceAsync(
        Guid actorAccountId,
        string deviceId,
        CancellationToken cancellationToken);

    Task<DeviceEnrollmentDto> ReactivateDeviceAsync(
        Guid actorAccountId,
        string deviceId,
        string stepUpMfaCode,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DeviceSummaryDto>> ListDevicesAsync(CancellationToken cancellationToken);
}
