namespace Janaki.Contracts;

public interface IClinicTransactionScope
{
    // One sequential operation per DI scope. Do not nest or parallelize transaction callbacks.
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);

    // Explicit transaction participants must never perform work outside the coordinator's transaction.
    void RequireActive() => throw new InvalidOperationException("An active clinic transaction is required.");
}
