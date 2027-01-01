using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Contracts;

namespace Janaki.Clinic.Client;

public interface IJdcV15ReadClient
{
    Task<IReadOnlyList<PatientDetailsDto>> SearchPatientsAsync(string search, CancellationToken ct);
    Task<IReadOnlyList<AppointmentDto>> ListAppointmentsAsync(DateOnly clinicDate, CancellationToken ct);
}

public sealed record JdcV15ReadRequest(string Search, DateOnly ClinicDate);

public sealed record JdcV15ReadSnapshot(JdcV15ReadRequest Request, IReadOnlyList<PatientDetailsDto> Patients,
    IReadOnlyList<AppointmentDto> Appointments)
{
    public bool Matches(JdcV15ReadRequest current) => Request == current;

    public static async Task<JdcV15ReadSnapshot> RetrieveAsync(IJdcV15ReadClient reader, JdcV15ReadRequest request, CancellationToken ct)
    {
        var patientRead = reader.SearchPatientsAsync(request.Search, ct);
        var appointmentRead = reader.ListAppointmentsAsync(request.ClinicDate, ct);
        await Task.WhenAll(patientRead, appointmentRead);
        return new(request, await patientRead, await appointmentRead);
    }
}

public sealed class JdcV15ReadClient(HttpClient http) : IJdcV15ReadClient
{
    public Task<IReadOnlyList<PatientDetailsDto>> SearchPatientsAsync(string search, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(search);
        var query = Uri.EscapeDataString(search.Trim());
        return ReadPatientsAsync(query, ct);
    }

    private async Task<IReadOnlyList<PatientDetailsDto>> ReadPatientsAsync(string query, CancellationToken ct)
    {
        var patients = await GetListAsync<PatientDetailsDto>($"api/v1/patients?search={query}", patient => patient.PatientId, ct);
        if (patients.Any(patient => string.IsNullOrWhiteSpace(patient.ClinicNumber) || string.IsNullOrWhiteSpace(patient.FullName)))
            throw new InvalidDataException("Invalid patient identity labels.");
        if (patients.Select(patient => patient.ClinicNumber.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).Count() != patients.Count)
            throw new InvalidDataException("Duplicate patient clinic numbers.");
        return patients;
    }

    public async Task<IReadOnlyList<AppointmentDto>> ListAppointmentsAsync(DateOnly clinicDate, CancellationToken ct)
    {
        var date = clinicDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var appointments = await GetListAsync<AppointmentDto>($"api/v1/appointments?clinicDate={date}", row => row.AppointmentId, ct);
        if (appointments.Any(row => row.PatientId == Guid.Empty || row.ChairNumber <= 0 || row.EndUtc <= row.StartUtc
            || string.IsNullOrWhiteSpace(row.Status)))
            throw new InvalidDataException("Invalid appointment display fields.");
        return appointments;
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(string relativeUri, Func<T, Guid> identity, CancellationToken ct) where T : class
    {
        using var response = await http.GetAsync(relativeUri, ct);
        response.EnsureSuccessStatusCode();
        try
        {
            var items = await response.Content.ReadFromJsonAsync<T[]>(cancellationToken: ct);
            if (items is null || items.Any(item => item is null) || !HasUniqueIdentities(items, identity)) throw new InvalidDataException("Invalid read endpoint list.");
            return items;
        }
        catch (JsonException) { throw new InvalidDataException("Invalid read endpoint JSON."); }
    }

    private static bool HasUniqueIdentities<T>(T[] items, Func<T, Guid> identity)
    {
        var ids = items.Select(identity).ToArray();
        return ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Length;
    }
}
