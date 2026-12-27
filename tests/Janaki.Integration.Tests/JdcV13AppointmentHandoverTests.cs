using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    private static readonly DateOnly V13SourceDay = new(2026, 12, 24);
    private static readonly DateOnly V13DestinationDay = V13SourceDay.AddDays(1);

    [Fact]
    public async Task JdcV13RescheduleAcrossClinicDatesTransfersDayAndDentistOwnership()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var nextDentist = await SeedAccountAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var request = BookingRequest(setup);
        var service = AppointmentService(scope);
        await V13CreateAcceptedAsync(service, setup, request);
        var movedSlot = V13NextDaySlot(request.Slot) with { DentistAccountId = nextDentist };
        await V13AssertHandoverAsync(service, setup, request, movedSlot);
    }

    private static AppointmentSlot V13NextDaySlot(AppointmentSlot slot) =>
        slot with { StartUtc = slot.StartUtc.AddDays(1), EndUtc = slot.EndUtc.AddDays(1) };

    private static async Task V13CreateAcceptedAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest request)
    {
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, request, CancellationToken.None)).Outcome);
    }

    private static async Task V13AssertHandoverAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest request, AppointmentSlot next)
    {
        Assert.Equal(request.AppointmentId, Assert.Single(await service.ListDayAsync(setup.Dentist, V13SourceDay, CancellationToken.None)).AppointmentId);
        Assert.Empty(await service.ListDayAsync(next.DentistAccountId, V13DestinationDay, CancellationToken.None));
        var result = await service.RescheduleAsync(setup.Reception, request.AppointmentId, new(1, next), CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        await V13AssertMovedRecordAsync(service, setup, request, next);
        Assert.Equal("version_or_lifecycle_conflict", (await service.ChangeStatusAsync(setup.Reception, request.AppointmentId, new(1, AppointmentStatus.Cancelled), CancellationToken.None)).Outcome);
        Assert.Equal(result.Appointment, await service.GetAsync(setup.Reception, request.AppointmentId, CancellationToken.None));
    }

    private static async Task V13AssertMovedRecordAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest request, AppointmentSlot next)
    {
        Assert.Empty(await service.ListDayAsync(setup.Reception, V13SourceDay, CancellationToken.None));
        Assert.Empty(await service.ListDayAsync(setup.Dentist, V13DestinationDay, CancellationToken.None));
        var moved = Assert.Single(await service.ListDayAsync(next.DentistAccountId, V13DestinationDay, CancellationToken.None));
        Assert.Equal(request.AppointmentId, moved.AppointmentId);
        Assert.Equal(request.PatientId, moved.PatientId);
        Assert.Equal(next.DentistAccountId, moved.DentistAccountId);
        Assert.Equal(next.StartUtc, moved.StartUtc);
        Assert.Equal(next.EndUtc, moved.EndUtc);
        Assert.Equal(2L, moved.RowVersion);
        Assert.Equal(moved, Assert.Single(await service.ListDayAsync(setup.Reception, V13DestinationDay, CancellationToken.None)));
    }

    [Fact]
    public async Task JdcV13FailedCrossDayMovePreservesSourceAndCanRetryAfterCancellation()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = BookingRequest(setup);
        var occupied = BookingRequest(setup) with { Slot = V13NextDaySlot(request.Slot) };
        var service = AppointmentService(scope);
        await V13CreateAcceptedAsync(service, setup, request);
        await V13CreateAcceptedAsync(service, setup, occupied);
        await V13AssertConflictRetryAsync(service, setup, request, occupied);
    }

    private static async Task V13AssertConflictRetryAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest request, CreateAppointmentRequest occupied)
    {
        var move = new RescheduleAppointmentRequest(1, occupied.Slot);
        Assert.Equal("chair_conflict", (await service.RescheduleAsync(setup.Reception, request.AppointmentId, move, CancellationToken.None)).Outcome);
        await V13AssertPreservedSourceAsync(service, setup, request, occupied);
        Assert.Equal("accepted", (await service.ChangeStatusAsync(setup.Reception, occupied.AppointmentId, new(1, AppointmentStatus.Cancelled), CancellationToken.None)).Outcome);
        var result = await service.RescheduleAsync(setup.Reception, request.AppointmentId, move, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.Equal(2L, result.Appointment!.RowVersion);
        Assert.Empty(await service.ListDayAsync(setup.Reception, V13SourceDay, CancellationToken.None));
        var active = Assert.Single(await service.ListDayAsync(setup.Reception, V13DestinationDay, CancellationToken.None), item => item.Status == AppointmentStatus.Scheduled);
        Assert.Equal(result.Appointment, active);
    }

    private static async Task V13AssertPreservedSourceAsync(IAppointmentManagementPort service, BookingSetup setup, CreateAppointmentRequest request, CreateAppointmentRequest occupied)
    {
        var source = Assert.Single(await service.ListDayAsync(setup.Reception, V13SourceDay, CancellationToken.None));
        Assert.Equal(request.AppointmentId, source.AppointmentId);
        Assert.Equal(request.Slot.StartUtc, source.StartUtc);
        Assert.Equal(request.Slot.EndUtc, source.EndUtc);
        Assert.Equal(1L, source.RowVersion);
        Assert.Equal(AppointmentStatus.Scheduled, source.Status);
        Assert.Equal(occupied.AppointmentId, Assert.Single(await service.ListDayAsync(setup.Reception, V13DestinationDay, CancellationToken.None)).AppointmentId);
    }
}
