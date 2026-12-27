using System;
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

public sealed record SyntheticPatientProfile(string ClinicNumber, string Name, bool Active);

public sealed record SyntheticEncounterPreparation(string ClinicNumber, string PatientName);

public sealed record SyntheticVisitEvent(DateOnly Day, string Label);


public enum SyntheticClinicAppointmentStatus { Scheduled, CheckedIn, Completed, Cancelled }

public sealed record SyntheticClinicAppointmentSummary(string AppointmentId, string ClinicNumber,
    DateOnly Day, TimeOnly Start, SyntheticClinicAppointmentStatus Status)
{
    public bool CanReview => Status is SyntheticClinicAppointmentStatus.CheckedIn or SyntheticClinicAppointmentStatus.Completed;
}

public interface ISyntheticClinicAppointmentReader
{
    IReadOnlyList<SyntheticClinicAppointmentSummary> FindForPatient(string clinicNumber);
}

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
    SyntheticPatientProfile? GetProfile(ClinicDemoRole role, string clinicNumber);
    SyntheticEncounterPreparation? PrepareEncounter(ClinicDemoRole role, string clinicNumber);
    IReadOnlyList<SyntheticVisitEvent> GetVisitTimeline(ClinicDemoRole role, string clinicNumber);
    IReadOnlyList<SyntheticClinicAppointmentSummary> GetAppointments(ClinicDemoRole role, string clinicNumber);
    SyntheticClinicAppointmentSummary? GetAppointmentReview(ClinicDemoRole role, string clinicNumber, string appointmentId);
    RegistrationIssue ReviewRegistration(ClinicDemoRole role, SyntheticRegistrationDraft draft);
    RegistrationOutcome ConfirmRegistration(ClinicDemoRole role, SyntheticRegistrationDraft draft);
}
