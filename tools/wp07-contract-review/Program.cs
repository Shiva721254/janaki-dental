using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Janaki.Clinic.Api.Application;
using Janaki.Clinic.Api.Controllers;
using Janaki.Clinic.UI.Services;
using Janaki.Contracts;

await Review.ExecuteAsync();

static class Review
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly Guid AccountId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    private static int failures;

    public static async Task ExecuteAsync()
    {
        var probes = BuildProbes();
        foreach (var (name, probe) in probes) await CheckAsync(name, probe);
        Console.WriteLine($"Independent contract probes: {probes.Length - failures}/{probes.Length} passed; {failures} failed.");
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }

    private static (string Name, Func<Task<bool>> Probe)[] BuildProbes() =>
    [
        ("login request sends server MfaCode", LoginAsync),
        ("auth/me accepts actual enum role DTO", AuthMeAsync),
        ("patient role has correct UI write gating", PatientPermissionAsync),
        ("legacy mocked sync payload is rejected by real parser", RejectInvalidSyncFixtureAsync),
        ("valid sync update preserves the exact long version in the real parser", ValidSyncParserAsync),
        ("HTTP 200 signed conflict without verified context is not reported accepted", SignedConflictAsync),
        ("HTTP 200 invalid receipt is not reported accepted", InvalidReceiptAsync)
    ];

    private static async Task CheckAsync(string name, Func<Task<bool>> test)
    {
        var passed = await ObserveAsync(test);
        if (!passed) failures++;
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {name}");
    }

    private static async Task<bool> ObserveAsync(Func<Task<bool>> test)
    {
        try
        {
            return await test();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Observed exception: {ex.GetType().Name}");
            return false;
        }
    }

    private static async Task<bool> LoginAsync()
    {
        var fake = new CapturingApi();
        var service = new ApiClinicAuthUiService(fake);
        var form = new LoginFormModel { Username = "synthetic", Password = "SyntheticOnly", MfaCode = "123456", DeviceId = "Desk-01", DeviceCredential = "synthetic-device-secret" };
        await service.LoginAsync(form, CancellationToken.None);
        var dto = JsonSerializer.Deserialize<LoginRequest>(fake.Body!.Value, Web);
        Console.WriteLine($"Server DTO MFA field present: {!string.IsNullOrEmpty(dto?.MfaCode)}");
        return dto?.MfaCode == form.MfaCode;
    }

    private static async Task<bool> AuthMeAsync()
    {
        var dto = new AuthMeResponse(AccountId, "synthetic", "Synthetic Staff", [ClinicRole.Receptionist], [ClinicPermissions.AppointmentsWrite]);
        var fake = new CapturingApi { GetResponse = () => Response(dto) };
        var session = await new ApiClinicAuthUiService(fake).GetCurrentSessionAsync(CancellationToken.None);
        return session.IsAuthenticated && session.Roles.Count == 1;
    }

    private static Task<bool> PatientPermissionAsync()
    {
        var session = new ClinicSessionViewModel(true, AccountId, "synthetic", ["Receptionist"], [ClinicPermissions.AppointmentsWrite], null);
        return Task.FromResult(session.HasPermission("patients.write"));
    }

    private static async Task<bool> RejectInvalidSyncFixtureAsync()
    {
        var fake = new CapturingApi();
        var service = new ApiOfflineSyncUiService(fake);
        var input = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 42L, new { note = "synth" });
        await service.SubmitSyncOperationAsync(input, CancellationToken.None);
        try { _ = new SyncHttpRequestParser().Parse(fake.Body!.Value); return false; }
        catch (ArgumentException) { return true; }
    }

    private static async Task<bool> ValidSyncParserAsync()
    {
        var fake = new CapturingApi();
        var service = new ApiOfflineSyncUiService(fake);
        var payload = new { full_name = "Synthetic Patient", phone = (string?)null, date_of_birth = (string?)null, notes_non_clinical = (string?)null, confirm_duplicate = false };
        var input = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 9007199254740993L, payload);
        await service.SubmitSyncOperationAsync(input, CancellationToken.None);
        var mutation = new SyncHttpRequestParser().Parse(fake.Body!.Value).Mutation;
        return mutation is SyncPatientUpdate update && update.Request.ExpectedRowVersion == input.ExpectedRowVersion;
    }

    private static async Task<bool> InvalidReceiptAsync()
    {
        var fake = new CapturingApi { SendResponse = () => Response(new SignedSyncReceipt("invalid-payload", "invalid-signature")) };
        var service = new ApiOfflineSyncUiService(fake);
        var input = new SyncOperationEnvelopeInput(Guid.NewGuid(), AccountId, "Desk-01", "patient.update", Guid.NewGuid(), 1L, new { });
        var result = await service.SubmitSyncOperationAsync(input, CancellationToken.None);
        return !result.Succeeded;
    }
    private static async Task<bool> SignedConflictAsync()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText("wire-fixture.json"));
        var item = doc.RootElement.GetProperty("cases").EnumerateArray().Single(x => x.GetProperty("outcome").GetString() == "conflict");
        var receipt = JsonSerializer.Deserialize<SignedSyncReceipt>(item.GetProperty("envelope"), Web)!;
        var fake = new CapturingApi { SendResponse = () => Response(receipt) };
        var service = new ApiOfflineSyncUiService(fake);
        var result = await service.SubmitSyncOperationAsync(BuildInput(item), CancellationToken.None);
        Console.WriteLine($"Adapter reports success={result.Succeeded}, conflict={result.IsConflict}");
        return !result.Succeeded;
    }

    private static SyncOperationEnvelopeInput BuildInput(JsonElement item)
    {
        var binding = item.GetProperty("binding");
        return new(binding.GetProperty("operationId").GetGuid(), binding.GetProperty("actorAccountId").GetGuid(),
            binding.GetProperty("deviceId").GetString()!, "appointment.create", Guid.NewGuid(), 0, new { });
    }

    private static HttpResponseMessage Response(object dto) => new(HttpStatusCode.OK) { Content = JsonContent.Create(dto, options: Web) };
}

sealed class CapturingApi : IClinicApiClient
{
    public JsonElement? Body { get; private set; }
    public Func<HttpResponseMessage> GetResponse { get; init; } = () => new(HttpStatusCode.NotFound);
    public Func<HttpResponseMessage> SendResponse { get; init; } = () => new(HttpStatusCode.OK);
    public Task<HttpResponseMessage> GetAsync(string relativeUrl, CancellationToken cancellationToken) => Task.FromResult(GetResponse());

    public Task<HttpResponseMessage> SendWithCsrfAsync(HttpMethod method, string relativeUrl, object? payload, CancellationToken cancellationToken)
    {
        Body = JsonSerializer.SerializeToElement(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return Task.FromResult(SendResponse());
    }
}
