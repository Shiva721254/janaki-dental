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
        await migrator.ApplySqlAsync(AppointmentsSchemaMigration.InitialSchemaSql, CancellationToken.None);
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task OverlappingActiveReservationOnSameChairIsRejectedByPostgreSql18()
    {
        await InsertAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 1, offsetMinutes: 0));
        var overlap = SyntheticChairFixtures.ActiveSlot(chairNumber: 1, offsetMinutes: 15);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(overlap));
        Assert.Equal("23P01", ex.SqlState);
    }

    [Fact]
    public async Task AdjacentActiveReservationsOnSameChairArePermitted()
    {
        await InsertAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 2, offsetMinutes: 0));
        await InsertAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 2, offsetMinutes: 30));
        Assert.Equal(2, await CountChairRowsAsync(chairNumber: 2));
    }

    [Fact]
    public async Task OverlappingActiveReservationsOnDifferentChairsArePermitted()
    {
        await InsertAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 3, offsetMinutes: 60));
        await InsertAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 4, offsetMinutes: 60));
        Assert.Equal(1, await CountChairRowsAsync(chairNumber: 3));
        Assert.Equal(1, await CountChairRowsAsync(chairNumber: 4));
    }

    [Fact]
    public async Task InactiveCancelledReservationDoesNotBlockActiveReservation()
    {
        await InsertAsync(SyntheticChairFixtures.InactiveSlot(chairNumber: 5, offsetMinutes: 0));
        await InsertAsync(SyntheticChairFixtures.ActiveSlot(chairNumber: 5, offsetMinutes: 0));
        Assert.Equal(2, await CountChairRowsAsync(chairNumber: 5));
    }

    [Fact]
    public async Task ConcurrentTransactionsOnSameChairEnforceSingleWinner()
    {
        var first = SyntheticChairFixtures.ActiveSlot(chairNumber: 6, offsetMinutes: 0);
        var second = SyntheticChairFixtures.ActiveSlot(chairNumber: 6, offsetMinutes: 10);
        var results = await RunConcurrentInsertsAsync(first, second);
        Assert.Equal(1, results.Count(r => r == "committed"));
        Assert.Equal(1, results.Count(r => r == "23P01"));
    }

    [Fact]
    public async Task PublicWebsiteRoleCannotConnectToClinicDatabase()
    {
        await ProvisionIsolatedPublicDatabaseAsync();
        var badConn = BuildRoleConnectionString("janaki_clinic", "public_web_app", "synthetic-pub-pw");
        await using var conn = new NpgsqlConnection(badConn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => conn.OpenAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    private async Task InsertAsync(SyntheticReservationFixture slot)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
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
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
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
        catch (PostgresException ex) when (ex.SqlState == "23P01") { return ex.SqlState; }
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

    private async Task ProvisionIsolatedPublicDatabaseAsync()
    {
        const string sql = """
            REVOKE CONNECT ON DATABASE janaki_clinic FROM PUBLIC;
            CREATE ROLE public_web_app LOGIN PASSWORD 'synthetic-pub-pw';
            """;
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(sql, CancellationToken.None);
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
