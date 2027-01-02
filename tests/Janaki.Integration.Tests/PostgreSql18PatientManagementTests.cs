using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Janaki.Modules.Appointments;
using Janaki.Modules.Patients;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18PatientManagementTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-test-only")
        .Build();

    private const string AssignmentSql = """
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
        await migrator.ApplySqlAsync(AccessSchemaMigration.UpSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AccessSchemaMigration.GrantRuntimeRoleSql, CancellationToken.None);
        await P03MigrationFixture.ApplyAsync(migrator);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task ReceptionCanCreateSearchUpdateAndDeactivateWithAuditing()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var patient = await CreateAcceptedAsync(patients, actor, Sample());
        Assert.Equal(patient.PatientId, Assert.Single(await patients.SearchAsync(actor, " ", CancellationToken.None)).PatientId);
        await AssertSearchAndUpdateAsync(patients, actor, patient);
        await AssertDeactivateAsync(patients, actor, patient.PatientId);
        await AssertRegistryAuditedAsync(scope.ServiceProvider, patient.PatientId);
    }

    private static async Task AssertSearchAndUpdateAsync(IPatientManagementPort patients, Guid actor, PatientDetailsDto patient)
    {
        Assert.Equal(patient.PatientId, Assert.Single(await patients.SearchAsync(actor, "980-1234567", CancellationToken.None)).PatientId);
        var update = new UpdatePatientRequest(1, Sample().Demographics with { FullName = "Changed Synthetic Name" });
        var result = await patients.UpdateAsync(actor, patient.PatientId, update, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.Equal(2L, result.Patient!.RowVersion);
        Assert.Equal("conflict", (await patients.UpdateAsync(actor, patient.PatientId, update, CancellationToken.None)).Outcome);
        Assert.Equal("Changed Synthetic Name", (await patients.GetAsync(actor, patient.PatientId, CancellationToken.None))!.FullName);
    }

    private static async Task AssertDeactivateAsync(IPatientManagementPort patients, Guid actor, Guid id)
    {
        var result = await patients.DeactivateAsync(actor, id, 2, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.False(result.Patient!.IsActive);
        Assert.Equal(3L, result.Patient.RowVersion);
        Assert.Equal("conflict", (await patients.DeactivateAsync(actor, id, 3, CancellationToken.None)).Outcome);
    }

    private static async Task AssertRegistryAuditedAsync(IServiceProvider provider, Guid id)
    {
        var entries = await provider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.Contains(entries, e => e.Action == "patient.create" && e.ResourceId == id.ToString());
        Assert.Contains(entries, e => e.Action == "patient.search");
        Assert.Contains(entries, e => e.Action == "patient.read" && e.ResourceId == id.ToString());
        Assert.Contains(entries, e => e.Action == "patient.update" && e.Outcome == "conflict");
        Assert.Contains(entries, e => e.Action == "patient.deactivate" && e.ResourceId == id.ToString());
        Assert.All(entries, e => Assert.DoesNotContain("Synthetic Patient", e.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task DuplicateWarningRequiresExplicitConfirmationAndPreservesUniqueClinicNumber()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Administrator);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var original = await CreateAcceptedAsync(patients, actor, Sample());
        await AssertDuplicateWarningAsync(patients, actor, original);
        Assert.Equal(2L, await CountPatientsAsync());
    }

    private static async Task AssertDuplicateWarningAsync(IPatientManagementPort patients, Guid actor, PatientDetailsDto original)
    {
        var request = Sample();
        var warning = await patients.CreateAsync(actor, request, CancellationToken.None);
        Assert.Equal("duplicate_warning", warning.Outcome);
        Assert.Contains(original.PatientId, warning.DuplicatePatientIds);
        var confirmed = await patients.CreateAsync(actor, request with { ConfirmDuplicate = true }, CancellationToken.None);
        Assert.Equal("accepted", confirmed.Outcome);
        var sameNumber = Sample() with { ClinicNumber = original.ClinicNumber, ConfirmDuplicate = true };
        Assert.Equal("conflict", (await patients.CreateAsync(actor, sameNumber, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task DentistReadsOnlyAssignedPatients()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var receptionist = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var dentist = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var assigned = await CreateAcceptedAsync(patients, receptionist, Sample());
        var other = await CreateAcceptedAsync(patients, receptionist, Sample() with { ConfirmDuplicate = true });
        await AssignAsync(assigned.PatientId, dentist);
        await AssertDentistRestrictionsAsync(patients, dentist, assigned.PatientId, other.PatientId);
    }

    [Theory]
    [InlineData("completed", true)]
    [InlineData("scheduled", true)]
    [InlineData("cancelled", false)]
    [InlineData("no_show", false)]
    public async Task DentistKeepsAccessAfterAVisitThatTookPlace(string status, bool allowed)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var receptionist = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var dentist = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var patient = await CreateAcceptedAsync(patients, receptionist, Sample());
        await AssignAsync(patient.PatientId, dentist, startsInHours: -24 * 400, status);
        Assert.Equal(allowed ? 1 : 0, (await patients.SearchAsync(dentist, "", CancellationToken.None)).Count);
    }

    private static async Task AssertDentistRestrictionsAsync(IPatientManagementPort patients, Guid dentist, Guid assigned, Guid other)
    {
        Assert.NotNull(await patients.GetAsync(dentist, assigned, CancellationToken.None));
        Assert.Single(await patients.SearchAsync(dentist, "Synthetic Patient", CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.GetAsync(dentist, other, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.CreateAsync(dentist, Sample(), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.DeactivateAsync(dentist, assigned, 1, CancellationToken.None));
    }

    [Theory]
    [InlineData(ClinicRole.DentalAssistant)]
    [InlineData(ClinicRole.Owner)]
    public async Task OtherRolesCannotReadOrWriteRegistry(ClinicRole role)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedStaffAsync(scope.ServiceProvider, role);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.GetAsync(actor, Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.SearchAsync(actor, "Synthetic Patient", CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.CreateAsync(actor, Sample(), CancellationToken.None));
    }

    [Fact]
    public async Task ConcurrentVersionedUpdatesHaveOneWinner()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var patient = await CreateAcceptedAsync(scope.ServiceProvider.GetRequiredService<IPatientManagementPort>(), actor, Sample());
        var results = await Task.WhenAll(UpdateInNewScopeAsync(provider, actor, patient.PatientId, "First Name"),
            UpdateInNewScopeAsync(provider, actor, patient.PatientId, "Second Name"));
        Assert.Single(results, r => r.Outcome == "accepted");
        Assert.Single(results, r => r.Outcome == "conflict");
    }

    [Fact]
    public async Task AuditFailureRollsBackPatientMutation()
    {
        using var provider = BuildProvider(failAudit: true);
        using var scope = provider.CreateScope();
        var actor = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => patients.CreateAsync(actor, Sample(), CancellationToken.None));
        Assert.Equal(0L, await CountPatientsAsync());
    }

    [Fact]
    public async Task MissingPatientReturnsNotFoundForAuthorizedOperations()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedStaffAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var id = Guid.NewGuid();
        Assert.Null(await patients.GetAsync(actor, id, CancellationToken.None));
        Assert.Equal("not_found", (await patients.UpdateAsync(actor, id, new UpdatePatientRequest(1, Sample().Demographics), CancellationToken.None)).Outcome);
        Assert.Equal("not_found", (await patients.DeactivateAsync(actor, id, 1, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task ReceptionistCreatesAndReadsPatientViaAuthenticatedCsrfProtectedApi()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var session = await SeedSessionAsync(scope.ServiceProvider);
        await using var factory = CreateApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"janaki_session={session}");
        var request = Sample();
        await AssertHttpCreateAsync(client, session, request);
        await AssertHttpReadAsync(client, request.PatientId);
    }

    private static async Task AssertHttpCreateAsync(HttpClient client, string session, CreatePatientRequest request)
    {
        var (token, cookie) = await GetCsrfAsync(client);
        using var msg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/patients") { Content = JsonContent.Create(request) };
        msg.Headers.Add("Cookie", $"janaki_session={session}; {cookie}");
        msg.Headers.Add("X-CSRF-TOKEN", token);
        using var response = await client.SendAsync(msg);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(string Token, string Cookie)> GetCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("janaki_csrf=", StringComparison.Ordinal)).Split(';')[0];
        return (json.RootElement.GetProperty("token").GetString()!, cookie);
    }

    private static async Task AssertHttpReadAsync(HttpClient client, Guid patientId)
    {
        using var response = await client.GetAsync($"/api/v1/patients/{patientId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        var dto = await response.Content.ReadFromJsonAsync<PatientDetailsDto>();
        Assert.Equal(patientId, dto!.PatientId);
    }

    private WebApplicationFactory<Janaki.Clinic.Api.Program> CreateApiFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:ClinicDb", RuntimeConnectionString());
        });

    private static async Task<string> SeedSessionAsync(IServiceProvider provider)
    {
        var actor = await SeedStaffAsync(provider, ClinicRole.Receptionist);
        var account = await provider.GetRequiredService<IStaffAccountStore>().FindByIdAsync(actor, CancellationToken.None);
        var deviceId = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        Assert.True(await provider.GetRequiredService<IDeviceStore>().TryCreateAsync(new RegisteredDeviceRecord(deviceId, "Synthetic", "synthetic", 1, true, false, now), CancellationToken.None));
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var session = new SessionRecord(Guid.NewGuid(), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))), actor, account!.SecurityStamp, deviceId, 1, now, now, now.AddHours(1), null, now);
        Assert.True(await provider.GetRequiredService<ISessionStore>().TryCreateIfAccountValidAsync(session, CancellationToken.None));
        return token;
    }

    private static async Task<PatientMutationResult> UpdateInNewScopeAsync(ServiceProvider provider, Guid actor, Guid id, string name)
    {
        using var scope = provider.CreateScope();
        var request = new UpdatePatientRequest(1, Sample().Demographics with { FullName = name });
        return await scope.ServiceProvider.GetRequiredService<IPatientManagementPort>().UpdateAsync(actor, id, request, CancellationToken.None);
    }

    private static async Task<PatientDetailsDto> CreateAcceptedAsync(IPatientManagementPort port, Guid actor, CreatePatientRequest request)
    {
        var result = await port.CreateAsync(actor, request, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        return result.Patient!;
    }

    private static CreatePatientRequest Sample() =>
        new(Guid.NewGuid(), $"JDC-{Guid.NewGuid():N}", new("Synthetic Patient", "9801234567", new DateOnly(2000, 1, 1), "Synthetic note"));

    private static async Task<Guid> SeedStaffAsync(IServiceProvider provider, ClinicRole role)
    {
        var id = Guid.NewGuid();
        var record = new StaffAccountRecord(id, $"synthetic-{id:N}", "Synthetic Staff", "not-a-login-hash",
            Guid.NewGuid().ToString(), "not-a-login-secret", -1, true, 0, null, [role]);
        await provider.GetRequiredService<IStaffAccountStore>().CreateAsync(record, [], CancellationToken.None);
        return id;
    }

    private ServiceProvider BuildProvider(bool failAudit = false)
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(RuntimeConnectionString());
        services.AddAccessModule();
        services.AddAppointmentsModule();
        services.AddPatientsModule();
        if (failAudit) services.AddScoped<IActivityAuditPort, FailingAudit>();
        return services.BuildServiceProvider();
    }

    private async Task AssignAsync(Guid patient, Guid dentist, int startsInHours = 1, string status = "scheduled")
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(AssignmentSql, connection);
        AddAssignmentParameters(cmd, patient, dentist, startsInHours);
        cmd.Parameters.AddWithValue("status", status);
        await cmd.ExecuteNonQueryAsync();
    }

    private static void AddAssignmentParameters(NpgsqlCommand cmd, Guid patient, Guid dentist, int startsInHours)
    {
        var start = DateTimeOffset.UtcNow.AddHours(startsInHours);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("patient", patient);
        cmd.Parameters.AddWithValue("dentist", dentist);
        cmd.Parameters.AddWithValue("start", start);
        cmd.Parameters.AddWithValue("end", start.AddMinutes(30));
    }

    private async Task<long> CountPatientsAsync()
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM patients.patient;", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private string RuntimeConnectionString() => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "janaki_clinic_app",
        Password = "synthetic-clinic-app-pw"
    }.ConnectionString;

    private sealed class FailingAudit : IActivityAuditPort
    {
        public Task RecordAsync(Guid? actorAccountId, string action, string resourceType, string resourceId, string outcome,
            CancellationToken cancellationToken) => Task.FromException(new InvalidOperationException("Synthetic audit failure."));
        public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            Task.FromException<IReadOnlyList<ActivityAuditEntry>>(new InvalidOperationException("Synthetic audit failure."));
    }
}
