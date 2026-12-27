using System;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public enum AppointmentStatus
{
    Scheduled,
    CheckedIn,
    Completed,
    Cancelled
}

public enum AppointmentError
{
    None,
    InvalidId,
    InvalidFixture,
    InvalidDate,
    InvalidDuration,
    InvalidTime,
    ConflictPatient,
    ConflictChair,
    DuplicateId,
    NotFound,
    InvalidStatusTransition,
    StaleWrite,
    CapacityReached
}

public sealed record DemoPatient(string Id, string Name);
public sealed record DemoTreatment(string Id, string Name, int DurationMinutes, int IllustrativeNpr);

public sealed record AppointmentDraft(
    DateOnly Day, TimeOnly Start, int DurationMinutes,
    string PatientId, string TreatmentId, int Chair);

public sealed record Appointment(
    string Id, DateOnly Day, TimeOnly Start, int DurationMinutes,
    string PatientId, string TreatmentId, int Chair, AppointmentStatus Status)
{
    public TimeOnly End => Start.AddMinutes(DurationMinutes);
}

public sealed record AppointmentResult(bool IsSuccess, AppointmentError Error, Appointment? Value)
{
    internal static AppointmentResult Success(Appointment value) =>
        new(true, AppointmentError.None, value);

    internal static AppointmentResult Failure(AppointmentError error) =>
        new(false, error, null);
}

public enum AppointmentHistoryAction
{
    Seed,
    Booked,
    Rescheduled,
    StatusChanged
}

public sealed record AppointmentHistoryEntry(
    int Sequence, AppointmentHistoryAction Action, Appointment? Previous, Appointment Current);
