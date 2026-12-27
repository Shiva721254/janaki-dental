using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

// Deliberately isolated, single-threaded proof. Scheduling checks are not a transactional DB guarantee.
public sealed class AppointmentService : IAppointmentService
{
    private readonly IAppointmentRepository repository;

    public AppointmentService(IAppointmentRepository repository) =>
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));

    public IReadOnlyList<Appointment> GetDay(DateOnly day) =>
        Array.AsReadOnly(repository.Snapshot().Where(item => item.Day == day)
            .OrderBy(item => item.Start).ThenBy(item => item.Chair).ThenBy(item => item.Id).ToArray());

    public AppointmentResult Schedule(string? id, AppointmentDraft? draft)
    {
        if (!AppointmentRules.IsValidId(id))
            return AppointmentResult.Failure(AppointmentError.InvalidId);
        if (Find(id!) is not null)
            return AppointmentResult.Failure(AppointmentError.DuplicateId);
        var validation = AppointmentRules.Validate(draft);
        if (validation != AppointmentError.None)
            return AppointmentResult.Failure(validation);
        return SaveNew(ToAppointment(id!, draft!, AppointmentStatus.Scheduled));
    }

    public AppointmentResult Reschedule(string? id, AppointmentDraft? draft)
    {
        var current = Find(id);
        if (current is null)
            return Missing(id);
        if (current.Status != AppointmentStatus.Scheduled)
            return AppointmentResult.Failure(AppointmentError.InvalidStatusTransition);
        var validation = AppointmentRules.Validate(draft);
        return validation == AppointmentError.None
            ? SaveReschedule(current, ToAppointment(current.Id, draft!, current.Status))
            : AppointmentResult.Failure(validation);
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