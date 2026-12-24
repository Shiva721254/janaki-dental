using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Janaki.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task SyncHttpRequiresCsrfReturnsOriginalReceiptAndDeniesBlockedDevice()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        await using var factory = CreateAppointmentApiFactory().WithWebHostBuilder(builder => builder.ConfigureServices(s => s.AddSingleton<ISyncReceiptKeyProvider>(key)));
        using var client = CreateSyncClient(factory, identity);
        var body = CreateSyncHttpBody(identity);
        await AssertHttpReceiptAsync(client, identity, body, key);
        await AssertHttpBlockAsync(client, identity, body, scope.ServiceProvider);
    }

    private static async Task AssertHttpReceiptAsync(HttpClient client, SyncTestIdentity identity, JsonObject body, SyntheticSyncKey key)
    {
        using var rejected = await client.PostAsJsonAsync("/api/v1/sync/operations", body);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var first = await PostSyncAsync(client, identity, body);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Contains("no-store", first.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        var receipt = await first.Content.ReadFromJsonAsync<SignedSyncReceipt>();
        Assert.True(key.Verify(receipt!));
        using var replay = await PostSyncAsync(client, identity, body);
        Assert.Equal(receipt, await replay.Content.ReadFromJsonAsync<SignedSyncReceipt>());
        Assert.Equal(1, key.SignCount);
    }

    private static async Task AssertHttpBlockAsync(HttpClient client, SyncTestIdentity identity, JsonObject body, IServiceProvider provider)
    {
        using var keys = await client.GetAsync("/api/v1/sync/receipt-keys");
        Assert.Equal(HttpStatusCode.OK, keys.StatusCode);
        Assert.Single((await keys.Content.ReadFromJsonAsync<SyncReceiptVerificationKey[]>())!);
        body["payload"]!["confirm_duplicate"] = true;
        using var mismatch = await PostSyncAsync(client, identity, body);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        await provider.GetRequiredService<IDeviceStore>().SetBlockedAsync(identity.Device, true, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/sync/receipt-keys")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/sync/operations", body)).StatusCode);
    }

    [Fact]
    public async Task SyncHttpFailsClosedWithoutSigningProvider()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        await using var factory = CreateAppointmentApiFactory();
        using var client = CreateSyncClient(factory, identity);
        var body = CreateSyncHttpBody(identity);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PostSyncAsync(client, identity, body)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/v1/sync/receipt-keys")).StatusCode);
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IPatientRepository>().FindAsync(body["resource_id"]!.GetValue<Guid>(), CancellationToken.None));
    }

    private static HttpClient CreateSyncClient(WebApplicationFactory<Janaki.Clinic.Api.Program> factory, SyncTestIdentity identity)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"janaki_session={identity.Token}");
        return client;
    }

    private static async Task<HttpResponseMessage> PostSyncAsync(HttpClient client, SyncTestIdentity identity, JsonObject body)
    {
        var (token, cookie) = await GetAppointmentCsrfAsync(client);
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/operations") { Content = JsonContent.Create(body) };
        message.Headers.Add("Cookie", $"janaki_session={identity.Token}; {cookie}");
        message.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(message);
    }

    private static JsonObject CreateSyncHttpBody(SyncTestIdentity identity) => new()
    {
        ["operation_id"] = Guid.NewGuid(),
        ["author_account_id"] = identity.Account,
        ["device_id"] = identity.Device,
        ["operation_type"] = "patient.create",
        ["resource_id"] = Guid.NewGuid(),
        ["expected_row_version"] = "0",
        ["payload"] = CreatePatientPayload()
    };

    private static JsonObject CreatePatientPayload() => new()
    {
        ["clinic_number"] = "HTTP-" + Guid.NewGuid().ToString("N"),
        ["full_name"] = "Synthetic HTTP Patient",
        ["phone"] = null,
        ["date_of_birth"] = null,
        ["notes_non_clinical"] = null,
        ["confirm_duplicate"] = false
    };
}
