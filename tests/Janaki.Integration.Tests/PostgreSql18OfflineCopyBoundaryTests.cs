using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Theory]
    [InlineData(-1440)]
    [InlineData(-1500)]
    [InlineData(1)]
    public async Task OfflineCopyRejectsExpiredOrFutureMfaEvenForLiveSession(int mfaOffsetMinutes)
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist, mfaOffsetMinutes);
        var auth = scope.ServiceProvider.GetRequiredService<IAccessAuthenticationPort>();
        Assert.True((await auth.ValidateSessionAsync(identity.Token, CancellationToken.None)).IsValid);
        var copy = scope.ServiceProvider.GetRequiredService<IOfflineCopyService>();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => copy.GetAsync(identity.Token, CancellationToken.None));
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.Contains(entries, e => e.Action == "offline_copy.read" && e.Outcome == "denied");
    }

    [Fact]
    public async Task RehydratingOfflineCopyPreservesOriginalMfaAndExpiry()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist, -60);
        var service = scope.ServiceProvider.GetRequiredService<IOfflineCopyService>();
        var first = await service.GetAsync(identity.Token, CancellationToken.None);
        var second = await service.GetAsync(identity.Token, CancellationToken.None);
        Assert.Equal(first.LastOnlineAuthUtc, second.LastOnlineAuthUtc);
        Assert.Equal(first.UnlockExpiresUtc, second.UnlockExpiresUtc);
        Assert.True(second.CachedUtc - second.LastOnlineAuthUtc >= TimeSpan.FromMinutes(59));
    }

    [Fact]
    public async Task OfflineCopyFinalAuditFailureRollsBackPatientAndScheduleReadAudits()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key, failFinalAuditAction: "offline_copy.read");
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        await SeedOfflineBookingAsync(scope, setup, setup.Dentist, 1);
        var copy = scope.ServiceProvider.GetRequiredService<IOfflineCopyService>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => copy.GetAsync(identity.Token, CancellationToken.None));
        await AssertNoOfflineReadAuditsAsync(scope.ServiceProvider, identity);
    }

    private static async Task AssertNoOfflineReadAuditsAsync(IServiceProvider provider, SyncTestIdentity identity)
    {
        var entries = await provider.GetRequiredService<IActivityAuditStore>().ListRecentAsync(100, CancellationToken.None);
        Assert.DoesNotContain(entries, e => e.ActorAccountId == identity.Account && e.Action == "patient.read");
        Assert.DoesNotContain(entries, e => e.ActorAccountId == identity.Account && e.Action == "appointment.list");
        Assert.DoesNotContain(entries, e => e.ActorAccountId == identity.Account && e.Action == "offline_copy.read" && e.Outcome == "allowed");
    }

    [Fact]
    public async Task OfflineCopyUsesHalfOpenKathmanduWeekAndExcludesUnscheduledPatient()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var expected = await SeedBoundaryBookingsAsync(scope, setup);
        var unscheduled = await CreateUnscheduledPatientAsync(scope, setup.Reception);
        var copy = await scope.ServiceProvider.GetRequiredService<IOfflineCopyService>().GetAsync(identity.Token, CancellationToken.None);
        Assert.Equal(expected.Order(), copy.Appointments.Select(row => row.AppointmentId).Order());
        Assert.DoesNotContain(copy.Patients, row => row.PatientId == unscheduled);
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    public async Task OfflineCopyOmitsDemographicsForCancelledOrNoShowOnlyPatient(string terminalStatus)
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var scheduled = await SeedOfflineBookingAsync(scope, setup, setup.Dentist, 1);
        var terminal = await SeedTerminalBookingAsync(scope, setup, terminalStatus);
        var copy = await scope.ServiceProvider.GetRequiredService<IOfflineCopyService>().GetAsync(identity.Token, CancellationToken.None);
        AssertTerminalPatientMinimized(copy, scheduled, terminal);
    }

    private static async Task<AppointmentDto> SeedTerminalBookingAsync(IServiceScope scope, BookingSetup setup, string status)
    {
        var otherPatient = await CreateUnscheduledPatientAsync(scope, setup.Reception);
        var clock = scope.ServiceProvider.GetRequiredService<IClinicClock>();
        var local = clock.ToClinicTime(clock.UtcNow);
        var start = new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
        var id = await BookAtAsync(scope, setup with { Patient = otherPatient }, start);
        var changed = await AppointmentService(scope).ChangeStatusAsync(setup.Reception, id, new(1, status), CancellationToken.None);
        Assert.Equal("accepted", changed.Outcome);
        Assert.Equal(status, changed.Appointment?.Status);
        return Assert.IsType<AppointmentDto>(changed.Appointment);
    }

    private static void AssertTerminalPatientMinimized(OfflineCopyDto copy, CreateAppointmentRequest scheduled, AppointmentDto terminal)
    {
        Assert.Contains(copy.Appointments, row => row.AppointmentId == scheduled.AppointmentId);
        Assert.Contains(copy.Appointments, row => row.AppointmentId == terminal.AppointmentId && row.Status == terminal.Status);
        Assert.Contains(copy.Patients, row => row.PatientId == scheduled.PatientId);
        Assert.DoesNotContain(copy.Patients, row => row.PatientId == terminal.PatientId);
    }

    private static async Task<Guid[]> SeedBoundaryBookingsAsync(IServiceScope scope, BookingSetup setup)
    {
        var clock = scope.ServiceProvider.GetRequiredService<IClinicClock>();
        var local = clock.ToClinicTime(clock.UtcNow);
        var start = new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
        var end = start.AddDays(OfflineCopyPolicy.ScheduleDays);
        await BookAtAsync(scope, setup, start.AddMinutes(-30));
        var first = await BookAtAsync(scope, setup, start);
        var last = await BookAtAsync(scope, setup, end.AddMinutes(-30));
        await BookAtAsync(scope, setup, end);
        return [first, last];
    }

    private static async Task<Guid> BookAtAsync(IServiceScope scope, BookingSetup setup, DateTimeOffset start)
    {
        var request = new CreateAppointmentRequest(Guid.NewGuid(), setup.Patient, new(setup.Dentist, setup.Treatment, 1, start, start.AddMinutes(30)));
        Assert.Equal("accepted", (await AppointmentService(scope).CreateAsync(setup.Reception, request, CancellationToken.None)).Outcome);
        return request.AppointmentId;
    }

    private static async Task<Guid> CreateUnscheduledPatientAsync(IServiceScope scope, Guid actor)
    {
        var request = SyncPatientRequest() with { ConfirmDuplicate = true };
        var patients = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        Assert.Equal("accepted", (await patients.CreateAsync(actor, request, CancellationToken.None)).Outcome);
        return request.PatientId;
    }

    [Fact]
    public async Task OfflineCopyRejectsOversizedScheduleWithoutTruncationOrReadAudit()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        await SeedOversizedScheduleAsync(scope, setup);
        var service = scope.ServiceProvider.GetRequiredService<IOfflineCopyService>();
        await Assert.ThrowsAsync<OfflineCopyLimitException>(() => service.GetAsync(identity.Token, CancellationToken.None));
        await AssertNoOfflineReadAuditsAsync(scope.ServiceProvider, identity);
    }

    private const string OversizedScheduleSql = """
        INSERT INTO appointments.appointment (appointment_id, patient_id, dentist_account_id, chair_number, start_utc, end_utc, status)
        SELECT gen_random_uuid(), @patient, @dentist, chair, @start, @end, 'scheduled'
          FROM generate_series(1, @count) AS chair;
        """;

    private async Task SeedOversizedScheduleAsync(IServiceScope scope, BookingSetup setup)
    {
        var start = scope.ServiceProvider.GetRequiredService<IClinicClock>().UtcNow.AddDays(1);
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(OversizedScheduleSql, connection);
        command.Parameters.AddWithValue("patient", setup.Patient);
        command.Parameters.AddWithValue("dentist", setup.Dentist);
        command.Parameters.AddWithValue("start", start);
        command.Parameters.AddWithValue("end", start.AddMinutes(30));
        command.Parameters.AddWithValue("count", OfflineCopyPolicy.MaximumRecords + 1);
        Assert.Equal(OfflineCopyPolicy.MaximumRecords + 1, await command.ExecuteNonQueryAsync());
    }
}
