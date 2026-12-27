using System;
using System.Collections.Generic;
using System.Linq;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public sealed record AppointmentPatient(string Id, string Name, bool Active);

public interface IAppointmentPatientDirectory
{
    IReadOnlyList<AppointmentPatient> Snapshot();
}

public sealed class SharedSyntheticAppointmentPatientDirectory(ISyntheticPatientRepository repository) : IAppointmentPatientDirectory
{
    public IReadOnlyList<AppointmentPatient> Snapshot() =>
        Array.AsReadOnly(repository.Snapshot().Select(item => new AppointmentPatient(
            item.ClinicNumber, item.Name, item.Active)).ToArray());
}

internal sealed class FixtureAppointmentPatientDirectory : IAppointmentPatientDirectory
{
    public IReadOnlyList<AppointmentPatient> Snapshot() =>
        Array.AsReadOnly(AppointmentFixture.Patients.Select(item =>
            new AppointmentPatient(item.Id, item.Name, true)).ToArray());
}
