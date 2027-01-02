using Janaki.Contracts;

namespace Janaki.Integration.Tests;

// The in-memory stores have no transactions; PostgreSql18BillingConcurrencyTests covers the real one.
internal sealed class InMemoryTestTransaction : IClinicTransactionScope
{
    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => operation(cancellationToken);
}
