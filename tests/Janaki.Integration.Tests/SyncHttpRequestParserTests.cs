using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Janaki.Clinic.Api.Application;
using Janaki.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class SyncHttpRequestParserTests : IDisposable
{
    private readonly WebApplicationFactory<Janaki.Clinic.Api.Program> _factory = new WebApplicationFactory<Janaki.Clinic.Api.Program>()
        .WithWebHostBuilder(builder => builder.UseEnvironment("Testing"));

    private const string Envelope = """
        {"operation_id":"11111111-1111-1111-1111-111111111111","author_account_id":"22222222-2222-2222-2222-222222222222",
         "device_id":"synthetic-device","operation_type":"appointment.reschedule","resource_id":"33333333-3333-3333-3333-333333333333",
         "expected_row_version":"9007199254740993","payload":{"dentist_account_id":"44444444-4444-4444-4444-444444444444",
         "treatment_id":null,"chair_number":1,"start_utc":"2026-12-24T08:30:00.123456Z","end_utc":"2026-12-24T14:45:00+05:45"}}
        """;

    [Fact]
    public void StrictParserPreservesExactLongVersionAndExplicitInstants()
    {
        var result = Parse(Envelope);
        var reschedule = Assert.IsType<SyncAppointmentReschedule>(result.Mutation);
        Assert.Equal(9007199254740993L, reschedule.Request.ExpectedRowVersion);
        Assert.Equal(1234560L, reschedule.Request.Slot.StartUtc.Ticks % TimeSpan.TicksPerSecond);
        Assert.Equal(TimeSpan.FromMinutes(345), reschedule.Request.Slot.EndUtc.Offset);
        Assert.Null(reschedule.Request.Slot.TreatmentId);
    }

    [Theory]
    [InlineData("\"9007199254740993\"", "9007199254740993")]
    [InlineData("\"9007199254740993\"", "\"09007199254740993\"")]
    [InlineData("\"9007199254740993\"", "\"9223372036854775808\"")]
    [InlineData("\"9007199254740993\"", "\"0\"")]
    [InlineData("\"chair_number\":1", "\"chair_number\":1,\"chair_number\":2")]
    [InlineData("\"chair_number\":1", "\"chair_number\":1,\"unexpected\":2")]
    [InlineData("\"chair_number\":1", "\"Chair_Number\":1")]
    [InlineData(".123456Z", ".1234567Z")]
    [InlineData(".123456Z", ".123456")]
    [InlineData("appointment.reschedule", "clinical.update")]
    [InlineData("\"device_id\":\"synthetic-device\"", "\"device_id\":\"synthetic-device\",\"device_id\":\"other\"")]
    [InlineData("\"device_id\":\"synthetic-device\"", "\"device_id\":\"synthetic-device\",\"payload_hash\":\"forged\"")]
    public void StrictParserRejectsAmbiguousOrUnsupportedInput(string original, string replacement) =>
        Assert.Throws<ArgumentException>(() => Parse(Envelope.Replace(original, replacement, StringComparison.Ordinal)));

    [Theory]
    [InlineData("patient.create", "0", "{\"clinic_number\":\"SYNTH\",\"full_name\":\"Synthetic Patient\",\"phone\":null,\"date_of_birth\":null,\"notes_non_clinical\":null,\"confirm_duplicate\":false}", typeof(SyncPatientCreate))]
    [InlineData("patient.update", "1", "{\"full_name\":\"Synthetic Patient\",\"phone\":null,\"date_of_birth\":\"2000-01-01\",\"notes_non_clinical\":null,\"confirm_duplicate\":true}", typeof(SyncPatientUpdate))]
    [InlineData("patient.deactivate", "1", "{}", typeof(SyncPatientDeactivate))]
    [InlineData("appointment.create", "0", "{\"patient_id\":\"55555555-5555-5555-5555-555555555555\",\"dentist_account_id\":\"44444444-4444-4444-4444-444444444444\",\"treatment_id\":null,\"chair_number\":2,\"start_utc\":\"2026-12-24T08:30:00Z\",\"end_utc\":\"2026-12-24T09:00:00Z\"}", typeof(SyncAppointmentCreate))]
    [InlineData("appointment.status", "1", "{\"status\":\"cancelled\"}", typeof(SyncAppointmentStatus))]
    public void StrictParserMapsEachSupportedOperation(string operation, string version, string payload, Type expected)
    {
        var body = JsonNode.Parse(Envelope)!.AsObject();
        body["operation_type"] = operation;
        body["expected_row_version"] = version;
        body["payload"] = JsonNode.Parse(payload);
        Assert.Equal(expected, Parse(body.ToJsonString()).Mutation.GetType());
    }

    [Theory]
    [InlineData("/api/v1/sync/receipt-keys")]
    [InlineData("/api/v1/offline-copy")]
    public async Task BootstrapEndpointsDenyMissingAndInvalidSessionWithoutCache(string path)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var missing = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Contains("no-store", missing.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        client.DefaultRequestHeaders.Add("Cookie", "janaki_session=synthetic-invalid-token");
        using var invalid = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, invalid.StatusCode);
    }

    private SyncOperationRequest Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return _factory.Services.GetRequiredService<ISyncHttpRequestParser>().Parse(document.RootElement);
    }

    public void Dispose() => _factory.Dispose();
}
