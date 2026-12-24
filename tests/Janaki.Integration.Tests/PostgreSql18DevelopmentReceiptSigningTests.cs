using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Janaki.Contracts;
using Janaki.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task ConfiguredDevelopmentSigningSurvivesApiRestartAndReplaysOriginalReceipt()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        using var files = new SyntheticReceiptKeyFiles(DateTimeOffset.UtcNow);
        var body = CreateSyncHttpBody(identity);
        var first = await ExecuteWithDevelopmentProviderAsync(files, identity, body);
        var replay = await ExecuteWithDevelopmentProviderAsync(files, identity, body);
        Assert.Equal(first.Receipt, replay.Receipt);
        Assert.Equal(first.Keys, replay.Keys);
        Assert.True(SyntheticReceiptKeyFiles.VerifyReceipt(replay.Keys.Single(k => k.KeyId == "active"), first.Receipt));
    }

    private async Task<(SignedSyncReceipt Receipt, SyncReceiptVerificationKey[] Keys)> ExecuteWithDevelopmentProviderAsync(
        SyntheticReceiptKeyFiles files, SyncTestIdentity identity, JsonObject body)
    {
        await using var factory = CreateDevelopmentSigningFactory(files);
        using var client = CreateSyncClient(factory, identity);
        using var response = await PostSyncAsync(client, identity, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var receipt = await response.Content.ReadFromJsonAsync<SignedSyncReceipt>();
        using var keysResponse = await client.GetAsync("/api/v1/sync/receipt-keys");
        Assert.Equal(HttpStatusCode.OK, keysResponse.StatusCode);
        var keys = (await keysResponse.Content.ReadFromJsonAsync<SyncReceiptVerificationKey[]>())!;
        await AssertDevelopmentOfflineKeysAsync(client, keys);
        return (receipt!, keys);
    }

    private static async Task AssertDevelopmentOfflineKeysAsync(HttpClient client, SyncReceiptVerificationKey[] keys)
    {
        using var response = await client.GetAsync("/api/v1/offline-copy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var offlineKeys = json.RootElement.GetProperty("receipt_keys").Deserialize<SyncReceiptVerificationKey[]>();
        Assert.Equal(keys, offlineKeys);
        Assert.Equal(2, keys.Length);
    }

    private WebApplicationFactory<Janaki.Clinic.Api.Program> CreateDevelopmentSigningFactory(SyntheticReceiptKeyFiles files) =>
        new WebApplicationFactory<Janaki.Clinic.Api.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:ClinicDb", RuntimeConnectionString());
            foreach (var setting in files.Settings())
                builder.UseSetting(setting.Key, setting.Value);
        });
}
