using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed class InMemoryAppointmentRepository : IAppointmentRepository
{
    private readonly Dictionary<string, Appointment> appointments =
        AppointmentFixture.CreateSeed().ToDictionary(item => item.Id, StringComparer.Ordinal);
    private readonly List<AppointmentHistoryEntry> history =
        AppointmentFixture.CreateSeed().Select((item, index) =>
            new AppointmentHistoryEntry(index + 1, AppointmentHistoryAction.Seed, null, item)).ToList();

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
