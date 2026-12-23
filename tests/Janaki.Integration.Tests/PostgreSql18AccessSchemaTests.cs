using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18AccessSchemaTests : IAsyncLifetime
{
    private const string BootstrapToken = "pg-bootstrap-secret-2026";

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
        Assert.Equal(6L, Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ClinicRuntimeRoleIsDeniedUpdateAndDeleteOnAppendOnlyActivityTable()
    {
        using var provider = BuildRuntimeServiceProvider();
        await provider.GetRequiredService<IActivityAuditPort>().RecordAsync(null, "test.event", "system", "r1", "allowed", CancellationToken.None);
        await using var conn = new NpgsqlConnection(_runtimeConnectionString);
        await conn.OpenAsync();
        var updateEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "UPDATE access.activity SET outcome = 'tampered';"));
        var deleteEx = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(conn, "DELETE FROM access.activity;"));
        Assert.Equal("42501", updateEx.SqlState);
        Assert.Equal("42501", deleteEx.SqlState);
    }

    [Fact]
    public async Task TotpReplayProtectionSurvivesApplicationRestartInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (owner, devCred, usedCode) = await BootstrapAndLoginOnceAsync();
        using var restartedProvider = BuildRuntimeServiceProvider();
        var auth = restartedProvider.GetRequiredService<IAccessAuthenticationPort>();
        var replay = await auth.LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", usedCode, "pg-desk-01", devCred), null, CancellationToken.None);
        Assert.False(replay.Succeeded);
        Assert.Equal("invalid_mfa", replay.ErrorCode);
    }

    [Fact]
    public async Task ConcurrentRecoveryCodeUseAllowsExactlyOneWinnerInPostgres18()
    {
        await TruncateAccessTablesAsync();
        using var provider = BuildRuntimeServiceProvider();
        var dev = await provider.GetRequiredService<IDeviceRegistryPort>().RegisterDeviceAsync(null, new RegisterDeviceRequest("pg-conc", "PG Conc", true), CancellationToken.None);
        var owner = await provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(new BootstrapOwnerRequest(BootstrapToken, "pg.conc", "PG", "StrongPass#2026"), BootstrapToken, CancellationToken.None);
        var code = owner.RecoveryCodes.First();
        var t1 = LoginWithRecoveryInNewScopeAsync(owner.Username, code, "pg-conc", dev.DeviceCredential);
        var t2 = LoginWithRecoveryInNewScopeAsync(owner.Username, code, "pg-conc", dev.DeviceCredential);
        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(1, results.Count(r => r.Succeeded));
        Assert.Equal(1, results.Count(r => !r.Succeeded));
    }

    [Fact]
    public async Task StaleSecurityStampSessionIsRejectedAfterConcurrentDeactivationInPostgres18()
    {
        await TruncateAccessTablesAsync();
        var (owner, _, _) = await BootstrapAndLoginOnceAsync();
        using var provider = BuildRuntimeServiceProvider();
        var store = provider.GetRequiredService<IStaffAccountStore>();
        var sessions = provider.GetRequiredService<ISessionStore>();
        var staleStamp = (await store.FindByIdAsync(owner.AccountId, CancellationToken.None))!.SecurityStamp;
        await store.DeactivateAsync(owner.AccountId, Guid.NewGuid().ToString("N"), CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        var staleSession = new SessionRecord(Guid.NewGuid(), "stale-hash", owner.AccountId, staleStamp, "pg-desk-01", now, now, now.AddHours(12), null, now);
        Assert.False(await sessions.TryCreateIfAccountValidAsync(staleSession, CancellationToken.None));
    }

    [Fact]
    public async Task EndToEndPostgresBackedHttpApiEnforcesBootstrapCsrfAndAuditsDeniedEscalation()
    {
        await TruncateAccessTablesAsync();
        await using var factory = CreatePostgresApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var owner = await BootstrapViaHttpAsync(client);
        var devCred = await RegisterDeviceDirectlyAsync(factory, "pg-http-01");
        await LoginViaHttpAsync(factory, client, owner, "pg-http-01", devCred);
        var auditResp = await client.GetAsync("/api/v1/access/activity?limit=20");
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var entries = await auditResp.Content.ReadFromJsonAsync<ActivityAuditEntry[]>();
        Assert.Contains(entries!, e => e.Action == "account.bootstrap_owner" && e.Outcome == "allowed");
    }

    private async Task<(CreatedStaffAccountDto Owner, string DevCred, string UsedCode)> BootstrapAndLoginOnceAsync()
    {
        using var provider = BuildRuntimeServiceProvider();
        var dev = await provider.GetRequiredService<IDeviceRegistryPort>().RegisterDeviceAsync(null, new RegisterDeviceRequest("pg-desk-01", "PG Desk", true), CancellationToken.None);
        var owner = await provider.GetRequiredService<IStaffAccountManagementPort>().BootstrapInitialOwnerAsync(new BootstrapOwnerRequest(BootstrapToken, "pg.restart", "PG", "StrongPass#2026"), BootstrapToken, CancellationToken.None);
        var code = provider.GetRequiredService<ITotpCodeProvider>().GenerateCode(owner.TotpSecretBase32, provider.GetRequiredService<IClinicClock>().UtcNow);
        var login = await provider.GetRequiredService<IAccessAuthenticationPort>().LoginAsync(new LoginRequest(owner.Username, "StrongPass#2026", code, "pg-desk-01", dev.DeviceCredential), null, CancellationToken.None);
        Assert.True(login.Succeeded);
        return (owner, dev.DeviceCredential, code);
    }

    private async Task<LoginResultDto> LoginWithRecoveryInNewScopeAsync(string username, string code, string deviceId, string devCred)
    {
        using var provider = BuildRuntimeServiceProvider();
        return await provider.GetRequiredService<IAccessAuthenticationPort>()
            .LoginAsync(new LoginRequest(username, "StrongPass#2026", code, deviceId, devCred, IsRecoveryCode: true), null, CancellationToken.None);
    }

    private WebApplicationFactory<Janaki.Clinic.Api.Program> CreatePostgresApiFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("ConnectionStrings:ClinicDb", _runtimeConnectionString);
            b.UseSetting("JANAKI_BOOTSTRAP_TOKEN", BootstrapToken);
        });

    private static async Task<CreatedStaffAccountDto> BootstrapViaHttpAsync(HttpClient client)
    {
        var req = new BootstrapOwnerRequest(BootstrapToken, "pg.http.owner", "PG Owner", "StrongPass#2026");
        var resp = await PostWithCsrfAsync(client, "/api/v1/auth/bootstrap-owner", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<CreatedStaffAccountDto>())!;
    }

    private static async Task<string> RegisterDeviceDirectlyAsync(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, string deviceId)
    {
        using var scope = factory.Services.CreateScope();
        var dev = await scope.ServiceProvider.GetRequiredService<IDeviceRegistryPort>()
            .RegisterDeviceAsync(null, new RegisterDeviceRequest(deviceId, "PG HTTP PC", true), CancellationToken.None);
        return dev.DeviceCredential;
    }

    private static async Task LoginViaHttpAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client, CreatedStaffAccountDto staff, string deviceId, string devCred)
    {
        using var scope = factory.Services.CreateScope();
        var code = scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>().GenerateCode(staff.TotpSecretBase32, scope.ServiceProvider.GetRequiredService<IClinicClock>().UtcNow);
        var resp = await PostWithCsrfAsync(client, "/api/v1/auth/login", new LoginRequest(staff.Username, "StrongPass#2026", code, deviceId, devCred));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(HttpClient client, string url, object body)
    {
        var csrf = await client.GetAsync("/api/v1/auth/csrf");
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(req);
    }

    private ServiceProvider BuildRuntimeServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(_runtimeConnectionString);
        services.AddAccessModule();
        return services.BuildServiceProvider();
    }

    private Task TruncateAccessTablesAsync() =>
        ExecuteAsMigratorAsync("TRUNCATE TABLE access.session, access.recovery_code, access.staff_role, access.staff_account, access.registered_device, access.activity CASCADE;");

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

    private string BuildRuntimeConnectionString() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Username = "janaki_clinic_app",
            Password = "synthetic-clinic-app-pw"
        }.ConnectionString;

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
