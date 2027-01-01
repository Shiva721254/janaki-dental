using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Janaki.Contracts;

[assembly: InternalsVisibleTo("Janaki.Unit.Tests")]

namespace Janaki.Modules.Patients.Domain;

internal static partial class PatientRules
{
    internal static PatientDemographicsInput Normalize(PatientDemographicsInput input, DateOnly clinicToday)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.DateOfBirth > clinicToday) throw new ArgumentException("invalid_date_of_birth");
        return new PatientDemographicsInput(NormalizeName(input.FullName), NormalizePhone(input.Phone),
            input.DateOfBirth, NormalizeNotes(input.NotesNonClinical));
    }

    internal static string NormalizeName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Any(char.IsControl))
            throw new ArgumentException("invalid_patient_name");
        var name = WhitespacePattern().Replace(raw.Trim().Normalize(NormalizationForm.FormC), " ");
        if (name.Length > 200) throw new ArgumentException("invalid_patient_name");
        return name;
    }

    internal static string NormalizeClinicNumber(string? raw)
    {
        var number = (raw ?? string.Empty).Trim().ToUpperInvariant();
        if (number.Length is < 1 or > 64 || !ClinicNumberPattern().IsMatch(number))
            throw new ArgumentException("invalid_clinic_number");
        return number;
    }

    internal static string? NormalizePhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var phone = TelephoneSeparators().Replace(raw.Trim(), "");
        if (!PhonePattern().IsMatch(phone)) throw new ArgumentException("invalid_patient_phone");
        return phone;
    }

    internal static PatientSearchCriteria NormalizeSearch(string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return PatientSearchCriteria.ListAll;
        var name = NormalizeName(search);
        var phoneCandidate = TelephoneSeparators().Replace(name, "");
        return new PatientSearchCriteria(name, PhonePattern().IsMatch(phoneCandidate) ? phoneCandidate : null);
    }

    private static string NormalizeNotes(string? raw)
    {
        var notes = (raw ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        if (notes.Length > 500 || notes.Any(char.IsControl)) throw new ArgumentException("invalid_non_clinical_notes");
        return notes;
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespacePattern();

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ClinicNumberPattern();

    [GeneratedRegex(@"[ ()-]", RegexOptions.CultureInvariant)]
    private static partial Regex TelephoneSeparators();

    [GeneratedRegex(@"^\+?[0-9]{7,15}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}

internal enum PatientRegistryAccess
{
    Denied,
    AssignedRead,
    Manage
}

internal static class PatientRegistryPolicy
{
    internal static PatientRegistryAccess Resolve(StaffAccountSummaryDto? staff)
    {
        if (staff is null || !staff.IsActive) return PatientRegistryAccess.Denied;
        if (staff.Roles.Contains(ClinicRole.Receptionist) || staff.Roles.Contains(ClinicRole.Administrator))
            return PatientRegistryAccess.Manage;
        return staff.Roles.Contains(ClinicRole.Dentist) ? PatientRegistryAccess.AssignedRead : PatientRegistryAccess.Denied;
    }
}
