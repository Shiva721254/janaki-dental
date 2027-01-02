using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    private sealed record BookingSetup(Guid Reception, Guid Administrator, Guid Dentist, Guid Patient, Guid Treatment);

    [Fact]
    public async Task AppointmentServiceCreatesReschedulesAndCancelsWithPatientAndAppointmentAudit()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = BookingRequest(setup);
        var service = AppointmentService(scope);
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, request, CancellationToken.None)).Outcome);
        await AssertLifecycleAsync(service, setup, request);
        await AssertAppointmentAuditsAsync(scope.ServiceProvider, setup, request.AppointmentId);
    }

    private static async Task AssertLifecycleAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest request)
    {
        var reschedule = new RescheduleAppointmentRequest(1, request.Slot with { ChairNumber = 2 });
        var updated = await service.RescheduleAsync(setup.Reception, request.AppointmentId, reschedule, CancellationToken.None);
        Assert.Equal("accepted", updated.Outcome);
        Assert.Equal(2L, updated.Appointment!.RowVersion);
        Assert.Equal("version_or_lifecycle_conflict", (await service.RescheduleAsync(setup.Reception, request.AppointmentId, reschedule, CancellationToken.None)).Outcome);
        var cancelled = await service.ChangeStatusAsync(setup.Reception, request.AppointmentId, new(2, AppointmentStatus.Cancelled), CancellationToken.None);
        Assert.Equal(AppointmentStatus.Cancelled, cancelled.Appointment!.Status);
        Assert.Equal(3L, (await service.GetAsync(setup.Reception, request.AppointmentId, CancellationToken.None))!.RowVersion);
        Assert.Single(await service.ListDayAsync(setup.Reception, new DateOnly(2026, 12, 24), CancellationToken.None));
    }

    private static async Task AssertAppointmentAuditsAsync(IServiceProvider provider, BookingSetup setup, Guid id)
    {
        var entries = await provider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.Contains(entries, e => e.Action == "patient.read" && e.ResourceId == setup.Patient.ToString("D"));
        Assert.Contains(entries, e => e.Action == "appointment.create" && e.ResourceId == id.ToString("D"));
        Assert.Contains(entries, e => e.Action == "appointment.reschedule" && e.Outcome == "accepted");
        Assert.Contains(entries, e => e.Action == "appointment.cancelled" && e.Outcome == "accepted");
        Assert.Contains(entries, e => e.Action == "appointment.read" && e.ResourceId == id.ToString("D"));
        Assert.All(entries, e => Assert.DoesNotContain("Synthetic Patient", e.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidAndInactiveReferencesCannotBeBooked()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var service = AppointmentService(scope);
        await AssertInvalidReferencesAsync(service, setup);
        await AssertInactiveTreatmentAsync(scope, setup);
        await AssertInactivePatientAsync(scope, setup);
    }

    private static async Task AssertInvalidReferencesAsync(IAppointmentManagementPort service, BookingSetup setup)
    {
        var request = BookingRequest(setup);
        Assert.Equal("invalid_patient", (await service.CreateAsync(setup.Reception, request with { PatientId = Guid.NewGuid() }, CancellationToken.None)).Outcome);
        Assert.Equal("invalid_dentist", (await service.CreateAsync(setup.Reception, request with { Slot = request.Slot with { DentistAccountId = setup.Administrator } }, CancellationToken.None)).Outcome);
        Assert.Equal("invalid_treatment", (await service.CreateAsync(setup.Reception, request with { Slot = request.Slot with { TreatmentId = Guid.NewGuid() } }, CancellationToken.None)).Outcome);
    }

    private static async Task AssertInactiveTreatmentAsync(IServiceScope scope, BookingSetup setup)
    {
        var catalogue = scope.ServiceProvider.GetRequiredService<ITreatmentCatalogueApplicationPort>();
        var result = await catalogue.DeactivateAsync(setup.Administrator, setup.Treatment, 1, CancellationToken.None);
        Assert.Equal(CatalogueOperationStatus.Ok, result.Status);
        Assert.Equal("invalid_treatment", (await AppointmentService(scope).CreateAsync(setup.Reception, BookingRequest(setup), CancellationToken.None)).Outcome);
    }

    private static async Task AssertInactivePatientAsync(IServiceScope scope, BookingSetup setup)
    {
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var result = await patients.DeactivateAsync(setup.Reception, setup.Patient, 1, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.Equal("invalid_patient", (await AppointmentService(scope).CreateAsync(setup.Reception, BookingRequest(setup), CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task DentistReadsOnlyOwnAppointmentsAndCannotSchedule()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var otherDentist = await SeedAccountAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var own = BookingRequest(setup);
        var other = BookingRequest(setup) with { Slot = own.Slot with { DentistAccountId = otherDentist, ChairNumber = 2 } };
        await CreateTwoAsync(AppointmentService(scope), setup.Reception, own, other);
        await AssertDentistAccessAsync(AppointmentService(scope), setup, own, other);
    }

    [Fact]
    public async Task ReceptionListsDentistsForBookingButDentistCannot()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var service = AppointmentService(scope);
        Assert.Contains(await service.ListBookableDentistsAsync(setup.Reception, CancellationToken.None), d => d.AccountId == setup.Dentist);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ListBookableDentistsAsync(setup.Dentist, CancellationToken.None));
    }

    private static async Task CreateTwoAsync(IAppointmentManagementPort service, Guid actor, CreateAppointmentRequest first, CreateAppointmentRequest second)
    {
        Assert.Equal("accepted", (await service.CreateAsync(actor, first, CancellationToken.None)).Outcome);
        Assert.Equal("accepted", (await service.CreateAsync(actor, second, CancellationToken.None)).Outcome);
    }

    private static async Task AssertDentistAccessAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest own, CreateAppointmentRequest other)
    {
        Assert.NotNull(await service.GetAsync(setup.Dentist, own.AppointmentId, CancellationToken.None));
        Assert.Equal(own.AppointmentId, Assert.Single(await service.ListDayAsync(setup.Dentist, new DateOnly(2026, 12, 24), CancellationToken.None)).AppointmentId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(setup.Dentist, other.AppointmentId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAsync(setup.Dentist, own, CancellationToken.None));
    }

    [Theory]
    [InlineData(ClinicRole.Owner)]
    [InlineData(ClinicRole.DentalAssistant)]
    public async Task ReadOnlyRolesAndInactiveStaffCannotWriteAppointments(ClinicRole role)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var actor = await SeedAccountAsync(scope.ServiceProvider, role);
        var service = AppointmentService(scope);
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeStatusAsync(actor, id, new(1, AppointmentStatus.Cancelled), CancellationToken.None));
        await DeactivateStaffAsync(scope.ServiceProvider, actor);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(actor, id, CancellationToken.None));
    }

    [Fact]
    public async Task MissingRecordsAndUnknownActorsReturnSafeOutcomes()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var id = Guid.NewGuid();
        var service = AppointmentService(scope);
        Assert.Null(await service.GetAsync(setup.Reception, id, CancellationToken.None));
        Assert.Equal("not_found", (await service.RescheduleAsync(setup.Reception, id, new(1, BookingRequest(setup).Slot), CancellationToken.None)).Outcome);
        Assert.Equal("not_found", (await service.ChangeStatusAsync(setup.Reception, id, new(1, AppointmentStatus.Cancelled), CancellationToken.None)).Outcome);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(Guid.Empty, id, CancellationToken.None));
    }

    [Fact]
    public async Task ServiceReturnsChairConflictAndAuditsRejectedBooking()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = BookingRequest(setup);
        var service = AppointmentService(scope);
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, request, CancellationToken.None)).Outcome);
        var rejected = BookingRequest(setup);
        await AssertChairConflictAsync(service, setup.Reception, rejected);
        Assert.Contains(await scope.ServiceProvider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None), e => e.ResourceId == rejected.AppointmentId.ToString("D") && e.Outcome == "chair_conflict");
    }

    private static async Task AssertChairConflictAsync(IAppointmentManagementPort service, Guid actor, CreateAppointmentRequest rejected)
    {
        var result = await service.CreateAsync(actor, rejected, CancellationToken.None);
        Assert.Equal("chair_conflict", result.Outcome);
        Assert.Null(result.Appointment);
        Assert.Equal(rejected.Slot.ChairNumber, result.ChairConflict!.ChairNumber);
        Assert.Equal(rejected.Slot.StartUtc, result.ChairConflict.StartUtc);
        Assert.Equal(rejected.Slot.EndUtc, result.ChairConflict.EndUtc);
    }

    [Fact]
    public async Task FailingAppointmentAuditRollsBackBookingAndPatientReadAudit()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = BookingRequest(setup);
        using var failing = BuildProvider(failAppointmentAudit: true);
        using var failingScope = failing.CreateScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() => AppointmentService(failingScope).CreateAsync(setup.Reception, request, CancellationToken.None));
        Assert.Null(await Repository(scope).FindAsync(request.AppointmentId, CancellationToken.None));
        Assert.DoesNotContain(await scope.ServiceProvider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None), e => e.Action == "patient.read");
    }

    [Fact]
    public async Task BookingReferenceLookupsRequireTransaction()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var patients = scope.ServiceProvider.GetRequiredService<IPatientSummaryPort>();
        var catalogue = scope.ServiceProvider.GetRequiredService<ITreatmentCataloguePort>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => patients.FindForBookingAsync(setup.Reception, setup.Patient, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalogue.FindForBookingAsync(setup.Reception, setup.Treatment, CancellationToken.None));
    }

    [Fact]
    public async Task BookingReferenceLocksPreventConcurrentDeactivationUntilTransactionCompletes()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        await Transaction(scope).ExecuteAsync(ct => AssertReferenceLocksAsync(scope.ServiceProvider, setup, ct), CancellationToken.None);
        Assert.Equal("accepted", (await scope.ServiceProvider.GetRequiredService<IPatientManagementPort>().DeactivateAsync(setup.Reception, setup.Patient, 1, CancellationToken.None)).Outcome);
    }

    private async Task<bool> AssertReferenceLocksAsync(IServiceProvider provider, BookingSetup setup, CancellationToken ct)
    {
        Assert.NotNull(await provider.GetRequiredService<IPatientSummaryPort>().FindForBookingAsync(setup.Reception, setup.Patient, ct));
        Assert.NotNull(await provider.GetRequiredService<ITreatmentCataloguePort>().FindForBookingAsync(setup.Reception, setup.Treatment, ct));
        await AssertDeactivationBlockedAsync("UPDATE patients.patient SET is_active=FALSE WHERE patient_id=@id;", setup.Patient, ct);
        await AssertDeactivationBlockedAsync("UPDATE catalogue.treatment SET is_active=FALSE WHERE treatment_id=@id;", setup.Treatment, ct);
        return true;
    }

    private async Task AssertDeactivationBlockedAsync(string sql, Guid id, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var timeout = new NpgsqlCommand("SET LOCAL lock_timeout='200ms';", connection, transaction);
        await timeout.ExecuteNonQueryAsync(ct);
        await using var update = new NpgsqlCommand(sql, connection, transaction);
        update.Parameters.AddWithValue("id", id);
        var exception = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, exception.SqlState);
    }

    [Fact]
    public async Task InactiveDentistIsRejectedAndOptionalTreatmentIsAllowed()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var service = AppointmentService(scope);
        var request = BookingRequest(setup);
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, request with { Slot = request.Slot with { TreatmentId = null } }, CancellationToken.None)).Outcome);
        await DeactivateStaffAsync(scope.ServiceProvider, setup.Dentist);
        Assert.Equal("invalid_dentist", (await service.CreateAsync(setup.Reception, BookingRequest(setup), CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task AppointmentApiRequiresCsrfAndReturnsSafeChairConflict()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var token = await SeedApiSessionAsync(scope.ServiceProvider, setup.Reception);
        await using var factory = CreateAppointmentApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"janaki_session={token}");
        await AssertApiBookingAsync(client, token, BookingRequest(setup));
        await AssertApiConflictAsync(client, token, BookingRequest(setup));
    }

    private static async Task AssertApiBookingAsync(HttpClient client, string session, CreateAppointmentRequest request)
    {
        using var denied = await client.PostAsJsonAsync("/api/v1/appointments", request);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        using var response = await PostAppointmentAsync(client, session, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        using var read = await client.GetAsync($"/api/v1/appointments/{request.AppointmentId}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(request.AppointmentId, (await read.Content.ReadFromJsonAsync<AppointmentDto>())!.AppointmentId);
    }

    private static async Task AssertApiConflictAsync(HttpClient client, string session, CreateAppointmentRequest request)
    {
        using var response = await PostAppointmentAsync(client, session, request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("chair_conflict", json.RootElement.GetProperty("error").GetString());
        Assert.Equal(request.Slot.ChairNumber, json.RootElement.GetProperty("chairConflict").GetProperty("chairNumber").GetInt32());
        Assert.DoesNotContain("patientId", json.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<HttpResponseMessage> PostAppointmentAsync(HttpClient client, string session, CreateAppointmentRequest request)
    {
        var (token, cookie) = await GetAppointmentCsrfAsync(client);
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/appointments") { Content = JsonContent.Create(request) };
        message.Headers.Add("Cookie", $"janaki_session={session}; {cookie}");
        message.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(message);
    }

    private static async Task<(string Token, string Cookie)> GetAppointmentCsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var cookie = response.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("janaki_csrf=", StringComparison.Ordinal)).Split(';')[0];
        return (json.RootElement.GetProperty("token").GetString()!, cookie);
    }

    private WebApplicationFactory<Janaki.Clinic.Api.Program> CreateAppointmentApiFactory() =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:ClinicDb", RuntimeConnectionString());
        });

    private static async Task<string> SeedApiSessionAsync(IServiceProvider provider, Guid actor)
    {
        var account = await provider.GetRequiredService<IStaffAccountStore>().FindByIdAsync(actor, CancellationToken.None);
        var deviceId = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        Assert.True(await provider.GetRequiredService<IDeviceStore>().TryCreateAsync(new RegisteredDeviceRecord(deviceId, "Synthetic", "synthetic", 1, true, false, now), CancellationToken.None));
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var session = new SessionRecord(Guid.NewGuid(), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))), actor, account!.SecurityStamp, deviceId, 1, now, now, now.AddHours(1), null, now);
        Assert.True(await provider.GetRequiredService<ISessionStore>().TryCreateIfAccountValidAsync(session, CancellationToken.None));
        return token;
    }

    private static async Task<BookingSetup> SeedBookingAsync(IServiceProvider provider)
    {
        var reception = await SeedAccountAsync(provider, ClinicRole.Receptionist);
        var admin = await SeedAccountAsync(provider, ClinicRole.Administrator);
        var dentist = await SeedAccountAsync(provider, ClinicRole.Dentist);
        var patient = await SeedPatientAsync(provider, reception);
        var treatment = await SeedTreatmentAsync(provider, admin);
        return new(reception, admin, dentist, patient, treatment);
    }

    private static async Task<Guid> SeedAccountAsync(IServiceProvider provider, ClinicRole role)
    {
        var id = Guid.NewGuid();
        var record = new StaffAccountRecord(id, $"synthetic-{id:N}", "Synthetic Staff", "not-a-login-hash",
            Guid.NewGuid().ToString(), "not-a-login-secret", -1, true, 0, null, [role]);
        await provider.GetRequiredService<IStaffAccountStore>().CreateAsync(record, [], CancellationToken.None);
        return id;
    }

    private static Task DeactivateStaffAsync(IServiceProvider provider, Guid id) =>
        provider.GetRequiredService<IStaffAccountStore>().DeactivateAsync(id, Guid.NewGuid().ToString(), DateTimeOffset.UtcNow, CancellationToken.None);

    private static async Task<Guid> SeedPatientAsync(IServiceProvider provider, Guid actor)
    {
        var request = new CreatePatientRequest(Guid.NewGuid(), $"JDC-{Guid.NewGuid():N}", new("Synthetic Patient", "9801234567", null, null));
        var result = await provider.GetRequiredService<IPatientManagementPort>().CreateAsync(actor, request, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        return request.PatientId;
    }

    private static async Task<Guid> SeedTreatmentAsync(IServiceProvider provider, Guid actor)
    {
        var request = new CreateTreatmentRequest("SYNTH", "Synthetic Treatment", 30, 100m);
        var result = await provider.GetRequiredService<ITreatmentCatalogueApplicationPort>().CreateAsync(actor, request, CancellationToken.None);
        Assert.Equal(CatalogueOperationStatus.Created, result.Status);
        return result.Value!.TreatmentId;
    }

    private static CreateAppointmentRequest BookingRequest(BookingSetup setup) =>
        new(Guid.NewGuid(), setup.Patient, new(setup.Dentist, setup.Treatment, 1, Start, Start.AddMinutes(30)));

    private static IAppointmentManagementPort AppointmentService(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IAppointmentManagementPort>();

    private sealed class FailingAppointmentAudit(IActivityAuditStore store, IClinicClock clock) : IActivityAuditPort
    {
        public Task RecordAsync(Guid? actorAccountId, string action, string resourceType, string resourceId, string outcome, CancellationToken ct)
        {
            if (action.StartsWith("appointment.", StringComparison.Ordinal)) throw new InvalidOperationException("Synthetic appointment audit failure.");
            return store.AppendAsync(new ActivityAuditEntry(Guid.NewGuid(), clock.UtcNow, actorAccountId, actorAccountId,
                action, resourceType, resourceId, outcome), ct);
        }

        public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken ct) => store.ListRecentAsync(limit, ct);
    }
}
