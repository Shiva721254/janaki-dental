using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed class InMemoryAppointmentRepository : IAppointmentRepository
{
    private readonly Dictionary<string, Appointment> appointments =
        AppointmentFixture.CreateSeed().ToDictionary(item => item.Id, StringComparer.Ordinal);

    public IReadOnlyList<Appointment> Snapshot() =>
        Array.AsReadOnly(appointments.Values.ToArray());

    public bool TryAdd(Appointment appointment)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        return appointments.TryAdd(appointment.Id, appointment);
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
        return true;
    }
}