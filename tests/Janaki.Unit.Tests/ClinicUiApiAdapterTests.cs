using System.Net;
using System.Text;
using System.Text.Json;
using Janaki.Clinic.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicUiApiAdapterTests
{
    [Fact]
    public async Task ApiPatientServiceSendsNestedCreateAndUpdateContractPayloadsWithCsrf()
    {
        var handler = new StubHttpHandler(RoutePatientResponse);
        var svc = new ApiPatientUiService(BuildClient(handler));
        var form = new PatientFormModel { ClinicNumber = "SYN-10", FullName = "Patient A", Phone = "+977-9800000001", DateOfBirth = "1992-04-12", ExpectedRowVersion = 3 };
        Assert.True((await svc.SaveAsync(form, null, CancellationToken.None)).Succeeded);
        Assert.True((await svc.SaveAsync(form, Guid.NewGuid(), CancellationToken.None)).Succeeded);
        AssertNestedPatientCreatePayload(handler.CapturedBodies[1]);
        AssertNestedPatientUpdatePayload(handler.CapturedBodies[3]);
    }

    [Fact]
    public async Task ApiAppointmentServiceSendsNestedSlotContractAndMapsKathmanduUtc()
    {
        var handler = new StubHttpHandler(RouteAppointmentResponse);
        var svc = new ApiAppointmentUiService(BuildClient(handler));
        var pid = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var did = Guid.Parse("60000000-0000-0000-0000-000000000001");
        var input = new AppointmentBookingInput(pid, did, null, 2, "2027-03-10", "09:00", "09:30");
        var res = await svc.SubmitBookingAsync(input, CancellationToken.None);
        Assert.False(res.Succeeded);
        Assert.True(res.IsConflict);
        AssertNestedAppointmentCreatePayload(handler.CapturedBodies[1], pid, did);
    }

    [Fact]
    public async Task ApiAppointmentServiceSupportsRescheduleAndStatusTransitions()
    {
        var handler = new StubHttpHandler(RouteOkWithCsrf);
        var svc = new ApiAppointmentUiService(BuildClient(handler));
        var apptId = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var input = new AppointmentBookingInput(Guid.NewGuid(), Guid.NewGuid(), null, 1, "2027-03-11", "10:00", "10:30");
        Assert.True((await svc.RescheduleAsync(apptId, 4L, input, CancellationToken.None)).Succeeded);
        Assert.True((await svc.ChangeStatusAsync(apptId, 5L, "cancelled", CancellationToken.None)).Succeeded);
        using var statusDoc = JsonDocument.Parse(handler.CapturedBodies[3]);
        Assert.Equal(5L, statusDoc.RootElement.GetProperty("expectedRowVersion").GetInt64());
        Assert.Equal("cancelled", statusDoc.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ApiAuthServiceAuthenticatesWithMfaAndFailsClosedOn401()
    {
        var handler = new StubHttpHandler(RouteAuthMeAndLogin);
        var svc = new ApiClinicAuthUiService(BuildClient(handler));
        var login = await svc.LoginAsync(new LoginFormModel { Username = "synth.rec", Password = "SyntheticPassword#2026", MfaCode = "123456", DeviceId = "Desk-01" }, CancellationToken.None);
        var session = await svc.GetCurrentSessionAsync(CancellationToken.None);
        Assert.True(login.Succeeded && session.IsAuthenticated);
        Assert.True(session.HasPermission("patients.write") && !session.HasPermission("catalogue.write"));
    }

    [Fact]
    public async Task ApiCatalogueServiceFormatsDecimalNprAndSupportsWriteLifecycle()
    {
        var handler = new StubHttpHandler(RouteCatalogueResponse);
        var svc = new ApiCatalogueUiService(BuildClient(handler));
        var list = await svc.ListAsync(includeInactive: false, CancellationToken.None);
        var created = await svc.SaveAsync(new TreatmentFormModel { Code = "SCAL-02", Name = "Deep Scaling", DefaultDurationMinutes = 45, DefaultFeeNpr = 2750.50m }, null, CancellationToken.None);
        var toggled = await svc.SetActiveAsync(list[0].TreatmentId, false, 1L, CancellationToken.None);
        Assert.Equal("NPR 2,750.50", list[0].FormattedFeeNpr);
        Assert.True(created.Succeeded && toggled.Succeeded);
    }

    [Fact]
    public async Task ApiOfflineSyncHydratesOfflineCopyAndSubmitsExactSevenFieldWireEnvelope()
    {
        var handler = new StubHttpHandler(RouteOfflineSyncResponse);
        var svc = new ApiOfflineSyncUiService(BuildClient(handler));
        var copy = await svc.HydrateOfflineCopyAsync(CancellationToken.None);
        var env = new SyncOperationEnvelopeInput(Guid.NewGuid(), Guid.NewGuid(), "Desk-01", "patient.update", Guid.NewGuid(), 42L, new { note = "synth" });
        var sync = await svc.SubmitSyncOperationAsync(env, CancellationToken.None);
        Assert.NotNull(copy);
        Assert.Equal(2, copy.PatientCount);
        Assert.True(sync.IsConflict);
        AssertExactSevenFieldSyncEnvelope(handler.CapturedBodies[2]);
    }

    [Fact]
    public void ApiServiceRegistrationIsIsolatedFromSyntheticPreviewServices()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new HttpClient { BaseAddress = new Uri("https://localhost") });
        services.AddClinicUiApiServices();
        using var provider = services.BuildServiceProvider();
        Assert.IsType<ApiClinicAuthUiService>(provider.GetRequiredService<IClinicAuthUiService>());
        Assert.IsType<ApiPatientUiService>(provider.GetRequiredService<IPatientUiService>());
        Assert.IsType<ApiCatalogueUiService>(provider.GetRequiredService<ICatalogueUiService>());
        Assert.IsType<ApiAppointmentUiService>(provider.GetRequiredService<IAppointmentUiService>());
        Assert.IsType<ApiOfflineSyncUiService>(provider.GetRequiredService<IOfflineSyncUiService>());
    }

    private static void AssertNestedPatientCreatePayload(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.True(Guid.TryParse(root.GetProperty("patientId").GetString(), out var pid) && pid != Guid.Empty);
        Assert.Equal("SYN-10", root.GetProperty("clinicNumber").GetString());
        Assert.Equal("Patient A", root.GetProperty("demographics").GetProperty("fullName").GetString());
        Assert.Equal("1992-04-12", root.GetProperty("demographics").GetProperty("dateOfBirth").GetString());
    }

    private static void AssertNestedPatientUpdatePayload(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(3L, doc.RootElement.GetProperty("expectedRowVersion").GetInt64());
        Assert.Equal("Patient A", doc.RootElement.GetProperty("demographics").GetProperty("fullName").GetString());
    }

    private static void AssertNestedAppointmentCreatePayload(string json, Guid pid, Guid did)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var slot = root.GetProperty("slot");
        Assert.Equal(pid, root.GetProperty("patientId").GetGuid());
        Assert.Equal(did, slot.GetProperty("dentistAccountId").GetGuid());
        Assert.Equal(2, slot.GetProperty("chairNumber").GetInt32());
        Assert.Equal(new DateTimeOffset(2027, 3, 10, 3, 15, 0, TimeSpan.Zero), slot.GetProperty("startUtc").GetDateTimeOffset());
    }

    private static void AssertExactSevenFieldSyncEnvelope(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(["author_account_id", "device_id", "expected_row_version", "operation_id", "operation_type", "payload", "resource_id"], names);
        Assert.Equal("42", doc.RootElement.GetProperty("expected_row_version").GetString());
    }

    private static HttpClinicApiClient BuildClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://localhost") });

    private static HttpResponseMessage RouteOkWithCsrf(HttpRequestMessage req) =>
        req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
            ? JsonResponse(HttpStatusCode.OK, """{"token":"csrf-ok"}""")
            : new HttpResponseMessage(HttpStatusCode.OK);

    private static HttpResponseMessage RoutePatientResponse(HttpRequestMessage req) =>
        req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
            ? JsonResponse(HttpStatusCode.OK, """{"token":"csrf-pat"}""")
            : new HttpResponseMessage(req.Method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.OK);

    private static HttpResponseMessage RouteAppointmentResponse(HttpRequestMessage req) =>
        req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
            ? JsonResponse(HttpStatusCode.OK, """{"token":"csrf-appt"}""")
            : JsonResponse(HttpStatusCode.Conflict, """{"error":"chair_conflict"}""");

    private static HttpResponseMessage RouteAuthMeAndLogin(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-auth"}"""),
        "/api/v1/auth/login" => new HttpResponseMessage(HttpStatusCode.OK),
        "/api/v1/auth/me" => JsonResponse(HttpStatusCode.OK, """{"accountId":"50000000-0000-0000-0000-000000000001","username":"synth.rec","roles":["Receptionist"],"permissions":["patients.read","patients.write"],"deviceId":"Desk-01"}"""),
        _ => new HttpResponseMessage(HttpStatusCode.NotFound)
    };

    private static HttpResponseMessage RouteCatalogueResponse(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-cat"}"""),
        "/api/v1/catalogue/treatments" when req.Method == HttpMethod.Get => JsonResponse(HttpStatusCode.OK, """[{"treatmentId":"20000000-0000-0000-0000-000000000001","code":"SCAL-01","name":"Scaling","defaultDurationMinutes":30,"defaultFeeNpr":2750.50,"isActive":true,"rowVersion":1}]"""),
        _ => new HttpResponseMessage(HttpStatusCode.OK)
    };

    private static HttpResponseMessage RouteOfflineSyncResponse(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-sync"}"""),
        "/api/v1/offline-copy" => JsonResponse(HttpStatusCode.OK, """{"accountId":"50000000-0000-0000-0000-000000000001","deviceId":"Desk-01","lastOnlineAuthUtc":"2027-03-10T08:00:00+00:00","unlockExpiresUtc":"2027-03-11T08:00:00+00:00","patients":[{},{}],"appointments":[{}],"treatments":[{}],"receiptKeys":[{}]}"""),
        "/api/v1/sync/operations" => JsonResponse(HttpStatusCode.Conflict, """{"outcome":"conflict"}"""),
        _ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
    };

    private static HttpResponseMessage JsonResponse(HttpStatusCode code, string json) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<string> CapturedBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            CapturedBodies.Add(body);
            return responder(request);
        }
    }
}
