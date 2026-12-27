using Janaki.Contracts;
using Npgsql;

namespace Janaki.Infrastructure.Persistence;

internal sealed class PostgresClinicTransactionScope(NpgsqlDataSource dataSource) : IClinicTransactionScope
{
    private NpgsqlTransaction? _transaction;
    private int _executing;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
            throw new InvalidOperationException("Nested or concurrent clinic transactions are not permitted.");
        try
        {
            return await RunAsync(operation, cancellationToken);
        }
        finally
        {
            _transaction = null;
            Interlocked.Exchange(ref _executing, 0);
        }
    }

    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        _transaction = transaction;
        var result = await operation(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    internal NpgsqlCommand CreateRequiredCommand(string sql)
    {
        var transaction = _transaction ?? throw new InvalidOperationException("An active clinic transaction is required.");
        return new NpgsqlCommand(sql, transaction.Connection, transaction);
    }

    public void RequireActive()
    {
        if (_transaction is null) throw new InvalidOperationException("An active clinic transaction is required.");
    }

    internal NpgsqlCommand CreateCommand(string sql) =>
        _transaction is null ? dataSource.CreateCommand(sql) : new NpgsqlCommand(sql, _transaction.Connection, _transaction);
}
