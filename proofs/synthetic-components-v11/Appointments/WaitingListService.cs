using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed record WaitingListEntry(DateOnly Day, string PatientId, string TreatmentId);
public enum WaitingListResult { Added, Removed, Duplicate, InvalidSelection, NotFound }

public interface IWaitingListRepository
{
    IReadOnlyList<WaitingListEntry> Snapshot();
    bool TryAdd(WaitingListEntry entry);
    bool TryRemove(DateOnly day, string patientId);
}

public interface IWaitingListService
{
    IReadOnlyList<WaitingListEntry> GetDay(DateOnly day);
    WaitingListResult Add(DateOnly day, string patientId, string treatmentId);
    WaitingListResult Remove(DateOnly day, string patientId);
}

// A temporary queue of fictional requests, entirely separate from appointment creation.
public sealed class InMemoryWaitingListRepository : IWaitingListRepository
{
    private readonly List<WaitingListEntry> entries = new();
    public IReadOnlyList<WaitingListEntry> Snapshot() => Array.AsReadOnly(entries.ToArray());

    public bool TryAdd(WaitingListEntry entry)
    {
        if (entries.Any(item => item.Day == entry.Day && item.PatientId == entry.PatientId))
            return false;
        entries.Add(entry);
        return true;
    }

    public bool TryRemove(DateOnly day, string patientId) =>
        entries.RemoveAll(item => item.Day == day && item.PatientId == patientId) > 0;
}

public sealed class WaitingListService(IWaitingListRepository repository, IAppointmentPatientDirectory directory) : IWaitingListService
{
    public IReadOnlyList<WaitingListEntry> GetDay(DateOnly day) =>
        Array.AsReadOnly(repository.Snapshot().Where(item => item.Day == day).ToArray());

    public WaitingListResult Add(DateOnly day, string patientId, string treatmentId)
    {
        if (!ValidSelection(day, patientId, treatmentId))
            return WaitingListResult.InvalidSelection;
        return repository.TryAdd(new(day, patientId, treatmentId)) ? WaitingListResult.Added : WaitingListResult.Duplicate;
    }

    public WaitingListResult Remove(DateOnly day, string patientId) =>
        repository.TryRemove(day, patientId) ? WaitingListResult.Removed : WaitingListResult.NotFound;

    private bool ValidSelection(DateOnly day, string patientId, string treatmentId) =>
        AppointmentFixture.IsDemoDay(day) && directory.Snapshot().Any(item => item.Active && item.Id == patientId) &&
        AppointmentFixture.Treatments.Any(item => item.Id == treatmentId);
}
