using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV18PatientContextTests
{
    private static readonly Guid SelectedId = Guid.Parse("00000000-0000-0000-0000-000000000118");
    private static readonly Guid OtherId = Guid.Parse("00000000-0000-0000-0000-000000000218");
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly int[] SelectedChairs = [1, 3];
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task SelectionEmitsOnlyScopedVisibleChangesAndClearsWhenHidden()
    {
        var (registry, changes) = Registry();
        await Select(registry, OtherId);
        await Select(registry, SelectedId);
        await Select(registry, SelectedId);
        await Select(registry, SelectedId);
        Set(registry, "query", "unknown patient");
        await (Task)Invoke(registry, "ClearHiddenSelection")!;
        Assert.Equal(new Guid?[] { SelectedId, null, SelectedId, null }, changes);
    }

    [Fact]
    public async Task RegistryParameterChangeClearsSelectionOnce()
    {
        var (registry, changes) = Registry();
        await Select(registry, SelectedId);
        Parameter(registry, "Patients", Array.Empty<PatientDetailsDto>());
        await (Task)Invoke(registry, "OnParametersSetAsync")!;
        await (Task)Invoke(registry, "OnParametersSetAsync")!;
        Assert.Equal(new Guid?[] { SelectedId, null }, changes);
    }

    [Fact]
    public void FilterIsExplicitAndComposesWithExistingDateAndStatusFilter()
    {
        var panel = Panel();
        Assert.Equal(3, Visible(panel).Length);
        Set(panel, "showFocusedOnly", true);
        Assert.Equal(SelectedChairs, Visible(panel).Select(row => row.ChairNumber));
        Set(panel, "_status", AppointmentStatus.Completed);
        var row = Assert.Single(Visible(panel));
        Assert.Equal(3, row.ChairNumber);
    }

    [Fact]
    public void SelectionChangeAndUnavailableFocusRestoreDefaultRows()
    {
        var panel = Panel();
        Set(panel, "showFocusedOnly", true);
        Parameter(panel, "FocusedPatientId", OtherId);
        Invoke(panel, "OnParametersSet");
        Assert.Equal(3, Visible(panel).Length);
        Set(panel, "showFocusedOnly", true);
        Assert.Equal(3, Visible(panel).Length);
    }

    [Fact]
    public void RefreshSnapshotReferenceResetsOptInFilter()
    {
        var panel = Panel();
        Set(panel, "showFocusedOnly", true);
        Invoke(panel, "OnParametersSet");
        Assert.Equal(2, Visible(panel).Length);
        Parameter(panel, "Appointments", panel.Appointments.ToArray());
        Invoke(panel, "OnParametersSet");
        Assert.Equal(3, Visible(panel).Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DefaultMarkupShowsAllRowsAndOnlyOffersFilterToScopedFocus(bool scoped)
    {
        var html = await RenderAsync(scoped ? SelectedId : OtherId);
        Assert.Equal(scoped, html.Contains("id=\"jdc-v18-patient-only\"", StringComparison.Ordinal));
        Assert.Equal(scoped, html.Contains("Show selected patient only", StringComparison.Ordinal));
        Assert.Contains("3 appointment(s) shown", html, StringComparison.Ordinal);
        Assert.DoesNotContain("checked=", html, StringComparison.Ordinal);
        Assert.DoesNotContain(SelectedId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(OtherId.ToString(), html, StringComparison.Ordinal);
    }

    private static (JdcV14PatientRegistry Registry, List<Guid?> Changes) Registry()
    {
        var changes = new List<Guid?>();
        var registry = new JdcV14PatientRegistry();
        Parameter(registry, "Patients", new[] { Patient() });
        Parameter(registry, "OnPatientSelectionChanged", EventCallback.Factory.Create<Guid?>(new object(), changes.Add));
        return (registry, changes);
    }

    private static JdcV14Appointments Panel()
    {
        var panel = new JdcV14Appointments();
        Parameter(panel, "Patients", new[] { Patient() });
        Parameter(panel, "Appointments", Rows());
        Parameter(panel, "ClinicDate", Day);
        Parameter(panel, "FocusedPatientId", SelectedId);
        Invoke(panel, "OnParametersSet");
        return panel;
    }

    private static Task Select(JdcV14PatientRegistry registry, Guid id) => (Task)Invoke(registry, "ToggleSummary", id)!;
    private static AppointmentDto[] Visible(JdcV14Appointments panel) => (AppointmentDto[])Invoke(panel, "VisibleAppointments")!;
    private static object? Invoke(object target, string name, params object?[] args) => target.GetType().GetMethod(name, PrivateInstance)!.Invoke(target, args);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, PrivateInstance)!.SetValue(target, value);
    private static void Parameter(object target, string name, object? value) => ParameterView.FromDictionary(new Dictionary<string, object?> { [name] = value }).SetParameterProperties(target);

    private static PatientDetailsDto Patient() => new(SelectedId, "DEMO-118", "Scoped Patient", null, null, string.Empty, true, 1, Start, Start);
    private static AppointmentDto[] Rows() => [Row(SelectedId, 1, Start, AppointmentStatus.Scheduled),
        Row(OtherId, 2, Start.AddHours(1), AppointmentStatus.Scheduled),
        Row(SelectedId, 3, Start.AddHours(2), AppointmentStatus.Completed),
        Row(SelectedId, 4, Start.AddDays(1), AppointmentStatus.Scheduled)];
    private static AppointmentDto Row(Guid patientId, int chair, DateTimeOffset start, string status) => new(
        Guid.NewGuid(), patientId, Guid.NewGuid(), Guid.NewGuid(), chair, start, start.AddMinutes(30), status, 1);

    private static async Task<string> RenderAsync(Guid focus)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Patients"] = new[] { Patient() }, ["Appointments"] = Rows(), ["ClinicDate"] = Day, ["FocusedPatientId"] = focus });
            return (await renderer.RenderComponentAsync<JdcV14Appointments>(parameters)).ToHtmlString();
        });
    }
}
