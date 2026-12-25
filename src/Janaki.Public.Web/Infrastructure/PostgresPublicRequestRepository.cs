using Janaki.Public.Web.Application;
using Janaki.Public.Web.Domain;
using Npgsql;

namespace Janaki.Public.Web.Infrastructure;

internal sealed class PostgresPublicRequestRepository(NpgsqlDataSource dataSource) : IPublicRequestRepository, IDisposable
{
    private const string InsertSql = """
        INSERT INTO public_web.synthetic_request (request_id,treatment,preferred_date,contact,on_behalf)
        VALUES (@id,@treatment,@date,@contact,@behalf)
        ON CONFLICT (request_id) DO NOTHING;
        """;
    private const string CompareSql = """
        SELECT treatment=@treatment AND preferred_date=@date AND contact=@contact AND on_behalf=@behalf
        FROM public_web.synthetic_request WHERE request_id=@id;
        """;

    public bool IsAvailable => true;

    public void Dispose() => dataSource.Dispose();

    public async Task<RequestOutcome> StoreAsync(SyntheticRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            return await StoreOrCompareAsync(connection, request, cancellationToken);
        }
        catch (NpgsqlException)
        {
            return RequestOutcome.Unavailable;
        }
    }

    private static async Task<RequestOutcome> StoreOrCompareAsync(NpgsqlConnection connection,
        SyntheticRequest request, CancellationToken cancellationToken)
    {
        await using var insert = CreateCommand(connection, InsertSql, request);
        if (await insert.ExecuteNonQueryAsync(cancellationToken) == 1)
            return RequestOutcome.Received;
        await using var compare = CreateCommand(connection, CompareSql, request);
        return await compare.ExecuteScalarAsync(cancellationToken) is true ? RequestOutcome.Replayed : RequestOutcome.Conflict;
    }

    private static NpgsqlCommand CreateCommand(NpgsqlConnection connection, string sql, SyntheticRequest request)
    {
        var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", request.RequestId);
        command.Parameters.AddWithValue("treatment", request.Treatment);
        command.Parameters.AddWithValue("date", request.PreferredDate);
        command.Parameters.AddWithValue("contact", request.Contact);
        command.Parameters.AddWithValue("behalf", request.OnBehalf);
        return command;
    }
}
