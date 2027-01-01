using System.Net;
using System.Net.Http.Json;
using System.Text;
using Janaki.Clinic.Client;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV15ReadClientTests
{
    private static readonly DateOnly ClinicDate = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);

    [Fact]
    public async Task PatientReadUsesEncodedExactQueryAndPreservesAcceptedDto()
    {
        var patient = new PatientDetailsDto(Guid.NewGuid(), "SYN-001", "Synthetic A & B", null,
            new DateOnly(2000, 1, 1), string.Empty, true, 3, Start, Start);
        using var http = CreateHttp("/api/v1/patients?search=Synthetic%20A%20%26%20B", () => JsonResponse(new[] { patient }));
        var result = await new JdcV15ReadClient(http).SearchPatientsAsync("  Synthetic A & B  ", CancellationToken.None);
        Assert.Equal(patient, Assert.Single(result));
    }

    [Fact]
    public async Task AppointmentReadUsesInvariantClinicDateAndPreservesAcceptedDto()
    {
        var appointment = new AppointmentDto(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
            2, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 4);
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => JsonResponse(new[] { appointment }));
        var result = await new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None);
        Assert.Equal(appointment, Assert.Single(result));
    }

    [Fact]
    public async Task EmptyReadReturnsEmptyListWithoutInventedRecords()
    {
        using var http = CreateHttp("/api/v1/patients?search=Synthetic%20Unknown", () => JsonResponse(Array.Empty<PatientDetailsDto>()));
        var result = await new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic Unknown", CancellationToken.None);
        Assert.Empty(result);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task NonSuccessReadRetainsHttpFailureInsteadOfReturningEmptyList(HttpStatusCode status)
    {
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => new HttpResponseMessage(status));
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None));
        Assert.Equal(status, exception.StatusCode);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("{}")]
    [InlineData("not-json")]
    public async Task InvalidResponseIsRejectedRatherThanTreatedAsEmptyList(string payload)
    {
        using var http = CreateHttp("/api/v1/patients?search=Synthetic", () => RawResponse(payload));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic", CancellationToken.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PatientListRejectsEmptyOrDuplicateIdentity(bool duplicate)
    {
        var patient = new PatientDetailsDto(Guid.NewGuid(), "SYN-001", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);
        var rows = duplicate ? new[] { patient, patient with { FullName = "Synthetic duplicate" } }
            : new[] { patient with { PatientId = Guid.Empty } };
        using var http = CreateHttp("/api/v1/patients?search=Synthetic", () => JsonResponse(rows));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic", CancellationToken.None));
    }

    [Theory]
    [InlineData(null, "Synthetic patient")]
    [InlineData("", "Synthetic patient")]
    [InlineData("  ", "Synthetic patient")]
    [InlineData("SYN-002", null)]
    [InlineData("SYN-002", "")]
    [InlineData("SYN-002", "  ")]
    public async Task PatientListRejectsInvalidIdentityLabels(string? clinicNumber, string? fullName)
    {
        var patient = new PatientDetailsDto(Guid.NewGuid(), "SYN-001", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);
        var invalid = patient with { PatientId = Guid.NewGuid(), ClinicNumber = clinicNumber!, FullName = fullName! };
        using var http = CreateHttp("/api/v1/patients?search=Synthetic", () => JsonResponse(new[] { patient, invalid }));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic", CancellationToken.None));
    }

    [Theory]
    [InlineData("clinicNumber", "SYN-001")]
    [InlineData("fullName", "Synthetic patient")]
    public async Task PatientListRejectsMissingIdentityLabel(string presentField, string value)
    {
        var row = new Dictionary<string, object> { ["patientId"] = Guid.NewGuid(), [presentField] = value };
        using var http = CreateHttp("/api/v1/patients?search=Synthetic", () => JsonResponse(new[] { row }));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic", CancellationToken.None));
    }

    [Theory]
    [InlineData("SYN-001")]
    [InlineData("syn-001")]
    [InlineData(" SYN-001 ")]
    [InlineData(" syn-001 ")]
    public async Task PatientListRejectsDistinctIdsWithDuplicateNormalizedClinicNumber(string clinicNumber)
    {
        var patient = new PatientDetailsDto(Guid.NewGuid(), "SYN-001", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);
        var duplicate = patient with { PatientId = Guid.NewGuid(), ClinicNumber = clinicNumber, FullName = "Synthetic second patient" };
        using var http = CreateHttp("/api/v1/patients?search=Synthetic", () => JsonResponse(new[] { patient, duplicate }));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic", CancellationToken.None));
    }

    [Fact]
    public async Task BlankSnapshotQueryStartsNoReads()
    {
        using var http = new HttpClient(new FakeReadHandler((_, _) => throw new InvalidOperationException("Unexpected read.")));
        http.BaseAddress = new Uri("https://synthetic.invalid/");
        var request = new JdcV15ReadRequest("  ", ClinicDate);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            JdcV15ReadSnapshot.RetrieveAsync(new JdcV15ReadClient(http), request, CancellationToken.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppointmentListRejectsEmptyOrDuplicateIdentity(bool duplicate)
    {
        var row = new AppointmentDto(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 2, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 4);
        var rows = duplicate ? new[] { row, row with { ChairNumber = 3 } } : new[] { row with { AppointmentId = Guid.Empty } };
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => JsonResponse(rows));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None));
    }

    [Theory]
    [InlineData("patient")]
    [InlineData("zero-chair")]
    [InlineData("negative-chair")]
    [InlineData("zero-duration")]
    [InlineData("reverse-duration")]
    [InlineData("null-status")]
    [InlineData("blank-status")]
    [InlineData("space-status")]
    public async Task AppointmentListRejectsInvalidDisplayFields(string invalidField)
    {
        var row = new AppointmentDto(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 2, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 4);
        var invalid = InvalidAppointment(row with { AppointmentId = Guid.NewGuid() }, invalidField);
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => JsonResponse(new[] { row, invalid }));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None));
    }

    [Fact]
    public async Task AppointmentListRejectsIdentityOnlyJsonObject()
    {
        var incomplete = new Dictionary<string, object> { ["appointmentId"] = Guid.NewGuid() };
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => JsonResponse(new[] { incomplete }));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None));
    }

    [Theory]
    [InlineData(AppointmentStatus.Scheduled)]
    [InlineData(AppointmentStatus.Completed)]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    [InlineData("Synthetic unknown status")]
    public async Task AppointmentListPreservesKnownAndUnknownNonblankStatus(string status)
    {
        var row = new AppointmentDto(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, null, 2, Start, Start.AddMinutes(30), status, 4);
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => JsonResponse(new[] { row }));
        var result = await new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None);
        Assert.Equal(row, Assert.Single(result));
    }

    private static AppointmentDto InvalidAppointment(AppointmentDto row, string field) => field switch
    {
        "patient" => row with { PatientId = Guid.Empty },
        "zero-chair" => row with { ChairNumber = 0 },
        "negative-chair" => row with { ChairNumber = -1 },
        "zero-duration" => row with { EndUtc = row.StartUtc },
        "reverse-duration" => row with { EndUtc = row.StartUtc.AddMinutes(-1) },
        "null-status" => row with { Status = null! },
        "blank-status" => row with { Status = string.Empty },
        "space-status" => row with { Status = "  " },
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    [Fact]
    public async Task DistinctPatientIdentitiesRemainValid()
    {
        var patient = new PatientDetailsDto(Guid.NewGuid(), "SYN-001", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);
        var rows = new[] { patient, patient with { PatientId = Guid.NewGuid(), ClinicNumber = "SYN-002" } };
        using var http = CreateHttp("/api/v1/patients?search=Synthetic", () => JsonResponse(rows));
        var result = await new JdcV15ReadClient(http).SearchPatientsAsync("Synthetic", CancellationToken.None);
        Assert.Equal(rows, result);
    }

    [Fact]
    public async Task DistinctAppointmentsCanSharePatientAndFixtureDentistIdentity()
    {
        var row = new AppointmentDto(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, null, 2, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 4);
        var rows = new[] { row, row with { AppointmentId = Guid.NewGuid(), StartUtc = Start.AddHours(1), EndUtc = Start.AddMinutes(90) } };
        using var http = CreateHttp("/api/v1/appointments?clinicDate=2026-12-27", () => JsonResponse(rows));
        var result = await new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, CancellationToken.None);
        Assert.Equal(rows, result);
    }

    [Fact]
    public async Task CancellationIsPreserved()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var http = new HttpClient(new FakeReadHandler((_, ct) => Task.FromCanceled<HttpResponseMessage>(ct)));
        http.BaseAddress = new Uri("https://synthetic.invalid/");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new JdcV15ReadClient(http).ListAppointmentsAsync(ClinicDate, cancellation.Token));
    }

    private static HttpClient CreateHttp(string expectedPath, Func<HttpResponseMessage> response) =>
        new(new FakeReadHandler((request, _) => VerifyReadAndRespondAsync(request, expectedPath, response)))
        {
            BaseAddress = new Uri("https://synthetic.invalid/")
        };

    private static Task<HttpResponseMessage> VerifyReadAndRespondAsync(HttpRequestMessage request, string expectedPath,
        Func<HttpResponseMessage> response)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(expectedPath, request.RequestUri?.PathAndQuery);
        Assert.Equal("synthetic.invalid", request.RequestUri?.Host);
        Assert.Null(request.Content);
        Assert.Null(request.Headers.Authorization);
        Assert.False(request.Headers.Contains("Cookie"));
        return Task.FromResult(response());
    }

    private static HttpResponseMessage JsonResponse<T>(T payload) => new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };

    private static HttpResponseMessage RawResponse(string payload) =>
        new(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };

    private sealed class FakeReadHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
