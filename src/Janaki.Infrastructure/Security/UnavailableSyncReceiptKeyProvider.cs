using Janaki.Contracts;

namespace Janaki.Infrastructure.Security;

internal sealed class UnavailableSyncReceiptKeyProvider : ISyncReceiptKeyProvider
{
    public Task<ISyncReceiptSigningKey> GetActiveAsync(CancellationToken cancellationToken) =>
        Task.FromException<ISyncReceiptSigningKey>(new SyncReceiptProviderUnavailableException());

    public Task<IReadOnlyList<SyncReceiptVerificationKey>> GetVerificationKeysAsync(CancellationToken cancellationToken) =>
        Task.FromException<IReadOnlyList<SyncReceiptVerificationKey>>(new SyncReceiptProviderUnavailableException());
}
