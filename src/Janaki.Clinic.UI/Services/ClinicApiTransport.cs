using System.Net.Http.Json;
using System.Text.Json;

namespace Janaki.Clinic.UI.Services;

public interface IClinicApiClient
{
    Task<HttpResponseMessage> GetAsync(string relativeUrl, CancellationToken cancellationToken);

    Task<HttpResponseMessage> SendWithCsrfAsync(
        HttpMethod method,
        string relativeUrl,
        object? payload,
        CancellationToken cancellationToken);
}

public sealed class HttpClinicApiClient(HttpClient httpClient) : IClinicApiClient
{
    public Task<HttpResponseMessage> GetAsync(string relativeUrl, CancellationToken cancellationToken) =>
        httpClient.GetAsync(relativeUrl, cancellationToken);

    public async Task<HttpResponseMessage> SendWithCsrfAsync(
        HttpMethod method,
        string relativeUrl,
        object? payload,
        CancellationToken cancellationToken)
    {
        var csrfToken = await FetchCsrfTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(method, relativeUrl);
        request.Headers.Add("X-CSRF-TOKEN", csrfToken);
        if (payload is not null) request.Content = JsonContent.Create(payload);
        return await httpClient.SendAsync(request, cancellationToken);
    }

    private async Task<string> FetchCsrfTokenAsync(CancellationToken cancellationToken)
    {
        using var resp = await httpClient.GetAsync("/api/v1/auth/csrf", cancellationToken);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return doc.RootElement.GetProperty("token").GetString()
            ?? throw new InvalidOperationException("CSRF token missing from server response.");
    }
}
