using System.Globalization;
using Janaki.Fixtures;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Appointments;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18ChairConstraintTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-test-only")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AppointmentsSchemaMigration.InitialSchemaSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSeparatedRolesSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionPublicDatabaseSql, CancellationToken.None);
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task CleanPostgreSql18ProvisionsAllSixApprovedClinicSchemas()
    {
        var schemas = await ReadClinicSchemasAsync();
        string[] expected = ["access", "appointments", "billing", "catalogue", "clinical", "patients"];
        Assert.Equal(expected, schemas);
    }

    [Fact]
    public async Task ClinicRuntimeRoleCannotExecuteSchemaMigrationsDdl()
    {
        var runtimeConn = BuildRoleConnectionString("janaki_clinic", "janaki_clinic_app", "synthetic-clinic-app-pw");
        await using var conn = new NpgsqlConnection(runtimeConn);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("CREATE TABLE patients.forbidden_ddl (id INT);", conn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    [Fact]
    public async Task PublicWebsiteRoleCannotConnectToClinicDatabase()
    {
        var badConn = BuildRoleConnectionString("janaki_clinic", "janaki_public_app", "synthetic-public-app-pw");
        await using var conn = new NpgsqlConnection(badConn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => conn.OpenAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    [Fact]
    public async Task ClinicRuntimeRoleCannotConnectToPublicDatabase()
    {
        var badConn = BuildRoleConnectionString("janaki_public", "janaki_clinic_app", "synthetic-clinic-app-pw");
        await using var conn = new NpgsqlConnection(badConn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => conn.OpenAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    [Fact]
    public async Task OverlappingActiveReservationOnSameChairIsRejectedByPostgreSql18()
    {
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 1, offsetMinutes: 0));
        var overlap = SyntheticChairFixtures.ActiveSlot(chairNumber: 1, offsetMinutes: 15);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertAsRuntimeRoleAsync(overlap));
        Assert.Equal("23P01", ex.SqlState);
    }

    [Fact]
    public async Task AdjacentActiveReservationsOnSameChairArePermitted()
    {
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 2, offsetMinutes: 0));
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 2, offsetMinutes: 30));
        Assert.Equal(2, await CountChairRowsAsync(chairNumber: 2));
    }

    [Fact]
    public async Task OverlappingActiveReservationsOnDifferentChairsArePermitted()
    {
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 3, offsetMinutes: 60));
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 4, offsetMinutes: 60));
        Assert.Equal(1, await CountChairRowsAsync(chairNumber: 3));
        Assert.Equal(1, await CountChairRowsAsync(chairNumber: 4));
    }

    [Fact]
    public async Task InactiveCancelledReservationDoesNotBlockActiveReservation()
    {
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.InactiveSlot(chairNumber: 5, offsetMinutes: 0));
        await InsertAsRuntimeRoleAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 5, offsetMinutes: 0));
        Assert.Equal(2, await CountChairRowsAsync(chairNumber: 5));
    }

    [Fact]
    public async Task ConcurrentTransactionsOnSameChairEnforceSingleWinner()
    {
        var first = SyntheticChairFixtures.ActiveSlot(chairNumber: 6, offsetMinutes: 0);
        var second = SyntheticChairFixtures.ActiveSlot(chairNumber: 6, offsetMinutes: 10);
        var results = await RunConcurrentInsertsAsync(first, second);
        Assert.Equal(1, results.Count(r => r == "committed"));
        Assert.Equal(1, results.Count(r => r is "23P01" or "40P01"));
        Assert.Equal(1, await CountChairRowsAsync(chairNumber: 6));
    }

    private async Task<string[]> ReadClinicSchemasAsync()
    {
        const string sql =
            "SELECT schema_name FROM information_schema.schemata WHERE schema_name IN ('patients','appointments','clinical','billing','catalogue','access') ORDER BY schema_name;";
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return await ReadStringColumnAsync(cmd);
    }

    private static async Task<string[]> ReadStringColumnAsync(NpgsqlCommand cmd)
    {
        var list = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(reader.GetString(0));
        }
        return [.. list];
    }

    private async Task InsertAsRuntimeRoleAsync(SyntheticReservationFixture slot)
    {
        var connStr = BuildRoleConnectionString("janaki_clinic", "janaki_clinic_app", "synthetic-clinic-app-pw");
        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync();
        await ExecuteInsertAsync(conn, slot);
    }

    private async Task<string[]> RunConcurrentInsertsAsync(
        SyntheticReservationFixture first, SyntheticReservationFixture second)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t1 = TryInsertInTransactionAsync(first, gate);
        var t2 = TryInsertInTransactionAsync(second, gate);
        gate.SetResult();
        return await Task.WhenAll(t1, t2);
    }

    private async Task<string> TryInsertInTransactionAsync(
        SyntheticReservationFixture slot, TaskCompletionSource gate)
    {
        await gate.Task;
        var connStr = BuildRoleConnectionString("janaki_clinic", "janaki_clinic_app", "synthetic-clinic-app-pw");
        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        return await CommitOrCaptureViolationAsync(conn, tx, slot);
    }

    private static async Task<string> CommitOrCaptureViolationAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, SyntheticReservationFixture slot)
    {
        try
        {
            await ExecuteInsertAsync(conn, slot, tx);
            await tx.CommitAsync();
            return "committed";
        }
        catch (PostgresException ex) when (ex.SqlState is "23P01" or "40P01") { return ex.SqlState; }
    }

    private static async Task ExecuteInsertAsync(
        NpgsqlConnection conn, SyntheticReservationFixture slot, NpgsqlTransaction? tx = null)
    {
        const string sql =
            "INSERT INTO appointments.chair_reservation (reservation_id, chair_number, start_utc, end_utc, is_active) VALUES (@id, @chair, @start, @end, @active);";
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        AddSlotParameters(cmd, slot);
        await cmd.ExecuteNonQueryAsync();
    }

    private static void AddSlotParameters(NpgsqlCommand cmd, SyntheticReservationFixture slot)
    {
        cmd.Parameters.AddWithValue("id", slot.ReservationId);
        cmd.Parameters.AddWithValue("chair", slot.ChairNumber);
        cmd.Parameters.AddWithValue("start", slot.StartUtc);
        cmd.Parameters.AddWithValue("end", slot.EndUtc);
        cmd.Parameters.AddWithValue("active", slot.IsActive);
    }

    private async Task<int> CountChairRowsAsync(int chairNumber)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        const string sql = "SELECT COUNT(*) FROM appointments.chair_reservation WHERE chair_number = @c;";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("c", chairNumber);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private string BuildRoleConnectionString(string database, string username, string password)
    {
        var builder = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = database,
            Username = username,
            Password = password
        };
        return builder.ConnectionString;
    }
}
