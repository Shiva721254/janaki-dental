using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task JdcV13CompletedCurrentVisitPreservesAppointmentReviewAndAssignedPatientRead()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = JdcV13BookingAt(setup, DateTimeOffset.UtcNow.AddMinutes(-15), 90);
        var completed = await JdcV13CompleteAsync(AppointmentService(scope), setup.Reception, request);
        await JdcV13AssertCompletedReviewAsync(AppointmentService(scope), setup, request, completed);
        await JdcV13AssertAssignedReadAsync(scope, setup.Dentist, setup.Patient);
        await JdcV13AssertCompletedAuditAsync(scope, setup, request.AppointmentId);
    }

    [Fact]
    public async Task JdcV13ExpiredCompletedVisitPreservesAppointmentReviewWithoutPatientAssignment()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var request = JdcV13BookingAt(setup, DateTimeOffset.UtcNow.AddHours(-2), 30);
        var completed = await JdcV13CompleteAsync(AppointmentService(scope), setup.Reception, request);
        await JdcV13AssertCompletedReviewAsync(AppointmentService(scope), setup, request, completed);
        await JdcV13AssertUnassignedReadAsync(scope, setup.Dentist, setup.Patient);
        await JdcV13AssertAssignedReadAsync(scope, setup.Reception, setup.Patient);
    }

    [Fact]
    public async Task JdcV13PatientRegistryAssignmentFollowsRescheduleAndEndsOnCancellation()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var successor = await SeedAccountAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var request = JdcV13BookingAt(setup, DateTimeOffset.UtcNow.AddHours(2), 30);
        await JdcV13AssertAssignmentHandoverAsync(scope, setup, successor, request);
        await JdcV13AssertAssignmentCancellationAsync(scope, setup, successor, request.AppointmentId);
    }

    private static CreateAppointmentRequest JdcV13BookingAt(BookingSetup setup, DateTimeOffset start, int duration)
    {
        var rounded = DateTimeOffset.FromUnixTimeSeconds(start.ToUnixTimeSeconds());
        var request = BookingRequest(setup);
        return request with { Slot = request.Slot with { StartUtc = rounded, EndUtc = rounded.AddMinutes(duration) } };
    }

    private static async Task<AppointmentDto> JdcV13CompleteAsync(IAppointmentManagementPort service, Guid actor, CreateAppointmentRequest request)
    {
        Assert.Equal("accepted", (await service.CreateAsync(actor, request, CancellationToken.None)).Outcome);
        var result = await service.ChangeStatusAsync(actor, request.AppointmentId, new(1, AppointmentStatus.Completed), CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.NotNull(result.Appointment);
        Assert.Equal(AppointmentStatus.Completed, result.Appointment.Status);
        Assert.Equal(2L, result.Appointment.RowVersion);
        return result.Appointment;
    }

    private static async Task JdcV13AssertCompletedReviewAsync(IAppointmentManagementPort service, BookingSetup setup,
        CreateAppointmentRequest request, AppointmentDto completed)
    {
        Assert.Equal(setup.Patient, completed.PatientId);
        Assert.Equal(setup.Dentist, completed.DentistAccountId);
        Assert.Equal((Guid?)setup.Treatment, completed.TreatmentId);
        Assert.Equal(request.Slot.StartUtc, completed.StartUtc);
        Assert.Equal(request.Slot.EndUtc, completed.EndUtc);
        Assert.Equal(completed, await service.GetAsync(setup.Dentist, request.AppointmentId, CancellationToken.None));
        Assert.Equal("version_or_lifecycle_conflict", (await service.RescheduleAsync(setup.Reception, request.AppointmentId, new(2, request.Slot), CancellationToken.None)).Outcome);
        Assert.Equal("version_or_lifecycle_conflict", (await service.ChangeStatusAsync(setup.Reception, request.AppointmentId, new(2, AppointmentStatus.Cancelled), CancellationToken.None)).Outcome);
        Assert.Equal(completed, await service.GetAsync(setup.Reception, request.AppointmentId, CancellationToken.None));
    }

    private static async Task JdcV13AssertCompletedAuditAsync(IServiceScope scope, BookingSetup setup, Guid id)
    {
        var entries = await scope.ServiceProvider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.Contains(entries, e => e.ResourceId == id.ToString("D") && e.Action == "appointment.completed" && e.Outcome == "accepted");
        Assert.Contains(entries, e => e.ResourceId == id.ToString("D") && e.Action == "appointment.reschedule" && e.Outcome == "version_or_lifecycle_conflict");
        Assert.Contains(entries, e => e.ResourceId == setup.Patient.ToString("D") && e.Action == "patient.read" && e.Outcome == "allowed");
    }

    private static async Task JdcV13AssertAssignmentHandoverAsync(IServiceScope scope, BookingSetup setup,
        Guid successor, CreateAppointmentRequest request)
    {
        var service = AppointmentService(scope);
        Assert.Equal("accepted", (await service.CreateAsync(setup.Reception, request, CancellationToken.None)).Outcome);
        await JdcV13AssertAssignedReadAsync(scope, setup.Dentist, setup.Patient);
        await JdcV13AssertUnassignedReadAsync(scope, successor, setup.Patient);
        var changed = new RescheduleAppointmentRequest(1, request.Slot with { DentistAccountId = successor });
        Assert.Equal("accepted", (await service.RescheduleAsync(setup.Reception, request.AppointmentId, changed, CancellationToken.None)).Outcome);
        await JdcV13AssertUnassignedReadAsync(scope, setup.Dentist, setup.Patient);
        await JdcV13AssertAssignedReadAsync(scope, successor, setup.Patient);
    }

    private static async Task JdcV13AssertAssignmentCancellationAsync(IServiceScope scope, BookingSetup setup, Guid dentist, Guid id)
    {
        var result = await AppointmentService(scope).ChangeStatusAsync(setup.Reception, id, new(2, AppointmentStatus.Cancelled), CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.Equal(3L, result.Appointment!.RowVersion);
        await JdcV13AssertUnassignedReadAsync(scope, dentist, setup.Patient);
        await JdcV13AssertAssignedReadAsync(scope, setup.Reception, setup.Patient);
    }

    private static async Task JdcV13AssertAssignedReadAsync(IServiceScope scope, Guid actor, Guid patient)
    {
        var registry = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var summary = scope.ServiceProvider.GetRequiredService<IPatientSummaryPort>();
        Assert.Equal(patient, (await registry.GetAsync(actor, patient, CancellationToken.None))!.PatientId);
        Assert.Equal(patient, (await summary.FindAsync(actor, patient, CancellationToken.None))!.PatientId);
        Assert.Equal(patient, Assert.Single(await registry.SearchAsync(actor, "Synthetic Patient", CancellationToken.None)).PatientId);
    }

    private static async Task JdcV13AssertUnassignedReadAsync(IServiceScope scope, Guid dentist, Guid patient)
    {
        var registry = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var summary = scope.ServiceProvider.GetRequiredService<IPatientSummaryPort>();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => registry.GetAsync(dentist, patient, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => summary.FindAsync(dentist, patient, CancellationToken.None));
        Assert.Empty(await registry.SearchAsync(dentist, "Synthetic Patient", CancellationToken.None));
    }
}
