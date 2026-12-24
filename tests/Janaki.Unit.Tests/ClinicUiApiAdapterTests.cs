using System.Net;
using System.Text;
using Janaki.Clinic.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicUiApiAdapterTests
{
    [Fact]
    public async Task ApiPatientServiceFetchesCsrfAndMapsCreatedConflictAndForbidden()
    {
        var handler = new StubHttpHandler(req => RoutePatientResponse(req));
        var svc = new ApiPatientUiService(BuildClient(handler));
        var created = await svc.SaveAsync(new PatientFormModel { ClinicNumber = "SYN-10", FullName = "Patient A" }, null, CancellationToken.None);
        var conflict = await svc.SaveAsync(new PatientFormModel { ClinicNumber = "SYN-DUP", FullName = "Dup" }, null, CancellationToken.None);
        var forbidden = await svc.SaveAsync(new PatientFormModel { ClinicNumber = "SYN-403", FullName = "Denied" }, null, CancellationToken.None);
        Assert.True(created.Succeeded && !conflict.Succeeded && conflict.IsConflict && !forbidden.Succeeded);
        Assert.Contains(handler.CapturedRequests, r => r.Method == HttpMethod.Post && r.Headers.Contains("X-CSRF-TOKEN"));
    }

    [Fact]
    public async Task ApiCatalogueServiceFormatsExactDecimalNprFeesWithoutFloatLoss()
    {
        var json = """[{"treatmentId":"20000000-0000-0000-0000-000000000001","code":"SCAL-01","name":"Scaling","defaultDurationMinutes":30,"defaultFeeNpr":2750.50,"isActive":true,"rowVersion":1}]""";
        var handler = new StubHttpHandler(_ => JsonResponse(HttpStatusCode.OK, json));
        var svc = new ApiCatalogueUiService(BuildClient(handler));
        var list = await svc.ListAsync(includeInactive: false, CancellationToken.None);
        Assert.Single(list);
        Assert.Equal("NPR 2,750.50", list[0].FormattedFeeNpr);
    }

    [Fact]
    public async Task ApiAppointmentServiceSurfacesVisibleChairConflictOn409()
    {
        var handler = new StubHttpHandler(req =>
            req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
                ? JsonResponse(HttpStatusCode.OK, """{"token":"csrf-123"}""")
                : JsonResponse(HttpStatusCode.Conflict, """{"error":"chair_conflict"}"""));
        var svc = new ApiAppointmentUiService(BuildClient(handler));
        var res = await svc.SubmitBookingAsync(Guid.NewGuid(), "Scaling", 1, "09:00", CancellationToken.None);
        Assert.False(res.Succeeded);
        Assert.True(res.IsConflict);
        Assert.Contains("409", res.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApiOfflineSyncServiceLocksOn401AndCallsLogoutWithCsrfOnLock()
    {
        var handler = new StubHttpHandler(RouteAuthResponse);
        var svc = new ApiOfflineSyncUiService(BuildClient(handler));
        var state = await svc.GetBannerStateAsync(CancellationToken.None);
        var reauth = await svc.RequestReauthenticateAsync(CancellationToken.None);
        var locked = await svc.RequestLockAsync(CancellationToken.None);
        Assert.True(state.IsLocked && reauth.IsLocked && locked.IsLocked);
        Assert.Contains(handler.CapturedRequests, r => r.RequestUri!.AbsolutePath == "/api/v1/auth/logout" && r.Headers.Contains("X-CSRF-TOKEN"));
    }

    [Fact]
    public void ApiServiceRegistrationIsIsolatedFromSyntheticPreviewServices()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new HttpClient { BaseAddress = new Uri("https://localhost") });
        services.AddClinicUiApiServices();
        using var provider = services.BuildServiceProvider();
        Assert.IsType<ApiPatientUiService>(provider.GetRequiredService<IPatientUiService>());
        Assert.IsType<ApiCatalogueUiService>(provider.GetRequiredService<ICatalogueUiService>());
        Assert.IsType<ApiAppointmentUiService>(provider.GetRequiredService<IAppointmentUiService>());
        Assert.IsType<ApiOfflineSyncUiService>(provider.GetRequiredService<IOfflineSyncUiService>());
    }

    private static HttpClinicApiClient BuildClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://localhost") });

    private static HttpResponseMessage RouteAuthResponse(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-logout"}"""),
        "/api/v1/auth/me" => new HttpResponseMessage(HttpStatusCode.Unauthorized),
        _ => new HttpResponseMessage(HttpStatusCode.NoContent)
    };

    private static HttpResponseMessage RoutePatientResponse(HttpRequestMessage req)
    {
        if (req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf") return JsonResponse(HttpStatusCode.OK, """{"token":"csrf-tok"}""");
        var body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
        if (body.Contains("SYN-DUP", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.Conflict);
        if (body.Contains("SYN-403", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.Forbidden);
        return new HttpResponseMessage(HttpStatusCode.Created);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode code, string json) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> CapturedRequests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CapturedRequests.Add(request);
            return Task.FromResult(responder(request));
        }
    }
}
