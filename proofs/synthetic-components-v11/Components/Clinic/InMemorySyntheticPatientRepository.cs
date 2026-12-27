using System;
using System.Collections.Generic;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public sealed class InMemorySyntheticPatientRepository : ISyntheticPatientRepository
{
    private readonly object _gate = new();
    private readonly List<SyntheticPatient> _patients =
    [
        new("JD-1001", "Demo Patient A", "DEMO-1001", true, true),
        new("JD-1002", "Demo Patient B", "DEMO-1002", true, false),
        new("JD-1003", "Demo Patient C", "DEMO-1003", true, true),
        new("JD-1004", "Demo Patient D", "DEMO-1004", false, false)
    ];

    public IReadOnlyList<SyntheticPatient> Snapshot()
    {
        lock (_gate)
            return _patients.ToArray();
    }

    public SyntheticPatient? TryAdd(SyntheticRegistrationDraft draft)
    {
        lock (_gate)
        {
            if (_patients.Any(p => Matches(p, draft)))
                return null;
            var patient = new SyntheticPatient($"JD-{1001 + _patients.Count}", draft.Name, draft.PhoneToken, true, false);
            _patients.Add(patient);
            return patient;
        }
    }

    private static bool Matches(SyntheticPatient patient, SyntheticRegistrationDraft draft)
    {
        return string.Equals(patient.Name, draft.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(patient.PhoneToken, draft.PhoneToken, StringComparison.OrdinalIgnoreCase);
    }
}
