using Janaki.Contracts;

namespace Janaki.Modules.Access;

// Candidate internal operation only. No controller, key material, completed enrollment, or release permission.
internal sealed class OfflineRecoveryEnrollmentIntentService(IAccessAuthenticationPort authentication, IOfflineRecoveryEligibilityPolicy eligibility,
    IOfflineRecoveryEnrollmentIntentStore store, IClinicTransactionScope transaction, IActivityAuditPort audit, IClinicClock clock) : IOfflineRecoveryEnrollmentIntentService
{
    public Task<OfflineRecoveryIntentResult> CreateAsync(string sessionToken, string partition, CancellationToken ct) =>
        transaction.ExecuteAsync(token => CreateIntentAsync(sessionToken, partition, token), ct);

    private async Task<OfflineRecoveryIntentResult> CreateIntentAsync(string token, string partition, CancellationToken ct)
    {
        var session = await authentication.ValidateSessionAsync(token, ct);
        var binding = new OfflineRecoveryBinding(Guid.NewGuid(), 1, session.AccountId ?? Guid.Empty, session.DeviceId ?? string.Empty, partition);
        var created = eligibility.CanBeginEnrollment(session, binding, clock.UtcNow) && await store.TryCreateAsync(binding, session, ct);
        await audit.RecordAsync(session.IsValid ? session.AccountId : null, "offline_recovery.intent", "recovery_intent",
            binding.RecordId.ToString("D"), created ? "created" : "denied", ct);
        return new(created, created ? binding.RecordId : null);
    }
}
