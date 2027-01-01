using System.Security.Cryptography;
using System.Text;
using Janaki.Contracts;
using Microsoft.AspNetCore.Identity;

namespace Janaki.Modules.Access;

internal sealed class StaffAccountManagementService(
    IStaffAccountStore accountStore,
    ISessionStore sessionStore,
    IAuthorizationPort authorization,
    ITotpCodeProvider totpProvider,
    ISecretProtector secretProtector,
    IAccessAuthenticationPort authentication,
    IPasswordHasher<StaffAccountRecord> passwordHasher,
    IActivityAuditPort audit,
    IClinicClock clock) : IStaffAccountManagementPort
{
    private const string TotpIssuer = "JanakiDental";

    public async Task<BootstrapCompletedDto> BootstrapInitialOwnerAsync(
        BootstrapOwnerRequest request,
        string? configuredBootstrapToken,
        CancellationToken cancellationToken)
    {
        await EnsureBootstrapTokenValidAsync(request.BootstrapToken, configuredBootstrapToken, cancellationToken);
        var createReq = new CreateStaffAccountRequest(request.Username, request.DisplayName, request.InitialPassword, [ClinicRole.Owner]);
        ValidateCreateRequest(createReq);
        if (string.IsNullOrWhiteSpace(request.InitialDeviceId)) throw new ArgumentException("InitialDeviceId is required.", nameof(request));
        return await ExecuteAtomicBootstrapAsync(request, createReq, cancellationToken);
    }

    public async Task<CreatedStaffAccountDto> CreateAccountAsync(
        Guid actorAccountId,
        CreateStaffAccountRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCreateRequest(request);
        var actor = await RequireAccountAsync(actorAccountId, cancellationToken);
        if (!RoleDelegationPolicy.CanCreateAccount(actor.Roles, request.Roles))
            await DenyAndThrowAsync(actorAccountId, "account.create", request.Username, "privilege_escalation", cancellationToken);
        await RequireStepUpMfaAsync(actorAccountId, "account.create", request.Username, request.StepUpMfaCode, cancellationToken);
        return await PersistNewAccountAsync(actorAccountId, request, cancellationToken);
    }

    public async Task DeactivateAccountAsync(
        Guid actorAccountId, Guid targetAccountId, string stepUpMfaCode, CancellationToken cancellationToken)
    {
        await AuthorizeLifecycleActionAsync(actorAccountId, targetAccountId, "account.deactivate", stepUpMfaCode, cancellationToken);
        await accountStore.DeactivateAsync(targetAccountId, Guid.NewGuid().ToString("N"), clock.UtcNow, cancellationToken);
        await sessionStore.RevokeByAccountAsync(targetAccountId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.deactivate", "account", targetAccountId.ToString(), "allowed", cancellationToken);
    }

    public async Task UpdateRolesAsync(
        Guid actorAccountId, Guid targetAccountId, IReadOnlyCollection<ClinicRole> roles, string stepUpMfaCode, CancellationToken cancellationToken)
    {
        if (roles.Count == 0) throw new ArgumentException("At least one role is required.", nameof(roles));
        var actor = await RequireAccountAsync(actorAccountId, cancellationToken);
        var target = await RequireAccountAsync(targetAccountId, cancellationToken);
        if (!RoleDelegationPolicy.CanModifyAccountRoles(actor.Roles, target.Roles, roles, actorAccountId == targetAccountId))
            await DenyAndThrowAsync(actorAccountId, "account.roles_updated", targetAccountId.ToString(), "privilege_escalation", cancellationToken);
        await RequireStepUpMfaAsync(actorAccountId, "account.roles_updated", targetAccountId.ToString(), stepUpMfaCode, cancellationToken);
        await accountStore.ReplaceRolesAsync(targetAccountId, roles, Guid.NewGuid().ToString("N"), clock.UtcNow, cancellationToken);
        await sessionStore.RevokeByAccountAsync(targetAccountId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.roles_updated", "account", targetAccountId.ToString(), "allowed", cancellationToken);
    }

    public async Task<MfaResetResultDto> ResetMfaAsync(
        Guid actorAccountId, Guid targetAccountId, string stepUpMfaCode, CancellationToken cancellationToken)
    {
        var target = await AuthorizeLifecycleActionAsync(actorAccountId, targetAccountId, "account.mfa_reset", stepUpMfaCode, cancellationToken);
        var rawSecret = totpProvider.GenerateSecretBase32();
        var (rawCodes, codeRecords) = GenerateRecoveryCodeSet(targetAccountId);
        await accountStore.ResetMfaAtomicAsync(targetAccountId, secretProtector.Protect(rawSecret), Guid.NewGuid().ToString("N"), codeRecords, clock.UtcNow, cancellationToken);
        await sessionStore.RevokeByAccountAsync(targetAccountId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.mfa_reset", "account", targetAccountId.ToString(), "allowed", cancellationToken);
        return new MfaResetResultDto(targetAccountId, rawSecret, totpProvider.BuildOtpAuthUri(TotpIssuer, target.Username, rawSecret), rawCodes);
    }

    public async Task ChangePasswordAsync(
        Guid actorAccountId, string currentPassword, string newPassword, string stepUpMfaCode, CancellationToken cancellationToken)
    {
        ValidatePasswordOrThrow(newPassword);
        var actor = await RequireAccountAsync(actorAccountId, cancellationToken);
        if (passwordHasher.VerifyHashedPassword(actor, actor.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            await DenyAndThrowAsync(actorAccountId, "account.password_changed", actorAccountId.ToString(), "invalid_current_password", cancellationToken);
        await RequireStepUpMfaAsync(actorAccountId, "account.password_changed", actorAccountId.ToString(), stepUpMfaCode, cancellationToken);
        await ApplyPasswordUpdateAsync(actorAccountId, actor, newPassword, "account.password_changed", cancellationToken);
    }

    public async Task AdminResetPasswordAsync(
        Guid actorAccountId, Guid targetAccountId, string newPassword, string stepUpMfaCode, CancellationToken cancellationToken)
    {
        ValidatePasswordOrThrow(newPassword);
        var target = await AuthorizeLifecycleActionAsync(actorAccountId, targetAccountId, "account.password_reset", stepUpMfaCode, cancellationToken);
        await ApplyPasswordUpdateAsync(actorAccountId, target, newPassword, "account.password_reset", cancellationToken);
    }

    public Task<IReadOnlyList<BookableDentistDto>> ListActiveDentistsAsync(CancellationToken cancellationToken) =>
        accountStore.ListActiveDentistsAsync(cancellationToken);

    public async Task<StaffAccountSummaryDto?> GetAccountSummaryAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(accountId, cancellationToken);
        if (account is null) return null;
        return new StaffAccountSummaryDto(account.AccountId, account.Username, account.DisplayName, account.IsActive, account.Roles, authorization.ResolvePermissions(account.Roles));
    }

    private async Task<BootstrapCompletedDto> ExecuteAtomicBootstrapAsync(
        BootstrapOwnerRequest request, CreateStaffAccountRequest createReq, CancellationToken ct)
    {
        var rawSecret = totpProvider.GenerateSecretBase32();
        var owner = BuildNewAccount(createReq, secretProtector.Protect(rawSecret));
        var (rawCodes, codeRecords) = GenerateRecoveryCodeSet(owner.AccountId);
        var rawDevCred = OpaqueTokenGenerator.GenerateSessionToken();
        var device = new RegisteredDeviceRecord(request.InitialDeviceId.Trim(), request.InitialDeviceLabel.Trim(), OpaqueTokenGenerator.HashSecret(rawDevCred), 1, request.InitialDeviceIsShared, false, clock.UtcNow);
        var auditEntry = new ActivityAuditEntry(Guid.NewGuid(), clock.UtcNow, owner.AccountId, owner.AccountId, "account.bootstrap_owner", "account", owner.AccountId.ToString(), "allowed");
        if (!await accountStore.TryBootstrapInitialOwnerAndDeviceAsync(owner, codeRecords, device, auditEntry, clock.UtcNow, ct))
            await DenyAndThrowAsync(null, "account.bootstrap_owner", "bootstrap", "bootstrap_already_completed", ct);
        return BuildBootstrapDto(owner, rawSecret, rawCodes, device, rawDevCred);
    }

    private BootstrapCompletedDto BuildBootstrapDto(
        StaffAccountRecord owner, string rawSecret, IReadOnlyList<string> rawCodes, RegisteredDeviceRecord device, string rawDevCred)
    {
        var ownerDto = new CreatedStaffAccountDto(owner.AccountId, owner.Username, owner.DisplayName, rawSecret, totpProvider.BuildOtpAuthUri(TotpIssuer, owner.Username, rawSecret), rawCodes, owner.Roles);
        var deviceDto = new DeviceEnrollmentDto(device.DeviceId, device.Label, device.IsSharedWorkstation, device.IsBlocked, rawDevCred);
        return new BootstrapCompletedDto(ownerDto, deviceDto);
    }

    private async Task ApplyPasswordUpdateAsync(
        Guid actorAccountId, StaffAccountRecord target, string newPassword, string action, CancellationToken ct)
    {
        var hash = passwordHasher.HashPassword(target, newPassword);
        await accountStore.UpdatePasswordAsync(target.AccountId, hash, Guid.NewGuid().ToString("N"), clock.UtcNow, ct);
        await sessionStore.RevokeByAccountAsync(target.AccountId, clock.UtcNow, ct);
        await audit.RecordAsync(actorAccountId, action, "account", target.AccountId.ToString(), "allowed", ct);
    }

    private async Task<StaffAccountRecord> AuthorizeLifecycleActionAsync(
        Guid actorAccountId, Guid targetAccountId, string action, string stepUpMfaCode, CancellationToken ct)
    {
        var actor = await RequireAccountAsync(actorAccountId, ct);
        var target = await RequireAccountAsync(targetAccountId, ct);
        if (!RoleDelegationPolicy.CanManageAccountLifecycle(actor.Roles, target.Roles, actorAccountId == targetAccountId))
            await DenyAndThrowAsync(actorAccountId, action, targetAccountId.ToString(), "privilege_escalation", ct);
        await RequireStepUpMfaAsync(actorAccountId, action, targetAccountId.ToString(), stepUpMfaCode, ct);
        return target;
    }

    private async Task<CreatedStaffAccountDto> PersistNewAccountAsync(
        Guid actorId, CreateStaffAccountRequest request, CancellationToken ct)
    {
        var rawSecret = totpProvider.GenerateSecretBase32();
        var account = BuildNewAccount(request, secretProtector.Protect(rawSecret));
        var (rawCodes, codeRecords) = GenerateRecoveryCodeSet(account.AccountId);
        await accountStore.CreateAsync(account, codeRecords, ct);
        await audit.RecordAsync(actorId, "account.create", "account", account.AccountId.ToString(), "allowed", ct);
        return new CreatedStaffAccountDto(account.AccountId, account.Username, account.DisplayName, rawSecret, totpProvider.BuildOtpAuthUri(TotpIssuer, account.Username, rawSecret), rawCodes, account.Roles);
    }

    private async Task EnsureBootstrapTokenValidAsync(string providedToken, string? configuredToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(configuredToken) || !FixedTimeEquals(providedToken, configuredToken))
            await DenyAndThrowAsync(null, "account.bootstrap_owner", "bootstrap", "invalid_bootstrap_token", ct);
    }

    private async Task RequireStepUpMfaAsync(Guid actorId, string action, string resourceId, string mfaCode, CancellationToken ct)
    {
        if (!await authentication.VerifyStepUpMfaAsync(actorId, mfaCode, ct))
            await DenyAndThrowAsync(actorId, action, resourceId, "step_up_mfa_required", ct);
    }

    private async Task DenyAndThrowAsync(Guid? actorId, string action, string resourceId, string reason, CancellationToken ct)
    {
        await audit.RecordAsync(actorId, action, "account", resourceId, $"denied:{reason}", ct);
        throw new UnauthorizedAccessException(reason);
    }

    private StaffAccountRecord BuildNewAccount(CreateStaffAccountRequest request, string protectedSecret)
    {
        var draft = new StaffAccountRecord(
            Guid.NewGuid(), request.Username.Trim(), request.DisplayName.Trim(),
            string.Empty, Guid.NewGuid().ToString("N"), protectedSecret, -1,
            true, 0, null, request.Roles.Distinct().ToArray());
        return draft with { PasswordHash = passwordHasher.HashPassword(draft, request.InitialPassword) };
    }

    private static (IReadOnlyList<string> Raw, RecoveryCodeRecord[] Records) GenerateRecoveryCodeSet(Guid accountId)
    {
        var rawCodes = OpaqueTokenGenerator.GenerateRecoveryCodes(6);
        var records = rawCodes
            .Select(code => new RecoveryCodeRecord(Guid.NewGuid(), accountId, OpaqueTokenGenerator.HashSecret(code), null))
            .ToArray();
        return (rawCodes, records);
    }

    private async Task<StaffAccountRecord> RequireAccountAsync(Guid accountId, CancellationToken ct) =>
        await accountStore.FindByIdAsync(accountId, ct) ?? throw new KeyNotFoundException($"Account {accountId} not found.");

    private static void ValidateCreateRequest(CreateStaffAccountRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username)) throw new ArgumentException("Username is required.", nameof(request));
        if (request.Roles.Count == 0) throw new ArgumentException("At least one role is required.", nameof(request));
        ValidatePasswordOrThrow(request.InitialPassword);
    }

    private static void ValidatePasswordOrThrow(string password)
    {
        var error = PasswordPolicyValidator.Validate(password);
        if (error is not null) throw new ArgumentException(error, nameof(password));
    }

    private static bool FixedTimeEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
