using System.Net;
using System.Text.Json;
using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Theory]
    [InlineData(ClinicRole.Receptionist, true, true)]
    [InlineData(ClinicRole.Administrator, true, true)]
    [InlineData(ClinicRole.Dentist, true, false)]
    [InlineData(ClinicRole.DentalAssistant, false, true)]
    [InlineData(ClinicRole.Owner, false, true)]
    public async Task OfflineCopyFiltersScheduleAndDemographicsByCurrentRole(ClinicRole role, bool ownPatient, bool otherSchedule)
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, role);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var own = await SeedOfflineBookingAsync(scope, setup, role == ClinicRole.Dentist ? identity.Account : setup.Dentist, 1);
        var other = await SeedOtherOfflineBookingAsync(scope, setup);
        var copy = await scope.ServiceProvider.GetRequiredService<IOfflineCopyService>().GetAsync(identity.Token, CancellationToken.None);
        AssertOfflineRoleCopy(copy, own, other, ownPatient, otherSchedule);
        await AssertOfflineAuditAsync(scope.ServiceProvider, identity, ownPatient);
    }

    private static async Task<CreateAppointmentRequest> SeedOtherOfflineBookingAsync(IServiceScope scope, BookingSetup setup)
    {
        var patient = SyncPatientRequest() with { ConfirmDuplicate = true };
        var service = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, patient, CancellationToken.None)).Outcome);
        return await SeedOfflineBookingAsync(scope, setup with { Patient = patient.PatientId }, setup.Dentist, 2);
    }

    private static async Task<CreateAppointmentRequest> SeedOfflineBookingAsync(IServiceScope scope, BookingSetup setup, Guid dentist, int chair)
    {
        var clock = scope.ServiceProvider.GetRequiredService<IClinicClock>();
        var start = clock.UtcNow.AddDays(1);
        start = start.AddTicks(-(start.Ticks % 10));
        var request = new CreateAppointmentRequest(Guid.NewGuid(), setup.Patient, new(dentist, setup.Treatment, chair, start, start.AddMinutes(30)));
        Assert.Equal("accepted", (await AppointmentService(scope).CreateAsync(setup.Reception, request, CancellationToken.None)).Outcome);
        return request;
    }

    private static void AssertOfflineRoleCopy(OfflineCopyDto copy, CreateAppointmentRequest own, CreateAppointmentRequest other,
        bool ownPatient, bool otherSchedule)
    {
        Assert.Contains(copy.Appointments, row => row.AppointmentId == own.AppointmentId);
        Assert.Equal(otherSchedule, copy.Appointments.Any(row => row.AppointmentId == other.AppointmentId));
        Assert.Equal(ownPatient, copy.Patients.Any(row => row.PatientId == own.PatientId));
        Assert.Equal(ownPatient && otherSchedule, copy.Patients.Any(row => row.PatientId == other.PatientId));
        Assert.Equal(copy.LastOnlineAuthUtc.AddHours(24), copy.UnlockExpiresUtc);
        Assert.Equal(7, copy.ScheduleEndExclusive.DayNumber - copy.ScheduleStart.DayNumber);
        Assert.Single(copy.ReceiptKeys);
        Assert.All(copy.Appointments, row => Assert.Equal("1", row.RowVersion));
    }

    private static async Task AssertOfflineAuditAsync(IServiceProvider provider, SyncTestIdentity identity, bool ownPatient)
    {
        var entries = await provider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.Contains(entries, e => e.Action == "offline_copy.read" && e.ActorAccountId == identity.Account && e.Outcome == "allowed");
        Assert.Equal(ownPatient, entries.Any(e => e.Action == "patient.read" && e.ActorAccountId == identity.Account && e.Outcome == "allowed"));
    }

    [Fact]
    public async Task OfflineCopyHttpPublishesBoundIdentityAndDeniesBlockedDevice()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        await using var factory = CreateAppointmentApiFactory().WithWebHostBuilder(builder => builder.ConfigureServices(s => s.AddSingleton<ISyncReceiptKeyProvider>(key)));
        using var client = CreateSyncClient(factory, identity);
        await AssertOfflineHttpCopyAsync(client, identity);
        await scope.ServiceProvider.GetRequiredService<IDeviceStore>().SetBlockedAsync(identity.Device, true, CancellationToken.None);
        using var blocked = await client.GetAsync("/api/v1/offline-copy");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
    }

    private static async Task AssertOfflineHttpCopyAsync(HttpClient client, SyncTestIdentity identity)
    {
        using var response = await client.GetAsync("/api/v1/offline-copy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(identity.Account, body.RootElement.GetProperty("account_id").GetGuid());
        Assert.Equal(identity.Device, body.RootElement.GetProperty("device_id").GetString());
        Assert.Single(body.RootElement.GetProperty("receipt_keys").EnumerateArray());
        Assert.Empty(body.RootElement.GetProperty("patients").EnumerateArray());
    }

    [Fact]
    public async Task OfflineCopyFailsClosedWithoutSigningProvider()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var copy = scope.ServiceProvider.GetRequiredService<IOfflineCopyService>();
        await Assert.ThrowsAsync<SyncReceiptProviderUnavailableException>(() => copy.GetAsync(identity.Token, CancellationToken.None));
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.DoesNotContain(entries, e => e.Action == "offline_copy.read" && e.Outcome == "allowed");
    }
}
