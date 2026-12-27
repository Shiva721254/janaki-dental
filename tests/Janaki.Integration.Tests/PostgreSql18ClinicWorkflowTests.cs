using System.Net;
using System.Net.Http.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task ClinicWorkflowPreservesCrossModuleHttpLifecycleAndAudit()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        await using var factory = CreateAppointmentApiFactory();
        await ExerciseClinicWorkflowAsync(scope.ServiceProvider, factory);
    }

    private static async Task ExerciseClinicWorkflowAsync(IServiceProvider provider, WebApplicationFactory<Janaki.Clinic.Api.Program> factory)
    {
        var receptionId = await SeedAccountAsync(provider, ClinicRole.Receptionist);
        var administratorId = await SeedAccountAsync(provider, ClinicRole.Administrator);
        var dentistId = await SeedAccountAsync(provider, ClinicRole.Dentist);
        using var reception = await CreateWorkflowClientAsync(provider, factory, receptionId);
        using var dentist = await CreateWorkflowClientAsync(provider, factory, dentistId);
        var patientId = await CreateWorkflowPatientAsync(reception);
        var treatmentId = await SeedTreatmentAsync(provider, administratorId);
        await AssertWorkflowCatalogueAsync(reception.Http, treatmentId);
        var setup = new BookingSetup(receptionId, administratorId, dentistId, patientId, treatmentId);
        await AssertWorkflowLifecycleAsync(provider, setup, reception, dentist);
    }

    private static async Task<WorkflowClient> CreateWorkflowClientAsync(IServiceProvider provider,
        WebApplicationFactory<Janaki.Clinic.Api.Program> factory, Guid actor)
    {
        var session = await SeedApiSessionAsync(provider, actor);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"janaki_session={session}");
        return new WorkflowClient(client, session);
    }

    private static async Task<Guid> CreateWorkflowPatientAsync(WorkflowClient reception)
    {
        var request = new CreatePatientRequest(Guid.NewGuid(), $"JDC-{Guid.NewGuid():N}", new("Synthetic Patient", "9801234567", null, null));
        using var response = await SendWorkflowMutationAsync(reception, HttpMethod.Post, "/api/v1/patients", request);
        var patient = await ReadWorkflowResponseAsync<PatientDetailsDto>(response, HttpStatusCode.Created);
        Assert.Equal(request.PatientId, patient.PatientId);
        return patient.PatientId;
    }

    private static async Task AssertWorkflowCatalogueAsync(HttpClient client, Guid treatmentId)
    {
        using var response = await client.GetAsync("/api/v1/catalogue/treatments");
        var treatments = await ReadWorkflowResponseAsync<TreatmentDetailDto[]>(response, HttpStatusCode.OK);
        Assert.Contains(treatments, treatment => treatment.TreatmentId == treatmentId && treatment.IsActive);
    }

    private static async Task AssertWorkflowLifecycleAsync(IServiceProvider provider, BookingSetup setup,
        WorkflowClient reception, WorkflowClient dentist)
    {
        var request = BookingRequest(setup);
        using var created = await SendWorkflowMutationAsync(reception, HttpMethod.Post, "/api/v1/appointments", request);
        var appointment = await ReadWorkflowResponseAsync<AppointmentDto>(created, HttpStatusCode.Created);
        Assert.Equal(request.AppointmentId, appointment.AppointmentId);
        Assert.Equal(setup.Patient, appointment.PatientId);
        Assert.Equal((Guid?)setup.Treatment, appointment.TreatmentId);
        await AssertWorkflowDentistViewAsync(dentist.Http, request);
        await AssertWorkflowRescheduleAndCancelAsync(reception, request);
        await AssertWorkflowAuditsAsync(provider, setup, request.AppointmentId);
    }

    private static async Task AssertWorkflowDentistViewAsync(HttpClient client, CreateAppointmentRequest request)
    {
        using var response = await client.GetAsync($"/api/v1/appointments/{request.AppointmentId}");
        var appointment = await ReadWorkflowResponseAsync<AppointmentDto>(response, HttpStatusCode.OK);
        Assert.Equal(request.AppointmentId, appointment.AppointmentId);
        Assert.Equal(request.Slot.DentistAccountId, appointment.DentistAccountId);
    }

    private static async Task AssertWorkflowRescheduleAndCancelAsync(WorkflowClient reception, CreateAppointmentRequest request)
    {
        var path = $"/api/v1/appointments/{request.AppointmentId}";
        var reschedule = new RescheduleAppointmentRequest(1, request.Slot with { ChairNumber = 2 });
        using var updated = await SendWorkflowMutationAsync(reception, HttpMethod.Put, path, reschedule);
        var appointment = await ReadWorkflowResponseAsync<AppointmentDto>(updated, HttpStatusCode.OK);
        Assert.Equal(2L, appointment.RowVersion);
        Assert.Equal(2, appointment.ChairNumber);
        using var cancelled = await SendWorkflowMutationAsync(reception, HttpMethod.Post, $"{path}/status", new ChangeAppointmentStatusRequest(2, AppointmentStatus.Cancelled));
        var result = await ReadWorkflowResponseAsync<AppointmentDto>(cancelled, HttpStatusCode.OK);
        Assert.Equal(AppointmentStatus.Cancelled, result.Status);
        Assert.Equal(3L, result.RowVersion);
    }

    private static async Task AssertWorkflowAuditsAsync(IServiceProvider provider, BookingSetup setup, Guid appointmentId)
    {
        await AssertAppointmentAuditsAsync(provider, setup, appointmentId);
        var entries = await provider.GetRequiredService<IActivityAuditPort>().GetRecentAsync(100, CancellationToken.None);
        Assert.Contains(entries, e => e.Action == "patient.create" && e.ResourceId == setup.Patient.ToString("D"));
        Assert.Contains(entries, e => e.Action == "catalogue.treatment.create" && e.ResourceId == setup.Treatment.ToString("D"));
    }

    private static async Task<HttpResponseMessage> SendWorkflowMutationAsync(WorkflowClient client, HttpMethod method, string path, object payload)
    {
        var (token, cookie) = await GetAppointmentCsrfAsync(client.Http);
        using var message = new HttpRequestMessage(method, path) { Content = JsonContent.Create(payload) };
        message.Headers.Add("Cookie", $"janaki_session={client.Session}; {cookie}");
        message.Headers.Add("X-CSRF-TOKEN", token);
        return await client.Http.SendAsync(message);
    }

    private static async Task<T> ReadWorkflowResponseAsync<T>(HttpResponseMessage response, HttpStatusCode status) where T : class
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private sealed record WorkflowClient(HttpClient Http, string Session) : IDisposable
    {
        public void Dispose() => Http.Dispose();
    }
}
