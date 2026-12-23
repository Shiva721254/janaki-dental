using Janaki.Contracts;
using Microsoft.AspNetCore.Identity;

namespace Janaki.Modules.Access;

internal sealed class StaffAccountManagementService(
    IStaffAccountStore accountStore,
    ISessionStore sessionStore,
    IAuthorizationPort authorization,
    ITotpCodeProvider totpProvider,
    IAccessAuthenticationPort authentication,
    IPasswordHasher<StaffAccountRecord> passwordHasher,
    IActivityAuditPort audit,
    IClinicClock clock) : IStaffAccountManagementPort
{
    public async Task<CreatedStaffAccountDto> CreateAccountAsync(
        Guid? actorAccountId,
        CreateStaffAccountRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCreateRequest(request);
        var account = BuildNewAccount(request);
        await accountStore.CreateAsync(account, cancellationToken);
        var recoveryCodes = await IssueRecoveryCodesAsync(account.AccountId, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.create", "account", account.AccountId.ToString(), "allowed", cancellationToken);
        return new CreatedStaffAccountDto(account.AccountId, account.Username, account.DisplayName, account.TotpSecretBase32, recoveryCodes, account.Roles);
    }

    public async Task DeactivateAccountAsync(Guid actorAccountId, Guid targetAccountId, CancellationToken cancellationToken)
    {
        var account = await RequireAccountAsync(targetAccountId, cancellationToken);
        var updated = account with { IsActive = false, SecurityStamp = Guid.NewGuid().ToString("N") };
        await accountStore.UpdateAsync(updated, cancellationToken);
        await sessionStore.RevokeByAccountAsync(targetAccountId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.deactivate", "account", targetAccountId.ToString(), "allowed", cancellationToken);
    }

    public async Task UpdateRolesAsync(
        Guid actorAccountId,
        Guid targetAccountId,
        IReadOnlyCollection<ClinicRole> roles,
        string stepUpMfaCode,
        CancellationToken cancellationToken)
    {
        if (roles.Count == 0) throw new ArgumentException("At least one role is required.", nameof(roles));
        var mfaValid = await authentication.VerifyStepUpMfaAsync(actorAccountId, stepUpMfaCode, cancellationToken);
        if (!mfaValid) throw new UnauthorizedAccessException("step_up_mfa_required");
        var account = await RequireAccountAsync(targetAccountId, cancellationToken);
        await accountStore.ReplaceRolesAsync(targetAccountId, roles, cancellationToken);
        await accountStore.UpdateAsync(account with { SecurityStamp = Guid.NewGuid().ToString("N") }, cancellationToken);
        await sessionStore.RevokeByAccountAsync(targetAccountId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.roles_updated", "account", targetAccountId.ToString(), "allowed", cancellationToken);
    }

    public async Task<MfaResetResultDto> ResetMfaAsync(Guid actorAccountId, Guid targetAccountId, CancellationToken cancellationToken)
    {
        var account = await RequireAccountAsync(targetAccountId, cancellationToken);
        var newSecret = totpProvider.GenerateSecretBase32();
        var updated = account with { TotpSecretBase32 = newSecret, SecurityStamp = Guid.NewGuid().ToString("N") };
        await accountStore.UpdateAsync(updated, cancellationToken);
        await sessionStore.RevokeByAccountAsync(targetAccountId, clock.UtcNow, cancellationToken);
        var recoveryCodes = await IssueRecoveryCodesAsync(targetAccountId, cancellationToken);
        await audit.RecordAsync(actorAccountId, "account.mfa_reset", "account", targetAccountId.ToString(), "allowed", cancellationToken);
        return new MfaResetResultDto(targetAccountId, newSecret, recoveryCodes);
    }

    public async Task<StaffAccountSummaryDto?> GetAccountSummaryAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(accountId, cancellationToken);
        if (account is null) return null;
        var permissions = authorization.ResolvePermissions(account.Roles);
        return new StaffAccountSummaryDto(account.AccountId, account.Username, account.DisplayName, account.IsActive, account.Roles, permissions);
    }

    private StaffAccountRecord BuildNewAccount(CreateStaffAccountRequest request)
    {
        var draft = new StaffAccountRecord(
            Guid.NewGuid(), request.Username.Trim(), request.DisplayName.Trim(),
            string.Empty, Guid.NewGuid().ToString("N"), totpProvider.GenerateSecretBase32(),
            true, 0, null, request.Roles.Distinct().ToArray());
        var hash = passwordHasher.HashPassword(draft, request.InitialPassword);
        return draft with { PasswordHash = hash };
    }

    private async Task<IReadOnlyList<string>> IssueRecoveryCodesAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var rawCodes = OpaqueTokenGenerator.GenerateRecoveryCodes(6);
        var records = rawCodes
            .Select(code => new RecoveryCodeRecord(Guid.NewGuid(), accountId, OpaqueTokenGenerator.HashSecret(code), null))
            .ToArray();
        await accountStore.SaveRecoveryCodesAsync(accountId, records, cancellationToken);
        return rawCodes;
    }

    private async Task<StaffAccountRecord> RequireAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        await accountStore.FindByIdAsync(accountId, cancellationToken)
        ?? throw new KeyNotFoundException($"Account {accountId} not found.");

    private static void ValidateCreateRequest(CreateStaffAccountRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username)) throw new ArgumentException("Username is required.", nameof(request));
        if (request.Roles.Count == 0) throw new ArgumentException("At least one role is required.", nameof(request));
        var pwError = PasswordPolicyValidator.Validate(request.InitialPassword);
        if (pwError is not null) throw new ArgumentException(pwError, nameof(request));
    }
}
