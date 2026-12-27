using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

// Deliberately isolated, single-threaded proof. Scheduling checks are not a transactional DB guarantee.
public sealed class AppointmentService : IAppointmentService
{
    private readonly IAppointmentRepository repository;
    private readonly IAppointmentPatientDirectory patients;

    public AppointmentService(IAppointmentRepository repository, IAppointmentPatientDirectory? patients = null)
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.patients = patients ?? new FixtureAppointmentPatientDirectory();
    }

    public IReadOnlyList<Appointment> GetDay(DateOnly day) =>
        Array.AsReadOnly(repository.Snapshot().Where(item => item.Day == day)
            .OrderBy(item => item.Start).ThenBy(item => item.Chair).ThenBy(item => item.Id).ToArray());

    public IReadOnlyList<AppointmentHistoryEntry> GetHistory() =>
        Array.AsReadOnly(repository.History().OrderByDescending(item => item.Sequence).ToArray());

    public IReadOnlyList<ChairAvailability> GetChairAvailability(DateOnly day, TimeOnly start, int duration)
    {
        if (!AppointmentFixture.IsDemoDay(day) || !AppointmentRules.ValidSlot(start, duration))
            return Array.Empty<ChairAvailability>();
        var occupied = repository.Snapshot().Where(row => AppointmentRules.Occupies(row, day, start, start.AddMinutes(duration))).ToArray();
        return Array.AsReadOnly(new[] { Availability(1, occupied), Availability(2, occupied) });
    }

    private static ChairAvailability Availability(int chair, IReadOnlyList<Appointment> occupied) =>
        new(chair, !occupied.Any(row => row.Chair == chair));

    public AppointmentResult Schedule(string? id, AppointmentDraft? draft)
    {
        if (!AppointmentRules.IsValidId(id))
            return AppointmentResult.Failure(AppointmentError.InvalidId);
        if (Find(id!) is not null)
            return AppointmentResult.Failure(AppointmentError.DuplicateId);
        var validation = AppointmentRules.Validate(draft, IsActivePatient(draft));
        if (validation != AppointmentError.None)
            return AppointmentResult.Failure(validation);
        return SaveNew(ToAppointment(id!, draft!, AppointmentStatus.Scheduled));
    }


    public AppointmentResult ScheduleNext(AppointmentDraft? draft)
    {
        var used = repository.Snapshot().Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var id = Enumerable.Range(5, 9995).Select(FormatId).FirstOrDefault(item => !used.Contains(item));
        return id is null ? AppointmentResult.Failure(AppointmentError.CapacityReached) : Schedule(id, draft);
    }

    private static string FormatId(int value) => FormattableString.Invariant($"LAB-{value:D2}");

    public void Reset() => repository.Reset();

    public AppointmentResult Reschedule(string? id, AppointmentDraft? draft)
    {
        var current = Find(id);
        if (current is null)
            return Missing(id);
        if (current.Status != AppointmentStatus.Scheduled)
            return AppointmentResult.Failure(AppointmentError.InvalidStatusTransition);
        var validation = AppointmentRules.Validate(draft, PreservesIdentity(current, draft));
        return validation == AppointmentError.None
            ? SaveReschedule(current, ToAppointment(current.Id, draft!, current.Status))
            : AppointmentResult.Failure(validation);
    }

    // The exact immutable row reference identifies the current review within this in-memory repository.
    public AppointmentResult RescheduleReviewed(Appointment expected, AppointmentDraft? draft)
    {
        if (!ReferenceEquals(Find(expected.Id), expected))
            return AppointmentResult.Failure(AppointmentError.StaleWrite);
        return Reschedule(expected.Id, draft);
    }

    public AppointmentResult ChangeStatus(string? id, AppointmentStatus status)
    {
        var current = Find(id);
        if (current is null)
            return Missing(id);
        if (!AppointmentRules.AllowsTransition(current.Status, status))
            return AppointmentResult.Failure(AppointmentError.InvalidStatusTransition);
        return SaveReplacement(current, current with { Status = status });
    }

    public AppointmentResult ChangeStatusReviewed(Appointment? expected, AppointmentStatus status)
    {
        if (expected is null)
            return AppointmentResult.Failure(AppointmentError.InvalidId);
        if (!ReferenceEquals(Find(expected.Id), expected))
            return AppointmentResult.Failure(AppointmentError.StaleWrite);
        return ChangeStatus(expected.Id, status);
    }

    public AppointmentResult Cancel(Appointment? expected)
    {
        if (expected is null)
            return AppointmentResult.Failure(AppointmentError.InvalidId);
        if (!AppointmentRules.AllowsTransition(expected.Status, AppointmentStatus.Cancelled))
            return AppointmentResult.Failure(AppointmentError.InvalidStatusTransition);
        return ChangeStatusReviewed(expected, AppointmentStatus.Cancelled);
    }

    private bool IsActivePatient(AppointmentDraft? draft) =>
        draft is not null && patients.Snapshot().Any(item => item.Active && item.Id == draft.PatientId);

    private static bool PreservesIdentity(Appointment current, AppointmentDraft? draft) =>
        draft is not null && current.PatientId == draft.PatientId &&
        current.TreatmentId == draft.TreatmentId && current.DurationMinutes == draft.DurationMinutes;

    private Appointment? Find(string? id) =>
        repository.Snapshot().SingleOrDefault(item => item.Id == id);

    private static AppointmentResult Missing(string? id) =>
        AppointmentResult.Failure(AppointmentRules.IsValidId(id) ? AppointmentError.NotFound : AppointmentError.InvalidId);

    private static Appointment ToAppointment(string id, AppointmentDraft draft, AppointmentStatus status) =>
        new(id, draft.Day, draft.Start, draft.DurationMinutes, draft.PatientId, draft.TreatmentId, draft.Chair, status);

    private AppointmentResult SaveNew(Appointment item)
    {
        var conflict = AppointmentRules.Conflict(item, repository.Snapshot());
        if (conflict != AppointmentError.None)
            return AppointmentResult.Failure(conflict);
        return repository.TryAdd(item) ? AppointmentResult.Success(item)
            : AppointmentResult.Failure(AppointmentError.DuplicateId);
    }

    private AppointmentResult SaveReschedule(Appointment current, Appointment revised)
    {
        var conflict = AppointmentRules.Conflict(revised, repository.Snapshot());
        return conflict == AppointmentError.None ? SaveReplacement(current, revised)
            : AppointmentResult.Failure(conflict);
    }

    private AppointmentResult SaveReplacement(Appointment current, Appointment revised) =>
        repository.TryReplace(current, revised) ? AppointmentResult.Success(revised)
            : AppointmentResult.Failure(AppointmentError.StaleWrite);
}
