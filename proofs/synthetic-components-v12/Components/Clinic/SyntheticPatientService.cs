using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public sealed class SyntheticPatientService(ISyntheticPatientRepository repository,
    ISyntheticClinicAppointmentReader? appointmentReader = null) : ISyntheticPatientService
{
    public IReadOnlyList<SyntheticPatient> Search(ClinicDemoRole role, string query)
    {
        var term = Regex.Replace(query.Trim(), @"\s+", " ");
        if (term.Length == 0)
            return [];
        return repository.Snapshot()
            .Where(patient => Visible(role, patient) && Matches(patient, term))
            .Take(50)
            .ToArray();
    }

    public SyntheticPatientProfile? GetProfile(ClinicDemoRole role, string clinicNumber)
    {
        var patient = repository.Snapshot().FirstOrDefault(candidate => Visible(role, candidate)
            && EqualsIgnoreCase(candidate.ClinicNumber, clinicNumber.Trim()));
        return patient is null ? null : new(patient.ClinicNumber, patient.Name, patient.Active);
    }

    public SyntheticEncounterPreparation? PrepareEncounter(ClinicDemoRole role, string clinicNumber)
    {
        if (role != ClinicDemoRole.Dentist)
            return null;
        var profile = GetProfile(role, clinicNumber);
        return profile is { Active: true } ? new(profile.ClinicNumber, profile.Name) : null;
    }


    public IReadOnlyList<SyntheticVisitEvent> GetVisitTimeline(ClinicDemoRole role, string clinicNumber)
    {
        var preparation = PrepareEncounter(role, clinicNumber);
        return preparation is null ? [] : SyntheticVisitTimeline.ForPatient(preparation.ClinicNumber);
    }

    public IReadOnlyList<SyntheticClinicAppointmentSummary> GetAppointments(ClinicDemoRole role, string clinicNumber)
    {
        var preparation = PrepareEncounter(role, clinicNumber);
        if (preparation is null || appointmentReader is null)
            return [];
        return Array.AsReadOnly(appointmentReader.FindForPatient(preparation.ClinicNumber)
            .Where(item => item.ClinicNumber == preparation.ClinicNumber).ToArray());
    }

    public SyntheticClinicAppointmentSummary? GetAppointmentReview(ClinicDemoRole role, string clinicNumber, string appointmentId)
    {
        var matches = GetAppointments(role, clinicNumber).Where(item => item.AppointmentId == appointmentId).Take(2).ToArray();
        return matches.Length == 1 && matches[0].CanReview ? matches[0] : null;
    }
    public RegistrationIssue ReviewRegistration(ClinicDemoRole role, SyntheticRegistrationDraft draft)
    {
        if (role != ClinicDemoRole.Receptionist)
            return RegistrationIssue.RestrictedRole;
        var normalized = Normalize(draft);
        var issue = Validate(normalized);
        return issue == RegistrationIssue.None ? DuplicateIssue(normalized) : issue;
    }

    public RegistrationOutcome ConfirmRegistration(ClinicDemoRole role, SyntheticRegistrationDraft draft)
    {
        var issue = ReviewRegistration(role, draft);
        if (issue != RegistrationIssue.None)
            return new(issue);
        var patient = repository.TryAdd(Normalize(draft));
        return patient is null ? new(RegistrationIssue.Duplicate) : new(RegistrationIssue.None, patient);
    }

    private static SyntheticRegistrationDraft Normalize(SyntheticRegistrationDraft draft)
        => new(draft.Name.Trim(), draft.PhoneToken.Trim());

    private static RegistrationIssue Validate(SyntheticRegistrationDraft draft)
    {
        if (!Regex.IsMatch(draft.Name, @"\ADemo Patient [A-Z]{1,3}\z"))
            return RegistrationIssue.InvalidName;
        if (!Regex.IsMatch(draft.PhoneToken, @"\ADEMO-[0-9]{4,8}\z"))
            return RegistrationIssue.InvalidToken;
        return RegistrationIssue.None;
    }

    private RegistrationIssue DuplicateIssue(SyntheticRegistrationDraft draft)
    {
        var existing = repository.Snapshot();
        if (existing.Any(p => EqualsIgnoreCase(p.Name, draft.Name)))
            return RegistrationIssue.DuplicateName;
        if (existing.Any(p => EqualsIgnoreCase(p.PhoneToken, draft.PhoneToken)))
            return RegistrationIssue.DuplicateToken;
        return RegistrationIssue.None;
    }

    private static bool Visible(ClinicDemoRole role, SyntheticPatient patient)
        => role == ClinicDemoRole.Receptionist || (role == ClinicDemoRole.Dentist && patient.AssignedToDemoDentist);

    private static bool Matches(SyntheticPatient patient, string term)
        => patient.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            || EqualsIgnoreCase(patient.ClinicNumber, term)
            || EqualsIgnoreCase(patient.PhoneToken, term);

    private static bool EqualsIgnoreCase(string left, string right)
        => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
