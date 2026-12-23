using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18AccessSchemaTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-migrator-pw")
        .Build();

    private string _runtimeConnectionString = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAsMigratorAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql);
        await ExecuteAsMigratorAsync(AccessSchemaMigration.UpSql);
        await ExecuteAsMigratorAsync(CreateRuntimeRoleSql);
        await ExecuteAsMigratorAsync(AccessSchemaMigration.GrantRuntimeRoleSql);
        _runtimeConnectionString = BuildRuntimeConnectionString();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task AccessMigrationIsRepeatableAndProvisionsAllAccessTables()
    {
        await ExecuteAsMigratorAsync(AccessSchemaMigration.UpSql);
        await ExecuteAsMigratorAsync(AccessSchemaMigration.GrantRuntimeRoleSql);
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'access';", conn);
        Assert.Equal(6L, Convert.ToInt64(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ClinicRuntimeRoleCanCreateAccountLoginAndAppendActivityAuditInPostgres18()
    {
        using var provider = BuildRuntimeServiceProvider();
        var devices = provider.GetRequiredService<IDeviceRegistryPort>();
        var accounts = provider.GetRequiredService<IStaffAccountManagementPort>();
        var auth = provider.GetRequiredService<IAccessAuthenticationPort>();
        var totp = provider.GetRequiredService<ITotpCodeProvider>();
        var clock = provider.GetRequiredService<IClinicClock>();
        await devices.RegisterDeviceAsync(null, new RegisterDeviceRequest("pg-desk-01", "PG Desk", true), CancellationToken.None);
        var staff = await accounts.CreateAccountAsync(null, new CreateStaffAccountRequest("pg.dentist", "Dr PG", "StrongPass#2026", [ClinicRole.Dentist]), CancellationToken.None);
        var login = await auth.LoginAsync(new LoginRequest("pg.dentist", "StrongPass#2026", totp.GenerateCode(staff.TotpSecretBase32, clock.UtcNow), "pg-desk-01"), null, CancellationToken.None);
        Assert.True(login.Succeeded);
    }

    [Fact]
    public async Task ClinicRuntimeRoleIsDeniedUpdateAndDeleteOnAppendOnlyActivityTable()
    {
        using var provider = BuildRuntimeServiceProvider();
        var audit = provider.GetRequiredService<IActivityAuditPort>();
        await audit.RecordAsync(null, "test.event", "system", "r1", "allowed", CancellationToken.None);
        await using var conn = new NpgsqlConnection(_runtimeConnectionString);
        await conn.OpenAsync();
        var updateEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "UPDATE access.activity SET outcome = 'tampered';"));
        var deleteEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "DELETE FROM access.activity;"));
        Assert.Equal("42501", updateEx.SqlState);
        Assert.Equal("42501", deleteEx.SqlState);
    }

    [Fact]
    public async Task BlockingDeviceInPostgres18ImmediatelyRevokesSessionsAndDeniesValidation()
    {
        using var provider = BuildRuntimeServiceProvider();
        var devices = provider.GetRequiredService<IDeviceRegistryPort>();
        var accounts = provider.GetRequiredService<IStaffAccountManagementPort>();
        var auth = provider.GetRequiredService<IAccessAuthenticationPort>();
        await devices.RegisterDeviceAsync(null, new RegisterDeviceRequest("pg-desk-02", "PG Desk 2", true), CancellationToken.None);
        var staff = await accounts.CreateAccountAsync(null, new CreateStaffAccountRequest("pg.rec", "Rec PG", "StrongPass#2026", [ClinicRole.Receptionist]), CancellationToken.None);
        var code = provider.GetRequiredService<ITotpCodeProvider>().GenerateCode(staff.TotpSecretBase32, provider.GetRequiredService<IClinicClock>().UtcNow);
        var login = await auth.LoginAsync(new LoginRequest("pg.rec", "StrongPass#2026", code, "pg-desk-02"), null, CancellationToken.None);
        await devices.BlockDeviceAsync(staff.AccountId, "pg-desk-02", CancellationToken.None);
        Assert.False((await auth.ValidateSessionAsync(login.SessionToken!, CancellationToken.None)).IsValid);
    }

    private ServiceProvider BuildRuntimeServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(_runtimeConnectionString);
        services.AddAccessModule();
        return services.BuildServiceProvider();
    }

    private async Task ExecuteAsMigratorAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await ExecuteAsync(conn, sql);
    }

    private static async Task ExecuteAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private string BuildRuntimeConnectionString()
    {
        var b = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Username = "janaki_clinic_app",
            Password = "synthetic-clinic-app-pw"
        };
        return b.ConnectionString;
    }

    private const string CreateRuntimeRoleSql = """
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
                CREATE ROLE janaki_clinic_app LOGIN PASSWORD 'synthetic-clinic-app-pw';
            END IF;
        END $$;
        GRANT CONNECT ON DATABASE janaki_clinic TO janaki_clinic_app;
        """;
}
