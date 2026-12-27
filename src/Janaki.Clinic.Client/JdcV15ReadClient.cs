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

public sealed class JdcV15ReadClient(HttpClient http) : IJdcV15ReadClient
{
    public Task<IReadOnlyList<PatientDetailsDto>> SearchPatientsAsync(string search, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(search);
        var query = Uri.EscapeDataString(search.Trim());
        return GetListAsync<PatientDetailsDto>($"api/v1/patients?search={query}", ct);
    }

    public Task<IReadOnlyList<AppointmentDto>> ListAppointmentsAsync(DateOnly clinicDate, CancellationToken ct) =>
        GetListAsync<AppointmentDto>($"api/v1/appointments?clinicDate={clinicDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", ct);

    private async Task<IReadOnlyList<T>> GetListAsync<T>(string relativeUri, CancellationToken ct) where T : class
    {
        using var response = await http.GetAsync(relativeUri, ct);
        response.EnsureSuccessStatusCode();
        try
        {
            var items = await response.Content.ReadFromJsonAsync<T[]>(cancellationToken: ct);
            if (items is null || items.Any(item => item is null)) throw new InvalidDataException("Invalid read endpoint list.");
            return items;
        }
        catch (JsonException) { throw new InvalidDataException("Invalid read endpoint JSON."); }
    }
}
