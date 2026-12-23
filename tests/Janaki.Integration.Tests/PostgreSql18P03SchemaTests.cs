using System.Globalization;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Appointments;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18P03SchemaTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-test-only")
        .Build();

    private const string InsertAppointmentSql = """
        INSERT INTO appointments.appointment (appointment_id, patient_id, dentist_account_id, chair_number, start_utc, end_utc, status)
        VALUES (@id, @patient, @dentist, 1, @start, @end, @status);
        """;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AppointmentsSchemaMigration.InitialSchemaSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSeparatedRolesSql, CancellationToken.None);
        await ApplyP03MigrationsAsync(migrator);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task P03MigrationsAreRepeatableAndProvisionOnlyApprovedTables()
    {
        await ApplyP03MigrationsAsync(new ClinicDatabaseMigrator(_container.GetConnectionString()));
        const string sql = """
            SELECT count(*) FROM information_schema.tables
            WHERE (table_schema, table_name) IN (('patients','patient'), ('catalogue','treatment'), ('appointments','appointment'));
            """;
        Assert.Equal(3L, await ReadCountAsync(sql));
        Assert.Equal(0L, await ReadCountAsync("SELECT count(*) FROM information_schema.tables WHERE table_schema IN ('clinical', 'billing');"));
    }

    [Fact]
    public async Task RuntimeRoleCannotDeletePatientCatalogueOrAppointmentRecords()
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await AssertDeleteDeniedAsync(connection, "DELETE FROM patients.patient;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM catalogue.treatment;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM appointments.appointment;");
    }

    [Fact]
    public async Task ActualAppointmentTableRejectsOverlapAndAllowsAdjacentOrCancelledSlots()
    {
        var start = new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
        await InsertAppointmentAsync(start, "scheduled");
        var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertAppointmentAsync(start.AddMinutes(15), "scheduled"));
        Assert.Equal("23P01", ex.SqlState);
        await InsertAppointmentAsync(start.AddMinutes(30), "scheduled");
        await InsertAppointmentAsync(start, "cancelled");
        await InsertAppointmentAsync(start, "no_show");
        Assert.Equal(4L, await ReadCountAsync("SELECT count(*) FROM appointments.appointment;"));
    }

    private static async Task AssertDeleteDeniedAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    private async Task InsertAppointmentAsync(DateTimeOffset start, string status)
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(InsertAppointmentSql, connection);
        AddAppointmentParameters(command, start, status);
        await command.ExecuteNonQueryAsync();
    }

    private static void AddAppointmentParameters(NpgsqlCommand command, DateTimeOffset start, string status)
    {
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("patient", Guid.NewGuid());
        command.Parameters.AddWithValue("dentist", Guid.NewGuid());
        command.Parameters.AddWithValue("start", start);
        command.Parameters.AddWithValue("end", start.AddMinutes(30));
        command.Parameters.AddWithValue("status", status);
    }

    private async Task<long> ReadCountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private string RuntimeConnectionString() => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "janaki_clinic_app",
        Password = "synthetic-clinic-app-pw"
    }.ConnectionString;

    private static async Task ApplyP03MigrationsAsync(ClinicDatabaseMigrator migrator)
    {
        var root = LocateRepoRoot();
        await ApplyAsync(migrator, root, "Patients", "0003_patients.sql");
        await ApplyAsync(migrator, root, "Catalogue", "0003_catalogue.sql");
        await ApplyAsync(migrator, root, "Appointments", "0003_appointments.sql");
    }

    private static async Task ApplyAsync(ClinicDatabaseMigrator migrator, string root, string module, string file)
    {
        var path = Path.Combine(root, "src", $"Janaki.Modules.{module}", "Migrations", file);
        var sql = await File.ReadAllTextAsync(path);
        await migrator.ApplySqlAsync(sql, CancellationToken.None);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
