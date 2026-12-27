using System.Collections.Generic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

// Single-process synthetic repository boundary; no durability or distributed concurrency guarantees.
public interface IAppointmentRepository
{
    IReadOnlyList<Appointment> Snapshot();
    IReadOnlyList<AppointmentHistoryEntry> History();
    void Reset();
    bool TryAdd(Appointment appointment);
    bool TryReplace(Appointment expected, Appointment replacement);
}
