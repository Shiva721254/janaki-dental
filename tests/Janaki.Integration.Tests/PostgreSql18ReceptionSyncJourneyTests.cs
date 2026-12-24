using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Janaki.Contracts;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task ReceptionSyncJourneyRetainsOneBookingAndAuditsConflictAndReplay()
    {
        using var key = new SyntheticSyncKey();
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var identity = await SeedSyncIdentityAsync(scope.ServiceProvider, ClinicRole.Receptionist);
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        await using var factory = CreateAppointmentApiFactory().WithWebHostBuilder(builder => builder.ConfigureServices(s => s.AddSingleton<ISyncReceiptKeyProvider>(key)));
        using var client = CreateSyncClient(factory, identity);
        await VerifyReceptionJourneyAsync(client, identity, setup, key, scope.ServiceProvider);
    }

    private static async Task VerifyReceptionJourneyAsync(HttpClient client, SyncTestIdentity identity, BookingSetup setup,
        SyntheticSyncKey key, IServiceProvider provider)
    {
        var patient = CreateSyncHttpBody(identity);
        await AssertJourneyReplayAsync(client, identity, patient, key, "accepted");
        var booking = CreateJourneyBooking(patient, setup, provider.GetRequiredService<IClinicClock>().UtcNow);
        await AssertJourneyReplayAsync(client, identity, booking, key, "accepted");
        var conflict = CloneWithNewOperationAndResource(booking);
        await AssertJourneyReplayAsync(client, identity, conflict, key, "conflict");
        await AssertJourneyCopyAsync(client, patient, booking);
        await AssertJourneyAuditsAsync(provider, identity, patient, booking, conflict);
        Assert.Equal(3, key.SignCount);
    }

    private static JsonObject CreateJourneyBooking(JsonObject patient, BookingSetup setup, DateTimeOffset now)
    {
        var start = now.AddDays(1).AddTicks(-(now.Ticks % 10));
        var booking = CloneWithNewOperationAndResource(patient);
        booking["operation_type"] = "appointment.create";
        booking["payload"] = CreateJourneySlot(patient, setup, start);
        return booking;
    }

    private static JsonObject CreateJourneySlot(JsonObject patient, BookingSetup setup, DateTimeOffset start) => new()
    {
        ["patient_id"] = patient["resource_id"]!.DeepClone(),
        ["dentist_account_id"] = setup.Dentist,
        ["treatment_id"] = setup.Treatment,
        ["chair_number"] = 1,
        ["start_utc"] = start.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture),
        ["end_utc"] = start.AddMinutes(30).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture)
    };

    private static JsonObject CloneWithNewOperationAndResource(JsonObject source)
    {
        var result = (JsonObject)source.DeepClone();
        result["operation_id"] = Guid.NewGuid();
        result["resource_id"] = Guid.NewGuid();
        return result;
    }

    private static async Task<SignedSyncReceipt> ReadJourneyReceiptAsync(HttpClient client, SyncTestIdentity identity,
        JsonObject body, SyntheticSyncKey key, string outcome)
    {
        using var response = await PostSyncAsync(client, identity, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var receipt = await response.Content.ReadFromJsonAsync<SignedSyncReceipt>();
        Assert.NotNull(receipt);
        Assert.True(key.Verify(receipt));
        using var document = JsonDocument.Parse(WebEncoders.Base64UrlDecode(receipt.Payload));
        AssertJourneyReceipt(document.RootElement, body, outcome);
        return receipt;
    }

    private static void AssertJourneyReceipt(JsonElement receipt, JsonObject body, string outcome)
    {
        Assert.Equal(body["operation_id"]!.GetValue<Guid>(), receipt.GetProperty("operation_id").GetGuid());
        Assert.Equal(body["author_account_id"]!.GetValue<Guid>(), receipt.GetProperty("actor_account_id").GetGuid());
        Assert.Equal(body["device_id"]!.GetValue<string>(), receipt.GetProperty("device_id").GetString());
        Assert.Equal(outcome, receipt.GetProperty("outcome").GetString());
        if (outcome == "accepted") Assert.Equal("1", receipt.GetProperty("server_row_version").GetString());
    }

    private static async Task AssertJourneyReplayAsync(HttpClient client, SyncTestIdentity identity, JsonObject body,
        SyntheticSyncKey key, string outcome)
    {
        var initial = await ReadJourneyReceiptAsync(client, identity, body, key, outcome);
        var retry = await ReadJourneyReceiptAsync(client, identity, body, key, outcome);
        Assert.Equal(initial, retry);
    }

    private static async Task AssertJourneyCopyAsync(HttpClient client, JsonObject patient, JsonObject booking)
    {
        using var response = await client.GetAsync("/api/v1/offline-copy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var copy = await response.Content.ReadFromJsonAsync<OfflineCopyDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
        Assert.NotNull(copy);
        var person = Assert.Single(copy.Patients);
        Assert.Equal(patient["resource_id"]!.GetValue<Guid>(), person.PatientId);
        var slot = Assert.Single(copy.Appointments);
        Assert.Equal(booking["resource_id"]!.GetValue<Guid>(), slot.AppointmentId);
        Assert.Equal(person.PatientId, slot.PatientId);
    }

    private static async Task AssertJourneyAuditsAsync(IServiceProvider provider, SyncTestIdentity identity,
        JsonObject patient, JsonObject booking, JsonObject conflict)
    {
        var entries = await provider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        var own = entries.Where(e => e.ActorAccountId == identity.Account).ToArray();
        Assert.Single(own, e => e.Action == "patient.create" && e.ResourceId == patient["resource_id"]!.GetValue<Guid>().ToString("D") && e.Outcome == "accepted");
        Assert.Single(own, e => e.Action == "appointment.create" && e.ResourceId == booking["resource_id"]!.GetValue<Guid>().ToString("D") && e.Outcome == "accepted");
        Assert.Single(own, e => e.Action == "sync.operation" && e.ResourceId == conflict["operation_id"]!.GetValue<Guid>().ToString("D") && e.Outcome == "conflict");
        Assert.Equal(3, own.Count(e => e.Action == "sync.operation" && e.Outcome == "replayed"));
        Assert.Contains(own, e => e.Action == "patient.read" && e.ResourceId == patient["resource_id"]!.GetValue<Guid>().ToString("D"));
        Assert.Contains(own, e => e.Action == "offline_copy.read" && e.Outcome == "allowed");
    }
}
