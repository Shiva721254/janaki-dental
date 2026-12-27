using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    private static readonly DateOnly JdcV13ReportDay = new(2024, 12, 24);

    [Fact]
    public async Task JdcV13ReceptionDailyReadSupportsDayAndDentistScopedStatusCounts()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var otherDentist = await SeedAccountAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var service = AppointmentService(scope);
        await SeedJdcV13ReportBookingsAsync(service, setup, otherDentist);
        await AssertJdcV13DailyCountsAsync(service, setup.Reception, setup.Dentist, otherDentist);
        await AssertJdcV13ReportScopesAsync(service, setup, otherDentist);
    }

    private static async Task SeedJdcV13ReportBookingsAsync(IAppointmentManagementPort service, BookingSetup setup, Guid otherDentist)
    {
        await SeedJdcV13ReportBookingAsync(service, setup, setup.Dentist, 0, AppointmentStatus.Scheduled);
        await SeedJdcV13ReportBookingAsync(service, setup, otherDentist, 1, AppointmentStatus.Scheduled);
        await SeedJdcV13ReportBookingAsync(service, setup, setup.Dentist, 2, AppointmentStatus.Completed);
        await SeedJdcV13ReportBookingAsync(service, setup, otherDentist, 3, AppointmentStatus.Cancelled);
        await SeedJdcV13ReportBookingAsync(service, setup, setup.Dentist, 4, AppointmentStatus.NoShow);
        await SeedJdcV13ReportBookingAsync(service, setup, setup.Dentist, 24, AppointmentStatus.Scheduled);
    }

    private static async Task SeedJdcV13ReportBookingAsync(IAppointmentManagementPort service, BookingSetup setup, Guid dentist, int hour, string status)
    {
        var start = Start.AddYears(-2).AddHours(hour);
        var booking = new CreateAppointmentRequest(Guid.NewGuid(), setup.Patient, new(dentist, setup.Treatment, 1, start, start.AddMinutes(30)));
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, booking, CancellationToken.None)).Outcome);
        if (status == AppointmentStatus.Scheduled) return;
        Assert.Equal("accepted", (await service.ChangeStatusAsync(setup.Reception, booking.AppointmentId, new(1, status), CancellationToken.None)).Outcome);
    }

    private static async Task AssertJdcV13DailyCountsAsync(IAppointmentManagementPort service, Guid actor, Guid dentist, Guid otherDentist)
    {
        var day = await service.ListDayAsync(actor, JdcV13ReportDay, CancellationToken.None);
        var expected = new[] { (AppointmentStatus.Cancelled, 1), (AppointmentStatus.Completed, 1), (AppointmentStatus.NoShow, 1), (AppointmentStatus.Scheduled, 2) };
        Assert.Equal(expected, day.GroupBy(row => row.Status).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => (group.Key, group.Count())));
        Assert.Equal(new[] { AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.Scheduled }, day.Where(row => row.DentistAccountId == dentist).Select(row => row.Status).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { AppointmentStatus.Cancelled, AppointmentStatus.Scheduled }, day.Where(row => row.DentistAccountId == otherDentist).Select(row => row.Status).Order(StringComparer.Ordinal));
    }

    private static async Task AssertJdcV13ReportScopesAsync(IAppointmentManagementPort service, BookingSetup setup, Guid otherDentist)
    {
        var firstDentist = await service.ListDayAsync(setup.Dentist, JdcV13ReportDay, CancellationToken.None);
        var secondDentist = await service.ListDayAsync(otherDentist, JdcV13ReportDay, CancellationToken.None);
        Assert.Equal(new[] { AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.Scheduled }, firstDentist.Select(row => row.Status).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { AppointmentStatus.Cancelled, AppointmentStatus.Scheduled }, secondDentist.Select(row => row.Status).Order(StringComparer.Ordinal));
        var next = Assert.Single(await service.ListDayAsync(setup.Reception, JdcV13ReportDay.AddDays(1), CancellationToken.None));
        Assert.Equal(AppointmentStatus.Scheduled, next.Status);
        Assert.Equal(setup.Dentist, next.DentistAccountId);
        Assert.Empty(await service.ListDayAsync(otherDentist, JdcV13ReportDay.AddDays(1), CancellationToken.None));
    }
}
