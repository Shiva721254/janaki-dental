namespace Janaki.Contracts;

public interface IClinicTransactionScope
{
    // One sequential operation per DI scope. Do not nest or parallelize transaction callbacks.
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);
}
