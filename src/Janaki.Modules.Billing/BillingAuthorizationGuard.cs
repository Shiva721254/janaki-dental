using Janaki.Contracts;

namespace Janaki.Modules.Billing;

internal sealed class BillingAuthorizationGuard(
    IStaffAccountStore accounts,
    IAuthorizationPort authorization,
    IAccessAuthenticationPort authentication,
    IActivityAuditPort audit)
{
    public async Task RequirePermissionAsync(
        Guid actorAccountId, string permission, string action, string resourceId, CancellationToken ct)
    {
        var actor = await accounts.FindByIdAsync(actorAccountId, ct);
        if (actor is { IsActive: true } && authorization.HasPermission(actor.Roles, permission))
        {
            return;
        }
        await DenyAsync(actorAccountId, action, resourceId, "denied", "billing_access_denied", ct);
    }

    public async Task RequireAnyPermissionAsync(
        Guid actorAccountId, string permA, string permB, string action, string resourceId, CancellationToken ct)
    {
        var actor = await accounts.FindByIdAsync(actorAccountId, ct);
        if (actor is { IsActive: true } && HasEither(actor.Roles, permA, permB))
        {
            return;
        }
        await DenyAsync(actorAccountId, action, resourceId, "denied", "billing_access_denied", ct);
    }

    public async Task RequireExportWithStepUpAsync(Guid actorAccountId, string stepUpMfaCode, CancellationToken ct)
    {
        await RequirePermissionAsync(actorAccountId, ClinicPermissions.ExportFull, "billing.export", "manifest", ct);
        if (string.IsNullOrWhiteSpace(stepUpMfaCode))
        {
            await DenyAsync(actorAccountId, "billing.export", "manifest", "mfa_denied", "step_up_mfa_required", ct);
        }
        var verified = await authentication.VerifyStepUpMfaAsync(actorAccountId, stepUpMfaCode, ct);
        if (!verified)
        {
            await DenyAsync(actorAccountId, "billing.export", "manifest", "mfa_denied", "step_up_mfa_required", ct);
        }
    }

    public Task AuditAsync(
        Guid actorAccountId, string action, string resourceType, string resourceId, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actorAccountId, action, resourceType, resourceId, outcome, ct);

    private bool HasEither(IReadOnlyCollection<ClinicRole> roles, string permA, string permB) =>
        authorization.HasPermission(roles, permA) || authorization.HasPermission(roles, permB);

    private async Task DenyAsync(
        Guid actorAccountId, string action, string resourceId, string outcome, string message, CancellationToken ct)
    {
        await audit.RecordAsync(actorAccountId, action, "billing", resourceId, outcome, ct);
        throw new UnauthorizedAccessException(message);
    }
}
