using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal static class AppointmentRules
{
    private static readonly DateOnly FirstDay = new(2020, 1, 1);
    private static readonly DateOnly LastDay = new(2099, 12, 31);
    internal static readonly TimeOnly Opens = new(9, 0);
    internal static readonly TimeOnly Closes = new(17, 0);

    public static bool IsValidId(string? id) =>
        id is not null && id.Length is >= 6 and <= 8 &&
        id.StartsWith("LAB-", StringComparison.Ordinal) && id.AsSpan(4).ToString().All(char.IsAsciiDigit);

    public static AppointmentError Validate(AppointmentDraft? draft, bool validPatient)
    {
        if (draft is null || !validPatient || !ValidFixture(draft))
            return AppointmentError.InvalidFixture;
        if (draft.Day < FirstDay || draft.Day > LastDay)
            return AppointmentError.InvalidDate;
        if (!ValidDuration(draft.DurationMinutes))
            return AppointmentError.InvalidDuration;
        return ValidTime(draft) ? AppointmentError.None : AppointmentError.InvalidTime;
    }

    private static bool ValidFixture(AppointmentDraft draft) =>
        AppointmentFixture.Treatments.Any(treatment => treatment.Id == draft.TreatmentId) &&
        draft.Chair is 1 or 2;

    private static bool ValidDuration(int minutes) =>
        minutes is >= 15 and <= 120 && minutes % 5 == 0;

    private static bool ValidTime(AppointmentDraft draft) => ValidSlot(draft.Start, draft.DurationMinutes);

    public static bool ValidSlot(TimeOnly start, int duration) =>
        ValidDuration(duration) && start >= Opens &&
        start.Ticks % TimeSpan.FromMinutes(5).Ticks == 0 &&
        start.Ticks + TimeSpan.FromMinutes(duration).Ticks <= Closes.Ticks;

    public static AppointmentError Conflict(Appointment candidate, IEnumerable<Appointment> rows)
    {
        var occupied = rows.Where(row => Overlaps(candidate, row)).ToArray();
        if (occupied.Any(row => row.PatientId == candidate.PatientId))
            return AppointmentError.ConflictPatient;
        return occupied.Any(row => row.Chair == candidate.Chair)
            ? AppointmentError.ConflictChair : AppointmentError.None;
    }

    private static bool Overlaps(Appointment candidate, Appointment row) =>
        row.Id != candidate.Id && Occupies(row, candidate.Day, candidate.Start, candidate.End);

    public static bool Occupies(Appointment row, DateOnly day, TimeOnly start, TimeOnly end) =>
        row.Status != AppointmentStatus.Cancelled && row.Day == day && start < row.End && row.Start < end;

    public static bool AllowsTransition(AppointmentStatus current, AppointmentStatus target) =>
        current switch
        {
            AppointmentStatus.Scheduled => target is AppointmentStatus.CheckedIn or AppointmentStatus.Cancelled,
            AppointmentStatus.CheckedIn => target is AppointmentStatus.Completed or AppointmentStatus.Cancelled,
            _ => false
        };
}
