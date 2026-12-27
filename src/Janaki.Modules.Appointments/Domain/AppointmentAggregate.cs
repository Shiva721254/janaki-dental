using System.Runtime.CompilerServices;
using Janaki.Contracts;

[assembly: InternalsVisibleTo("Janaki.Unit.Tests")]

namespace Janaki.Modules.Appointments.Domain;

internal sealed record AppointmentAggregate(AppointmentRecord Record)
{
    internal static AppointmentAggregate Create(CreateAppointmentRequest request)
    {
        if (request.AppointmentId == Guid.Empty || request.PatientId == Guid.Empty)
            throw new ArgumentException("invalid_appointment_identity");
        var slot = AppointmentRules.NormalizeSlot(request.Slot);
        return new(new AppointmentRecord(request.AppointmentId, request.PatientId, slot.DentistAccountId, slot.TreatmentId,
            slot.ChairNumber, slot.StartUtc, slot.EndUtc, AppointmentStatus.Scheduled, 1));
    }

    internal AppointmentAggregate? Reschedule(RescheduleAppointmentRequest request)
    {
        if (!CanChange(request.ExpectedRowVersion)) return null;
        var slot = AppointmentRules.NormalizeSlot(request.Slot);
        return new(ApplySlot(slot));
    }

    internal AppointmentAggregate? ChangeStatus(ChangeAppointmentStatusRequest request, DateTimeOffset now)
    {
        AppointmentRules.ValidateTerminalStatus(request.Status);
        if (!CanChange(request.ExpectedRowVersion)) return null;
        if (request.Status is AppointmentStatus.NoShow or AppointmentStatus.Completed && now < Record.StartUtc)
            return null;
        return new(Record with { Status = request.Status, RowVersion = Record.RowVersion + 1 });
    }

    private AppointmentRecord ApplySlot(AppointmentSlot slot) => Record with
    {
        DentistAccountId = slot.DentistAccountId,
        TreatmentId = slot.TreatmentId,
        ChairNumber = slot.ChairNumber,
        StartUtc = slot.StartUtc,
        EndUtc = slot.EndUtc,
        RowVersion = Record.RowVersion + 1
    };

    private bool CanChange(long expectedVersion) =>
        Record.Status == AppointmentStatus.Scheduled && Record.RowVersion is > 0 and < long.MaxValue && Record.RowVersion == expectedVersion;

    internal AppointmentDto ToDto() => new(Record.AppointmentId, Record.PatientId, Record.DentistAccountId, Record.TreatmentId,
        Record.ChairNumber, Record.StartUtc, Record.EndUtc, Record.Status, Record.RowVersion);
}

internal static class AppointmentRules
{
    internal static AppointmentSlot NormalizeSlot(AppointmentSlot? slot)
    {
        if (slot is null || slot.DentistAccountId == Guid.Empty || slot.TreatmentId == Guid.Empty || slot.ChairNumber <= 0)
            throw new ArgumentException("invalid_appointment_slot");
        ValidateInstant(slot.StartUtc);
        ValidateInstant(slot.EndUtc);
        if (slot.EndUtc <= slot.StartUtc) throw new ArgumentException("invalid_appointment_interval");
        return slot with { StartUtc = slot.StartUtc.ToUniversalTime(), EndUtc = slot.EndUtc.ToUniversalTime() };
    }

    internal static void ValidateTerminalStatus(string? status)
    {
        if (status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow or AppointmentStatus.Completed))
            throw new ArgumentException("invalid_appointment_status");
    }

    private static void ValidateInstant(DateTimeOffset value)
    {
        if (value == DateTimeOffset.MinValue || value == DateTimeOffset.MaxValue || value.UtcTicks % 10 != 0)
            throw new ArgumentException("invalid_appointment_instant");
    }
}
