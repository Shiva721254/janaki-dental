using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JdcV13MobileReadRefreshHonorsCancellationAndPatientScope(bool hasOtherBooking)
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider(keyProvider: key);
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var booking = await SeedOfflineBookingAsync(scope, setup, setup.Dentist, 1);
        if (hasOtherBooking) await SeedJdcV13OtherBookingAsync(scope, setup, booking);
        var reader = scope.ServiceProvider.GetRequiredService<IOfflineCopyService>();
        await AssertJdcV13RefreshAsync(reader, identity.Token, scope, setup, booking, hasOtherBooking);
    }

    private static async Task SeedJdcV13OtherBookingAsync(IServiceScope scope, BookingSetup setup, CreateAppointmentRequest booking)
    {
        var slot = booking.Slot with { StartUtc = booking.Slot.StartUtc.AddHours(1), EndUtc = booking.Slot.EndUtc.AddHours(1) };
        var other = booking with { AppointmentId = Guid.NewGuid(), Slot = slot };
        Assert.Equal("accepted", (await AppointmentService(scope).CreateAsync(setup.Reception, other, CancellationToken.None)).Outcome);
    }

    private static async Task AssertJdcV13RefreshAsync(IOfflineCopyService reader, string token, IServiceScope scope,
        BookingSetup setup, CreateAppointmentRequest booking, bool hasOtherBooking)
    {
        var before = await reader.GetAsync(token, CancellationToken.None);
        AssertJdcV13Appointment(before, booking, AppointmentStatus.Scheduled, "1");
        Assert.Single(before.Patients, row => row.PatientId == booking.PatientId);
        var result = await AppointmentService(scope).ChangeStatusAsync(setup.Reception, booking.AppointmentId, new(1, AppointmentStatus.Cancelled), CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        var after = await reader.GetAsync(token, CancellationToken.None);
        AssertJdcV13Appointment(after, booking, AppointmentStatus.Cancelled, "2");
        Assert.Equal(hasOtherBooking, after.Patients.Any(row => row.PatientId == booking.PatientId));
        AssertJdcV13Appointment(before, booking, AppointmentStatus.Scheduled, "1");
    }

    private static void AssertJdcV13Appointment(OfflineCopyDto copy, CreateAppointmentRequest booking, string status, string version)
    {
        var row = Assert.Single(copy.Appointments, row => row.AppointmentId == booking.AppointmentId);
        Assert.Equal(booking.PatientId, row.PatientId);
        Assert.Equal(booking.Slot.DentistAccountId, row.DentistAccountId);
        Assert.Equal(booking.Slot.ChairNumber, row.ChairNumber);
        Assert.Equal(booking.Slot.StartUtc, row.StartUtc);
        Assert.Equal(booking.Slot.EndUtc, row.EndUtc);
        Assert.Equal(status, row.Status);
        Assert.Equal(version, row.RowVersion);
    }
}
