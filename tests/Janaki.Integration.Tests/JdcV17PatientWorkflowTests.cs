using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV17PatientWorkflowTests
{
    private static readonly Guid SelectedId = Guid.Parse("00000000-0000-0000-0000-000000000117");
    private static readonly Guid OtherId = Guid.Parse("00000000-0000-0000-0000-000000000217");
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);

    [Fact]
    public async Task SelectedPatientShowsOnlyOwnLoadedDayAppointments()
    {
        var own = Row(SelectedId, 1, Start, AppointmentStatus.Scheduled);
        var rows = new[] { Row(OtherId, 2, Start.AddHours(1), AppointmentStatus.Completed), own,
            Row(SelectedId, 3, Start.AddDays(1), AppointmentStatus.Cancelled) };
        var html = await RenderAsync([Patient()], rows, SelectedId);
        Assert.Contains("patient-day-appointment", html, StringComparison.Ordinal);
        Assert.Contains("10:00 - 10:30", html, StringComparison.Ordinal);
        Assert.Contains("Chair 1 / Scheduled", html, StringComparison.Ordinal);
        AssertScopedFields(html, own);
    }

    [Fact]
    public async Task SelectedPatientWithoutDayAppointmentsHasExplicitEmptyState()
    {
        var html = await RenderAsync([Patient()], [Row(OtherId, 2, Start, AppointmentStatus.Completed)], SelectedId);
        Assert.Contains("No appointments for this patient in the loaded day.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 2", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnselectedOrUnavailablePatientDoesNotShowAppointments()
    {
        var rows = new[] { Row(SelectedId, 1, Start, AppointmentStatus.Scheduled) };
        var unselected = await RenderAsync([Patient()], rows, null);
        var unavailable = await RenderAsync([], rows, SelectedId);
        Assert.DoesNotContain("patient-day-appointments", unselected, StringComparison.Ordinal);
        Assert.DoesNotContain("patient-day-appointments", unavailable, StringComparison.Ordinal);
        Assert.DoesNotContain("10:00", unavailable, StringComparison.Ordinal);
    }

    private static void AssertScopedFields(string html, AppointmentDto own)
    {
        Assert.DoesNotContain("Chair 2", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 3", html, StringComparison.Ordinal);
        Assert.DoesNotContain(own.AppointmentId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(own.DentistAccountId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(OtherId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(SelectedId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain("SYNTHETIC-PRIVATE-NOTE", html, StringComparison.Ordinal);
    }

    private static PatientDetailsDto Patient() => new(SelectedId, "DEMO-117", "Scoped Patient", null,
        null, "SYNTHETIC-PRIVATE-NOTE", true, 1, Start, Start);

    private static AppointmentDto Row(Guid patientId, int chair, DateTimeOffset start, string status) => new(
        Guid.NewGuid(), patientId, Guid.NewGuid(), Guid.NewGuid(), chair, start, start.AddMinutes(30), status, 1);

    private static ParameterView Parameters(PatientDetailsDto[] patients, AppointmentDto[] appointments) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { ["Patients"] = patients, ["Appointments"] = appointments, ["ClinicDate"] = Day });

    private static async Task<string> RenderAsync(PatientDetailsDto[] patients, AppointmentDto[] appointments, Guid? selection)
    {
        var activator = new CapturingActivator();
        await using var services = new ServiceCollection().AddLogging().AddSingleton<IComponentActivator>(activator).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var rendered = await renderer.RenderComponentAsync<JdcV14PatientRegistry>(Parameters(patients, appointments));
            if (selection.HasValue) Select(activator.Registry!, selection.Value);
            return rendered.ToHtmlString();
        });
    }

    // Exercise the existing selection handler in static HtmlRenderer; actual event dispatch is covered by browser verification.
    private static void Select(JdcV14PatientRegistry registry, Guid id)
    {
        var toggle = typeof(JdcV14PatientRegistry).GetMethod("ToggleSummary", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(toggle);
        toggle.Invoke(registry, [id]);
        var redraw = typeof(ComponentBase).GetMethod("StateHasChanged", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(redraw);
        redraw.Invoke(registry, null);
    }

    private sealed class CapturingActivator : IComponentActivator
    {
        public JdcV14PatientRegistry? Registry { get; private set; }

        public IComponent CreateInstance(Type componentType)
        {
            var instance = (IComponent)Activator.CreateInstance(componentType)!;
            if (instance is JdcV14PatientRegistry registry) Registry = registry;
            return instance;
        }
    }
}
