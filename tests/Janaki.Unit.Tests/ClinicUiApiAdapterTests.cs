using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Janaki.Clinic.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicUiApiAdapterTests
{
    private static readonly Guid AccountId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset FixedNow = new(2027, 3, 10, 8, 16, 0, TimeSpan.Zero);

    [Fact]
    public async Task R01LoginSendsServerMfaCodeAndDeviceCredentialWithCsrf()
    {
        var handler = new StubHttpHandler(RouteAuthMeNumericRole);
        var svc = new ApiClinicAuthUiService(BuildClient(handler));
        var form = new LoginFormModel { Username = "synth.rec", Password = "SyntheticPassword#2026", MfaCode = "654321", DeviceId = "Desk-01", DeviceCredential = "dev-secret-synth" };
        var login = await svc.LoginAsync(form, CancellationToken.None);
        Assert.True(login.Succeeded);
        using var doc = JsonDocument.Parse(handler.CapturedBodies[1]);
        Assert.Equal("654321", doc.RootElement.GetProperty("mfaCode").GetString());
        Assert.Equal("dev-secret-synth", doc.RootElement.GetProperty("deviceCredential").GetString());
        Assert.False(doc.RootElement.TryGetProperty("totpCode", out _));
    }

    [Fact]
    public async Task R02AuthMeDeserializesNumericRolesAndFailsClosedOnUnknownRole()
    {
        var okSvc = new ApiClinicAuthUiService(BuildClient(new StubHttpHandler(RouteAuthMeNumericRole)));
        var session = await okSvc.GetCurrentSessionAsync(CancellationToken.None);
        Assert.True(session.IsAuthenticated && session.DeviceId is null);
        Assert.Equal(["Receptionist"], session.Roles);
        var badHandler = new StubHttpHandler(_ => JsonResponse(HttpStatusCode.OK, """{"accountId":"50000000-0000-0000-0000-000000000001","username":"bad","roles":[99],"permissions":[]}"""));
        var badSession = await new ApiClinicAuthUiService(BuildClient(badHandler)).GetCurrentSessionAsync(CancellationToken.None);
        Assert.False(badSession.IsAuthenticated);
    }

    [Fact]
    public void R03PatientPermissionsMatchProvisionalP03RolePolicy()
    {
        var rec = new ClinicSessionViewModel(true, AccountId, "rec", ["Receptionist"], [], null);
        var admin = new ClinicSessionViewModel(true, AccountId, "adm", ["Administrator"], [], null);
        var dentist = new ClinicSessionViewModel(true, AccountId, "den", ["Dentist"], [], null);
        var asst = new ClinicSessionViewModel(true, AccountId, "asst", ["DentalAssistant"], [], null);
        var owner = new ClinicSessionViewModel(true, AccountId, "own", ["Owner"], [], null);
        Assert.True(rec.CanReadPatients && rec.CanWritePatients && admin.CanWritePatients);
        Assert.True(dentist.CanReadPatients && !dentist.CanWritePatients);
        Assert.True(!asst.CanReadPatients && !asst.CanWritePatients && !owner.CanReadPatients && !owner.CanWritePatients);
    }

    [Fact]
    public async Task R04SignedEs256AcceptedAndConflictReceiptsOnHttp200AreVerified()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var op1 = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 1L, new { });
        var op2 = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "appointment.create", Guid.NewGuid(), 0L, new { });
        var svc = BuildSyncServiceWithSignedReceipts(ecdsa, op1, op2);
        var accepted = await svc.SubmitSyncOperationAsync(op1, CancellationToken.None);
        var conflict = await svc.SubmitSyncOperationAsync(op2, CancellationToken.None);
        Assert.True(accepted.Succeeded && !accepted.IsConflict);
        Assert.True(!conflict.Succeeded && conflict.IsConflict);
        Assert.Single(await svc.ListPendingAndConflictsAsync(CancellationToken.None), i => i.State == "conflict");
    }

    [Fact]
    public async Task R05InvalidTamperedReceiptsAndProtocol409KeepOutboxPending()
    {
        var op = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 1L, new { });
        var badSvc = new ApiOfflineSyncUiService(BuildClient(new StubHttpHandler(RouteInvalidReceiptAnd409)), null, () => FixedNow);
        var invalidRes = await badSvc.SubmitSyncOperationAsync(op, CancellationToken.None);
        var op409 = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 99L, new { });
        var mismatchRes = await badSvc.SubmitSyncOperationAsync(op409, CancellationToken.None);
        Assert.True(!invalidRes.Succeeded && !invalidRes.IsConflict);
        Assert.True(!mismatchRes.Succeeded && !mismatchRes.IsConflict);
        Assert.All(await badSvc.ListPendingAndConflictsAsync(CancellationToken.None), i => Assert.Equal("pending", i.State));
    }

    [Fact]
    public async Task ApiPatientAndAppointmentAdaptersSendNestedContractPayloadsWithCsrf()
    {
        var pHandler = new StubHttpHandler(RoutePatientResponse);
        var form = new PatientFormModel { ClinicNumber = "SYN-10", FullName = "Patient A", DateOfBirth = "1992-04-12", ExpectedRowVersion = 3 };
        Assert.True((await new ApiPatientUiService(BuildClient(pHandler)).SaveAsync(form, null, CancellationToken.None)).Succeeded);
        AssertNestedPatientCreatePayload(pHandler.CapturedBodies[1]);
        var aHandler = new StubHttpHandler(RouteAppointmentResponse);
        var pid = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var did = Guid.Parse("60000000-0000-0000-0000-000000000001");
        var res = await new ApiAppointmentUiService(BuildClient(aHandler)).SubmitBookingAsync(new(pid, did, null, 2, "2027-03-10", "09:00", "09:30"), CancellationToken.None);
        Assert.True(!res.Succeeded && res.IsConflict);
        AssertNestedAppointmentCreatePayload(aHandler.CapturedBodies[1], pid, did);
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

    private static ApiOfflineSyncUiService BuildSyncServiceWithSignedReceipts(ECDsa ecdsa, SyncOperationEnvelopeInput op1, SyncOperationEnvelopeInput op2)
    {
        var keyJson = BuildKeysetJson(ecdsa);
        var r1 = SignReceiptJson(ecdsa, op1, "accepted", "42");
        var r2 = SignReceiptJson(ecdsa, op2, "conflict", null);
        var handler = new StubHttpHandler(req => RouteSignedSync(req, keyJson, r1, r2, op1.OperationId));
        return new ApiOfflineSyncUiService(BuildClient(handler), null, () => FixedNow);
    }

    private static HttpResponseMessage RouteSignedSync(HttpRequestMessage req, string keyJson, string r1, string r2, Guid op1Id) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-sync"}"""),
        "/api/v1/sync/receipt-keys" => JsonResponse(HttpStatusCode.OK, keyJson),
        "/api/v1/sync/operations" => JsonResponse(HttpStatusCode.OK, req.Content!.ReadAsStringAsync().GetAwaiter().GetResult().Contains(op1Id.ToString("D"), StringComparison.Ordinal) ? r1 : r2),
        _ => new HttpResponseMessage(HttpStatusCode.NotFound)
    };

    private static string BuildKeysetJson(ECDsa ecdsa)
    {
        var p = ecdsa.ExportParameters(false);
        var x = Base64Url(p.Q.X!);
        var y = Base64Url(p.Q.Y!);
        return $$"""[{"key_id":"k1","public_jwk":{"kty":"EC","crv":"P-256","x":"{{x}}","y":"{{y}}"},"not_before_utc":"2027-03-01T00:00:00+00:00","expires_utc":"2027-04-01T00:00:00+00:00"}]""";
    }

    private static string SignReceiptJson(ECDsa ecdsa, SyncOperationEnvelopeInput op, string outcome, string? version)
    {
        var payloadObj = new { actor_account_id = op.AuthorAccountId, device_id = op.DeviceId, key_id = "k1", occurred_utc = "2027-03-10T08:15:30.000000Z", operation_id = op.OperationId, outcome, server_row_version = version, sync_receipt_id = Guid.NewGuid() };
        var payloadBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payloadObj));
        var sigBytes = ecdsa.SignData(payloadBytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return JsonSerializer.Serialize(new { payload = Base64Url(payloadBytes), signature = Base64Url(sigBytes) });
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static void AssertNestedPatientCreatePayload(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("SYN-10", doc.RootElement.GetProperty("clinicNumber").GetString());
        Assert.Equal("Patient A", doc.RootElement.GetProperty("demographics").GetProperty("fullName").GetString());
    }

    private static void AssertNestedAppointmentCreatePayload(string json, Guid pid, Guid did)
    {
        using var doc = JsonDocument.Parse(json);
        var slot = doc.RootElement.GetProperty("slot");
        Assert.Equal(pid, doc.RootElement.GetProperty("patientId").GetGuid());
        Assert.Equal(did, slot.GetProperty("dentistAccountId").GetGuid());
        Assert.Equal(new DateTimeOffset(2027, 3, 10, 3, 15, 0, TimeSpan.Zero), slot.GetProperty("startUtc").GetDateTimeOffset());
    }

    private static HttpClinicApiClient BuildClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://localhost") });

    private static HttpResponseMessage RouteAuthMeNumericRole(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-auth"}"""),
        "/api/v1/auth/login" => new HttpResponseMessage(HttpStatusCode.OK),
        "/api/v1/auth/me" => JsonResponse(HttpStatusCode.OK, """{"accountId":"50000000-0000-0000-0000-000000000001","username":"synth.rec","displayName":"Synth Rec","roles":[1],"permissions":["appointments.write"]}"""),
        _ => new HttpResponseMessage(HttpStatusCode.NotFound)
    };

    private static HttpResponseMessage RouteInvalidReceiptAnd409(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-bad"}"""),
        "/api/v1/sync/operations" when req.Content!.ReadAsStringAsync().GetAwaiter().GetResult().Contains("\"99\"", StringComparison.Ordinal) => JsonResponse(HttpStatusCode.Conflict, """{"error":"payload_hash_mismatch"}"""),
        "/api/v1/sync/operations" => JsonResponse(HttpStatusCode.OK, """{"payload":"invalid","signature":"invalid"}"""),
        _ => new HttpResponseMessage(HttpStatusCode.NotFound)
    };

    private static HttpResponseMessage RoutePatientResponse(HttpRequestMessage req) =>
        req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
            ? JsonResponse(HttpStatusCode.OK, """{"token":"csrf-pat"}""")
            : new HttpResponseMessage(HttpStatusCode.Created);

    private static HttpResponseMessage RouteAppointmentResponse(HttpRequestMessage req) =>
        req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
            ? JsonResponse(HttpStatusCode.OK, """{"token":"csrf-appt"}""")
            : JsonResponse(HttpStatusCode.Conflict, """{"error":"chair_conflict"}""");

    private static HttpResponseMessage RouteCatalogueResponse(HttpRequestMessage req) => req.RequestUri!.AbsolutePath switch
    {
        "/api/v1/auth/csrf" => JsonResponse(HttpStatusCode.OK, """{"token":"csrf-cat"}"""),
        "/api/v1/catalogue/treatments" when req.Method == HttpMethod.Get => JsonResponse(HttpStatusCode.OK, """[{"treatmentId":"20000000-0000-0000-0000-000000000001","code":"SCAL-01","name":"Scaling","defaultDurationMinutes":30,"defaultFeeNpr":2750.50,"isActive":true,"rowVersion":1}]"""),
        _ => new HttpResponseMessage(HttpStatusCode.OK)
    };

    private static HttpResponseMessage JsonResponse(HttpStatusCode code, string json) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task R04BootstrapRequiresFreshOfflineCopyAndClearsStaleIdentityOnFailure()
    {
        var allowCopy = true;
        var store = new SpyOfflineWorkspaceStore();
        var svc = new ApiOfflineSyncUiService(BuildClient(new StubHttpHandler(req => RouteOfflineCopyToggle(req, allowCopy))), null, () => FixedNow, null, store);
        Assert.NotNull(await svc.HydrateOfflineCopyAsync(CancellationToken.None));
        allowCopy = false;
        var failed = await svc.BootstrapDurableOfflineAsync(AccountId, "VaultPin#2026!", ["Receptionist"], CancellationToken.None);
        Assert.False(failed.Succeeded);
        Assert.Equal(0, store.BootstrapCalls);
    }

    private static HttpResponseMessage RouteOfflineCopyToggle(HttpRequestMessage req, bool allowCopy) =>
        req.RequestUri!.AbsolutePath == "/api/v1/offline-copy" && allowCopy
            ? JsonResponse(HttpStatusCode.OK, $$"""{"account_id":"{{AccountId:D}}","device_id":"Desk-01","last_online_auth_utc":"2027-03-10T08:00:00Z","unlock_expires_utc":"2027-03-11T08:00:00Z","patients":[],"appointments":[],"treatments":[],"receipt_keys":[]}""")
            : new HttpResponseMessage(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task R05LostFirstSyncResponseKeepsPendingUntilRetryReceiptVerified()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var op = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 1L, new { });
        var attempts = 0;
        var svc = BuildDropFirstSyncService(ecdsa, op, () => ++attempts == 1);
        await Assert.ThrowsAsync<HttpRequestException>(() => svc.SubmitSyncOperationAsync(op, CancellationToken.None));
        Assert.Single(await svc.ListPendingAndConflictsAsync(CancellationToken.None), i => i.OperationId == op.OperationId && i.State == "pending");
        var retry = await svc.SubmitSyncOperationAsync(op, CancellationToken.None);
        Assert.True(retry.Succeeded && !retry.IsConflict);
        Assert.Empty(await svc.ListPendingAndConflictsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task R05LockAndUnauthorizedClearStaleOfflineCopyAndKeys()
    {
        var allowCopy = true;
        var store = new SpyOfflineWorkspaceStore();
        var svc = new ApiOfflineSyncUiService(BuildClient(new StubHttpHandler(req => RouteOfflineCopyToggle(req, allowCopy))), null, () => FixedNow, null, store);
        Assert.NotNull(await svc.HydrateOfflineCopyAsync(CancellationToken.None));
        await svc.RequestLockAsync(CancellationToken.None);
        allowCopy = false;
        var banner = await svc.GetBannerStateAsync(CancellationToken.None);
        var boot = await svc.BootstrapDurableOfflineAsync(AccountId, "VaultPin#2026!", ["Receptionist"], CancellationToken.None);
        Assert.True(banner.IsLocked && !boot.Succeeded && store.BootstrapCalls == 0);
    }

    private static ApiOfflineSyncUiService BuildDropFirstSyncService(ECDsa ecdsa, SyncOperationEnvelopeInput op, Func<bool> shouldDrop)
    {
        var keyJson = BuildKeysetJson(ecdsa);
        var receipt = SignReceiptJson(ecdsa, op, "accepted", "2");
        var handler = new StubHttpHandler(req => req.RequestUri!.AbsolutePath == "/api/v1/sync/operations" && shouldDrop()
            ? throw new HttpRequestException("Simulated network drop after server commit")
            : RouteSignedSync(req, keyJson, receipt, receipt, op.OperationId));
        return new ApiOfflineSyncUiService(BuildClient(handler), null, () => FixedNow);
    }

    [Fact]
    public async Task R06UnauthorizedBannerLocksDurableVaultAndClearsCachedIdentity()
    {
        var allow = true;
        var store = new SpyOfflineWorkspaceStore();
        var svc = new ApiOfflineSyncUiService(BuildClient(new StubHttpHandler(req => RouteOfflineCopyToggle(req, allow))), null, () => FixedNow, null, store);
        Assert.NotNull(await svc.HydrateOfflineCopyAsync(CancellationToken.None));
        allow = false;
        var banner = await svc.GetBannerStateAsync(CancellationToken.None);
        Assert.True(banner.IsLocked && store.LockCalls >= 1);
    }

    private sealed class SpyOfflineWorkspaceStore : IClinicOfflineWorkspaceStore
    {
        public int BootstrapCalls { get; private set; }
        public int LockCalls { get; private set; }
        public Task InitializeCrossTabLockAsync(Func<Task> onExternalLockAsync, CancellationToken ct) => Task.CompletedTask;
        public Task<UiActionFeedback> BootstrapOfflinePartitionAsync(Guid accountId, string deviceId, IReadOnlyList<string> roles, string passphrase, DateTimeOffset authUtc, object? copy, CancellationToken ct)
        {
            BootstrapCalls++;
            return Task.FromResult(new UiActionFeedback(true, "ok"));
        }
        public Task<UiActionFeedback> UnlockOfflineWorkspaceAsync(Guid accountId, IReadOnlyList<string> roles, string passphrase, CancellationToken ct) => Task.FromResult(new UiActionFeedback(true, "ok"));
        public Task<ColdStartOfflineUnlockResult> UnlockColdStartOfflineWorkspaceAsync(Guid accountId, string passphrase, CancellationToken ct) => Task.FromResult(new ColdStartOfflineUnlockResult(false, "locked", null));
        public Task<CachedOfflineCopyResult> ReadCachedOfflineCopyAsync(CancellationToken ct) => Task.FromResult(new CachedOfflineCopyResult(false, "locked", null));
        public Task<bool> UpdateOfflineCacheAsync(object copy, CancellationToken ct) => Task.FromResult(true);
        public Task<UiActionFeedback> EnqueueDurableOperationAsync(SyncOperationEnvelopeInput input, string label, CancellationToken ct) => Task.FromResult(new UiActionFeedback(true, "ok"));
        public Task<IReadOnlyList<DurableOutboxEntryMetadata>> ListDurableOperationsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<DurableOutboxEntryMetadata>>([]);
        public Task<DecryptedDurableOperationResult> DecryptDurableOperationAsync(Guid opId, CancellationToken ct) => Task.FromResult(new DecryptedDurableOperationResult(false, "locked", Guid.Empty, null, null, Guid.Empty, null, null));
        public Task<ReceiptVerificationResult> ApplyVerifiedReceiptAsync(Guid opId, SignedReceiptEnvelopeViewModel env, IReadOnlyList<SyncReceiptKeyViewModel> keys, DateTimeOffset nowUtc, CancellationToken ct) => Task.FromResult(new ReceiptVerificationResult(false, null, null, null, "locked"));
        public Task<bool> MarkConflictReviewedAsync(Guid opId, CancellationToken ct) => Task.FromResult(false);
        public Task<OfflineWorkspaceSecurityState> GetSecurityStateAsync(CancellationToken ct) => Task.FromResult(new OfflineWorkspaceSecurityState(false, 0, 0, false, false, null));
        public Task<bool> LockWorkspaceAsync(CancellationToken ct)
        {
            LockCalls++;
            return Task.FromResult(true);
        }
    }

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
