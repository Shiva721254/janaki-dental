using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed class InMemoryAppointmentRepository : IAppointmentRepository
{
    private readonly Dictionary<string, Appointment> appointments = new(StringComparer.Ordinal);
    private readonly List<AppointmentHistoryEntry> history = new();

    public InMemoryAppointmentRepository() => Reset();

    public void Reset()
    {
        appointments.Clear();
        history.Clear();
        foreach (var item in AppointmentFixture.CreateSeed())
        {
            appointments.Add(item.Id, item);
            Record(AppointmentHistoryAction.Seed, null, item);
        }
    }

    public IReadOnlyList<Appointment> Snapshot() =>
        Array.AsReadOnly(appointments.Values.ToArray());

    public IReadOnlyList<AppointmentHistoryEntry> History() =>
        Array.AsReadOnly(history.ToArray());

    public bool TryAdd(Appointment appointment)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (!appointments.TryAdd(appointment.Id, appointment))
            return false;
        Record(AppointmentHistoryAction.Booked, null, appointment);
        return true;
    }

    public bool TryReplace(Appointment expected, Appointment replacement)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(replacement);
        if (expected.Id != replacement.Id || !appointments.TryGetValue(expected.Id, out var current))
            return false;
        if (current != expected)
            return false;
        appointments[expected.Id] = replacement;
        Record(expected.Status != replacement.Status ? AppointmentHistoryAction.StatusChanged : AppointmentHistoryAction.Rescheduled,
            expected, replacement);
        return true;
    }

    private void Record(AppointmentHistoryAction action, Appointment? previous, Appointment current) =>
        history.Add(new AppointmentHistoryEntry(history.Count + 1, action, previous, current));
}
