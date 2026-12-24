using Janaki.Contracts;

namespace Janaki.Infrastructure.Security;

// Deliberately unavailable in every environment until a separately reviewed provider is configured.
internal sealed class UnavailableOfflineRecoveryEscrowProvider : IOfflineRecoveryEscrowProvider
{
    public Task<OfflineRecoveryWrappingKeyDescriptor> GetEnrollmentWrappingKeyAsync(CancellationToken ct) =>
        Task.FromException<OfflineRecoveryWrappingKeyDescriptor>(new OfflineRecoveryProviderUnavailableException());

    public Task<OfflineRecoveryRecipientEnvelope> RewrapAsync(OfflineRecoveryRewrapRequest request, CancellationToken ct) =>
        Task.FromException<OfflineRecoveryRecipientEnvelope>(new OfflineRecoveryProviderUnavailableException());
}
