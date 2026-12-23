using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Janaki.Modules.Appointments;
using Janaki.Modules.Catalogue;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18CatalogueIntegrationTests : IAsyncLifetime
{
    private const string BootstrapToken = "catalogue-bootstrap-token-2026";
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
        await migrator.ApplySqlAsync(AccessSchemaMigration.UpSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSeparatedRolesSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AccessSchemaMigration.GrantRuntimeRoleSql, CancellationToken.None);
        await ApplyCatalogueMigrationAsync(migrator);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task ExactDecimalPricingAndPortLookupPersistInPostgres18()
    {
        await using var provider = BuildPostgresProvider();
        var actorId = Guid.NewGuid();
        var created = await CreateViaScopeAsync(provider, actorId, new CreateTreatmentRequest("scal-pg", "Ultrasonic Scaling", 30, 2750.50m));
        var updated = await UpdateViaScopeAsync(provider, actorId, created.Value!.TreatmentId, new UpdateTreatmentRequest("Deep Scaling", 45, 9999999999.99m, 1L));
        var summary = await FindSummaryViaScopeAsync(provider, actorId, created.Value.TreatmentId);
        Assert.Equal(CatalogueOperationStatus.Created, created.Status);
        Assert.Equal(2750.50m, created.Value.DefaultFeeNpr);
        Assert.Equal(9999999999.99m, updated.Value!.DefaultFeeNpr);
        Assert.Equal(9999999999.99m, summary!.DefaultFeeNpr);
    }

    [Fact]
    public async Task DeactivationHidesFromActiveListWhilePreservingHistoricalPortReference()
    {
        await using var provider = BuildPostgresProvider();
        var actorId = Guid.NewGuid();
        var created = await CreateViaScopeAsync(provider, actorId, new CreateTreatmentRequest("hist-pg", "Extraction", 30, 2000.00m));
        var id = created.Value!.TreatmentId;
        var deactivated = await DeactivateViaScopeAsync(provider, actorId, id, 1L);
        var activeOnly = await ListViaScopeAsync(provider, actorId, includeInactive: false);
        var historical = await FindSummaryViaScopeAsync(provider, actorId, id);
        Assert.False(deactivated.Value!.IsActive);
        Assert.DoesNotContain(activeOnly, t => t.TreatmentId == id);
        Assert.True(historical is not null && !historical.IsActive);
    }

    [Fact]
    public async Task ConcurrentDuplicateCodeInsertsYieldSingleWinnerAndAuditEntry()
    {
        await using var provider = BuildPostgresProvider();
        var actorId = Guid.NewGuid();
        var req = new CreateTreatmentRequest("RACE-CODE", "Race Treatment", 30, 1200.00m);
        var results = await Task.WhenAll(CreateViaScopeAsync(provider, actorId, req), CreateViaScopeAsync(provider, actorId, req));
        Assert.Equal(1, results.Count(r => r.Status == CatalogueOperationStatus.Created));
        Assert.Equal(1, results.Count(r => r.Status == CatalogueOperationStatus.Conflict && r.Error!.Code == "duplicate_code"));
        Assert.Equal(1L, await CountRowsAsync("SELECT count(*) FROM catalogue.treatment WHERE code = 'RACE-CODE';"));
        Assert.Equal(1L, await CountRowsAsync("SELECT count(*) FROM access.activity WHERE action = 'catalogue.treatment.create';"));
    }

    [Fact]
    public async Task ConcurrentCompareAndSwapUpdatesYieldSingleWinnerAndConcurrencyConflict()
    {
        await using var provider = BuildPostgresProvider();
        var actorId = Guid.NewGuid();
        var created = await CreateViaScopeAsync(provider, actorId, new CreateTreatmentRequest("CAS-01", "Initial Name", 30, 1500.00m));
        var id = created.Value!.TreatmentId;
        var results = await Task.WhenAll(
            UpdateViaScopeAsync(provider, actorId, id, new UpdateTreatmentRequest("Winner A", 40, 1600.00m, 1L)),
            UpdateViaScopeAsync(provider, actorId, id, new UpdateTreatmentRequest("Winner B", 50, 1700.00m, 1L)));
        Assert.Equal(1, results.Count(r => r.Status == CatalogueOperationStatus.Ok && r.Value!.RowVersion == 2L));
        Assert.Equal(1, results.Count(r => r.Status == CatalogueOperationStatus.Conflict && r.Error!.Code == "concurrency_conflict"));
    }

    [Fact]
    public async Task TransactionRollbackRevertsCatalogueInsertAndAuditAtomically()
    {
        await using var provider = BuildPostgresProvider();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() => ExecuteFailingCatalogueTransactionAsync(provider, id));
        Assert.Equal(0L, await CountRowsAsync("SELECT count(*) FROM catalogue.treatment WHERE code = 'ROLL-01';"));
        Assert.Equal(0L, await CountRowsAsync($"SELECT count(*) FROM access.activity WHERE resource_id = '{id:D}';"));
    }

    [Fact]
    public async Task ApiEnforcesDenyByDefaultAuthorizationAndNoStoreHeaders()
    {
        await using var factory = CreatePostgresApiFactory();
        await AssertUnauthenticatedDeniedWithNoStoreAsync(factory);
        using var ownerClient = CreateHttpsClient(factory);
        var boot = await BootstrapAndLoginOwnerAsync(factory, ownerClient);
        using var recClient = await CreateAndLoginRoleClientAsync(factory, ownerClient, boot, "rec.cat", ClinicRole.Receptionist);
        var writeResp = await SendWithCsrfAsync(recClient, HttpMethod.Post, "/api/v1/catalogue/treatments", new CreateTreatmentRequest("FORB-01", "Forbidden", 20, 500m));
        Assert.Equal(HttpStatusCode.Forbidden, writeResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await recClient.GetAsync("/api/v1/catalogue/treatments")).StatusCode);
    }

    [Fact]
    public async Task OwnerCanManageCatalogueLifecycleThroughApiWithCsrfAndAudit()
    {
        await using var factory = CreatePostgresApiFactory();
        using var ownerClient = CreateHttpsClient(factory);
        await BootstrapAndLoginOwnerAsync(factory, ownerClient);
        var req = new CreateTreatmentRequest("API-01", "Scaling", 30, 1500.25m);
        Assert.Equal(HttpStatusCode.BadRequest, (await ownerClient.PostAsJsonAsync("/api/v1/catalogue/treatments", req)).StatusCode);
        var created = await CreateViaApiAsync(ownerClient, req);
        var badPrecision = await SendWithCsrfAsync(ownerClient, HttpMethod.Put, $"/api/v1/catalogue/treatments/{created.TreatmentId}", new UpdateTreatmentRequest("Scaling", 30, 1500.125m, 1L));
        var deact = await SendWithCsrfAsync(ownerClient, HttpMethod.Post, $"/api/v1/catalogue/treatments/{created.TreatmentId}/deactivate", new TreatmentLifecycleRequest(1L));
        Assert.True(badPrecision.StatusCode == HttpStatusCode.BadRequest && deact.StatusCode == HttpStatusCode.OK);
        Assert.True(await CountRowsAsync($"SELECT count(*) FROM access.activity WHERE resource_id = '{created.TreatmentId:D}';") >= 2L);
    }

    private static async Task AssertUnauthenticatedDeniedWithNoStoreAsync(WebApplicationFactory<Janaki.Clinic.Api.Program> factory)
    {
        using var anonClient = CreateHttpsClient(factory);
        var unauth = await anonClient.GetAsync("/api/v1/catalogue/treatments");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
        Assert.Contains("no-store", unauth.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task ExecuteFailingCatalogueTransactionAsync(ServiceProvider provider, Guid id)
    {
        using var scope = provider.CreateScope();
        var tx = scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();
        var store = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueStore>();
        var audit = scope.ServiceProvider.GetRequiredService<IActivityAuditPort>();
        await tx.ExecuteAsync<int>(async ct =>
        {
            await store.TryInsertAsync(new TreatmentRecord(id, "ROLL-01", "Rollback Test", 30, 500.00m, true, 1L), ct);
            await audit.RecordAsync(Guid.NewGuid(), "catalogue.treatment.create", "catalogue.treatment", id.ToString("D"), "success", ct);
            throw new InvalidOperationException("Simulated failure.");
        }, CancellationToken.None);
    }

    private static async Task<TreatmentDetailDto> CreateViaApiAsync(HttpClient client, CreateTreatmentRequest req)
    {
        var resp = await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/catalogue/treatments", req);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<TreatmentDetailDto>())!;
    }

    private ServiceProvider BuildPostgresProvider()
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(RuntimeConnectionString(), allowInMemoryFallback: false);
        services.AddAccessModule();
        services.AddCatalogueModule();
        return services.BuildServiceProvider();
    }

    private WebApplicationFactory<Janaki.Clinic.Api.Program> CreatePostgresApiFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>()
            .WithWebHostBuilder(b => b
                .UseEnvironment("Production")
                .UseSetting("ConnectionStrings:ClinicDb", RuntimeConnectionString())
                .UseSetting("JANAKI_BOOTSTRAP_TOKEN", BootstrapToken)
                .UseSetting("JANAKI_ALLOW_INMEMORY_STORES", "false")
                .ConfigureServices(s => s.AddSingleton<IClinicClock>(new DeterministicCatalogueClock())));

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private static async Task<BootstrapCompletedDto> BootstrapAndLoginOwnerAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client)
    {
        var req = new BootstrapOwnerRequest(BootstrapToken, $"owner.{Guid.NewGuid():N}", "Owner", "StrongPass#2026", $"dev-{Guid.NewGuid():N}", "Desk", true);
        var resp = await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/bootstrap-owner", req);
        resp.EnsureSuccessStatusCode();
        var boot = (await resp.Content.ReadFromJsonAsync<BootstrapCompletedDto>())!;
        await LoginAsync(factory, client, boot.Owner, boot.InitialDevice);
        return boot;
    }

    private static async Task<HttpClient> CreateAndLoginRoleClientAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient ownerClient,
        BootstrapCompletedDto boot, string username, ClinicRole role)
    {
        var req = new CreateStaffAccountRequest(username, username, "StrongPass#2026", [role], GenerateTotp(factory, boot.Owner));
        var resp = await SendWithCsrfAsync(ownerClient, HttpMethod.Post, "/api/v1/access/accounts", req);
        resp.EnsureSuccessStatusCode();
        var staff = (await resp.Content.ReadFromJsonAsync<CreatedStaffAccountDto>())!;
        var client = CreateHttpsClient(factory);
        await LoginAsync(factory, client, staff, boot.InitialDevice);
        return client;
    }

    private static async Task LoginAsync(
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, HttpClient client,
        CreatedStaffAccountDto staff, DeviceEnrollmentDto device)
    {
        var req = new LoginRequest(staff.Username, "StrongPass#2026", GenerateTotp(factory, staff), device.DeviceId, device.DeviceCredential);
        var resp = await SendWithCsrfAsync(client, HttpMethod.Post, "/api/v1/auth/login", req);
        resp.EnsureSuccessStatusCode();
    }

    private static string GenerateTotp(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, CreatedStaffAccountDto staff)
    {
        using var scope = factory.Services.CreateScope();
        var totp = scope.ServiceProvider.GetRequiredService<ITotpCodeProvider>();
        var clock = (DeterministicCatalogueClock)scope.ServiceProvider.GetRequiredService<IClinicClock>();
        clock.AdvanceSeconds(35);
        return totp.GenerateCode(staff.TotpSecretBase32, clock.UtcNow);
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        var csrfResp = await client.GetAsync("/api/v1/auth/csrf");
        var doc = await JsonDocument.ParseAsync(await csrfResp.Content.ReadAsStreamAsync());
        using var req = new HttpRequestMessage(method, path);
        req.Headers.Add("X-CSRF-TOKEN", doc.RootElement.GetProperty("token").GetString()!);
        if (body is not null) req.Content = JsonContent.Create(body);
        return await client.SendAsync(req);
    }

    private static async Task<CatalogueOperationResult<TreatmentDetailDto>> CreateViaScopeAsync(
        ServiceProvider provider, Guid actorId, CreateTreatmentRequest request)
    {
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueApplicationPort>();
        return await port.CreateAsync(actorId, request, CancellationToken.None);
    }

    private static async Task<CatalogueOperationResult<TreatmentDetailDto>> UpdateViaScopeAsync(
        ServiceProvider provider, Guid actorId, Guid id, UpdateTreatmentRequest request)
    {
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueApplicationPort>();
        return await port.UpdateAsync(actorId, id, request, CancellationToken.None);
    }

    private static async Task<CatalogueOperationResult<TreatmentDetailDto>> DeactivateViaScopeAsync(
        ServiceProvider provider, Guid actorId, Guid id, long expectedRowVersion)
    {
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueApplicationPort>();
        return await port.DeactivateAsync(actorId, id, expectedRowVersion, CancellationToken.None);
    }

    private static async Task<IReadOnlyList<TreatmentDetailDto>> ListViaScopeAsync(
        ServiceProvider provider, Guid actorId, bool includeInactive)
    {
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueApplicationPort>();
        return await port.ListAsync(actorId, includeInactive, CancellationToken.None);
    }

    private static async Task<TreatmentSummaryDto?> FindSummaryViaScopeAsync(
        ServiceProvider provider, Guid actorId, Guid id)
    {
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<ITreatmentCataloguePort>();
        return await port.FindAsync(actorId, id, CancellationToken.None);
    }

    private async Task<long> CountRowsAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private string RuntimeConnectionString() => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "janaki_clinic_app",
        Password = "synthetic-clinic-app-pw"
    }.ConnectionString;

    private static async Task ApplyCatalogueMigrationAsync(ClinicDatabaseMigrator migrator)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln"))) dir = dir.Parent;
        var sqlPath = Path.Combine(dir!.FullName, "src", "Janaki.Modules.Catalogue", "Migrations", "0003_catalogue.sql");
        await migrator.ApplySqlAsync(await File.ReadAllTextAsync(sqlPath), CancellationToken.None);
    }

    private sealed class DeterministicCatalogueClock : IClinicClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public string ClinicTimeZoneId => "Asia/Kathmandu";

        public void AdvanceSeconds(int seconds) => UtcNow = UtcNow.AddSeconds(seconds);

        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }
}
