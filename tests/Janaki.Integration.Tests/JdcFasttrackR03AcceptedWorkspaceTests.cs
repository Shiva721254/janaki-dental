using Janaki.Clinic.Client;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    private const string R03PatientNote = "SYNTHETIC-NOTE-FT3";
    [Fact]
    public async Task JdcR03ActualAcceptedReadsRenderClinicViewsAcrossReceptionAndDentistScopes()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await R03CreateWorkspaceSetupAsync(scope);
        var own = await V15SeedAppointmentAsync(scope, setup, V15BookingAt(setup, R03FutureStart()));
        var other = await V15SeedOtherAppointmentAsync(scope, setup, own.StartUtc);
        await using var factory = CreateAppointmentApiFactory();
        using var reception = await CreateWorkflowClientAsync(scope.ServiceProvider, factory, setup.Reception);
        using var dentist = await CreateWorkflowClientAsync(scope.ServiceProvider, factory, setup.Dentist);
        await R03VerifyWorkspaceScopesAsync(new(reception.Http), new(dentist.Http), own, other);
    }

    private static DateTimeOffset R03FutureStart()
    {
        var offset = TimeSpan.FromMinutes(345);
        var tomorrow = DateTimeOffset.UtcNow.ToOffset(offset).Date.AddDays(1);
        return new DateTimeOffset(tomorrow.AddHours(10), offset).ToUniversalTime();
    }

    private static async Task<BookingSetup> R03CreateWorkspaceSetupAsync(IServiceScope scope)
    {
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var registry = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var request = new CreatePatientRequest(Guid.NewGuid(), $"JDC-{Guid.NewGuid():N}", new("Synthetic Patient A", null, null, R03PatientNote));
        var result = await registry.CreateAsync(setup.Reception, request, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.NotNull(result.Patient);
        return setup with { Patient = result.Patient.PatientId };
    }

    private static async Task R03VerifyWorkspaceScopesAsync(JdcV15ReadClient reception, JdcV15ReadClient dentist, AppointmentDto own, AppointmentDto other)
    {
        var receptionHtml = await R03RenderAcceptedViewsAsync(reception, V15ClinicDay(own.StartUtc));
        var dentistHtml = await R03RenderAcceptedViewsAsync(dentist, V15ClinicDay(own.StartUtc));
        R03AssertWorkspace(receptionHtml, own, 2);
        R03AssertWorkspace(dentistHtml, own, 1);
        Assert.Contains("Patient details unavailable", receptionHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("Patient details unavailable", dentistHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("Synthetic Other Patient", receptionHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 2", dentistHtml, StringComparison.Ordinal);
        R03AssertIdentitiesHidden(receptionHtml + dentistHtml, other);
        await R03AssertOriginalRowsAsync(reception, dentist, own, other);
    }

    private static async Task<string> R03RenderAcceptedViewsAsync(JdcV15ReadClient reader, DateOnly day)
    {
        var patients = await reader.SearchPatientsAsync("Synthetic Patient A", CancellationToken.None);
        var rows = await reader.ListAppointmentsAsync(day, CancellationToken.None);
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(() => R03RenderComponentsAsync(renderer, day, patients, rows));
    }

    private static async Task<string> R03RenderComponentsAsync(HtmlRenderer renderer, DateOnly day,
        IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> rows)
    {
        var parameters = new Dictionary<string, object?> { ["ClinicDate"] = day, ["Appointments"] = rows };
        var summary = await R03RenderComponentAsync<JdcV14DailySummary>(renderer, parameters);
        parameters["Patients"] = patients;
        parameters["OnReviewSelectionChanged"] = EventCallback.Factory.Create<Guid?>(new object(), (Guid? _) => { });
        var registry = await R03RenderComponentAsync<JdcV14PatientRegistry>(renderer, parameters);
        var appointments = await R03RenderComponentAsync<JdcV14Appointments>(renderer, parameters);
        var mobile = await R03RenderComponentAsync<JdcV14MobileAgenda>(renderer, parameters);
        return summary + registry + appointments + mobile;
    }

    private static async Task<string> R03RenderComponentAsync<T>(HtmlRenderer renderer, Dictionary<string, object?> parameters) where T : IComponent =>
        (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString();

    private static void R03AssertWorkspace(string html, AppointmentDto appointment, int expectedCount)
    {
        Assert.Contains("1 patient(s) shown", html, StringComparison.Ordinal);
        Assert.Contains("Synthetic Patient A", html, StringComparison.Ordinal);
        Assert.Contains($"{expectedCount} appointment(s) shown", html, StringComparison.Ordinal);
        Assert.Contains($"{expectedCount} of {expectedCount} appointments shown.", html, StringComparison.Ordinal);
        Assert.Contains($"Scheduled chair-blocking minutes: {expectedCount * 30}", html, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(html, "Use in both reviews"));
        Assert.DoesNotContain(R03PatientNote, html, StringComparison.Ordinal);
        R03AssertIdentitiesHidden(html, appointment);
    }

    private static void R03AssertIdentitiesHidden(string html, AppointmentDto appointment)
    {
        Assert.DoesNotContain(appointment.PatientId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(appointment.AppointmentId.ToString(), html, StringComparison.Ordinal);
    }

    private static async Task R03AssertOriginalRowsAsync(JdcV15ReadClient reception, JdcV15ReadClient dentist, AppointmentDto own, AppointmentDto other)
    {
        var day = V15ClinicDay(own.StartUtc);
        var receptionRows = await reception.ListAppointmentsAsync(day, CancellationToken.None);
        Assert.Equal(new[] { own, other }.OrderBy(row => row.AppointmentId), receptionRows.OrderBy(row => row.AppointmentId));
        await V15AssertSingleDayAsync(dentist, own);
    }
}
