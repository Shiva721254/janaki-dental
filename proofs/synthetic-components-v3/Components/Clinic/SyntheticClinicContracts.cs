using System.Collections.Generic;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public enum ClinicDemoRole
{
    Unknown,
    Receptionist,
    Dentist
}

public sealed record SyntheticPatient(
    string ClinicNumber, string Name, string PhoneToken, bool Active, bool AssignedToDemoDentist);

public sealed record SyntheticRegistrationDraft(string Name, string PhoneToken);

public enum RegistrationIssue
{
    None,
    RestrictedRole,
    InvalidName,
    InvalidToken,
    DuplicateName,
    DuplicateToken,
    Duplicate
}

public sealed record RegistrationOutcome(RegistrationIssue Issue, SyntheticPatient? Patient = null)
{
    public bool Succeeded => Issue == RegistrationIssue.None && Patient is not null;
}

public interface ISyntheticPatientRepository
{
    IReadOnlyList<SyntheticPatient> Snapshot();
    SyntheticPatient? TryAdd(SyntheticRegistrationDraft draft);
}

public interface ISyntheticPatientService
{
    IReadOnlyList<SyntheticPatient> Search(ClinicDemoRole role, string query);
    RegistrationIssue ReviewRegistration(ClinicDemoRole role, SyntheticRegistrationDraft draft);
    RegistrationOutcome ConfirmRegistration(ClinicDemoRole role, SyntheticRegistrationDraft draft);
}
