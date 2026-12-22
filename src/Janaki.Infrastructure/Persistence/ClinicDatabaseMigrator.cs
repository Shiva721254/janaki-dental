using Npgsql;

namespace Janaki.Infrastructure.Persistence;

public sealed class ClinicDatabaseMigrator(string connectionString)
{
    public async Task ApplySqlAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
