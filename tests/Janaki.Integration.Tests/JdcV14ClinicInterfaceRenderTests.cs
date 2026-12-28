using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV14ClinicInterfaceRenderTests
{
    private static readonly DateOnly ClinicDate = new(2026, 12, 27);
    private static readonly DateTimeOffset ClinicMidnightUtc = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private static readonly Guid ScopedPatientId = Guid.Parse("00000000-0000-0000-0000-000000000101");
    private static readonly Guid UnavailablePatientId = Guid.Parse("00000000-0000-0000-0000-000000000102");
    private const string PrivatePhone = "SYNTHETIC-PRIVATE-PHONE";
    private const string PrivateNote = "SYNTHETIC-PRIVATE-NOTE";

    [Fact]
    public async Task PatientRegistryRendersOnlyMinimalReadOnlyDemographics()
    {
        var patients = new[] { Patient(ScopedPatientId, "Scoped Alpha"), Patient(UnavailablePatientId, "Scoped Beta", false) };
        var html = await RenderAsync(typeof(JdcV14PatientRegistry), new() { ["Patients"] = patients });
        Assert.Contains("Patient registry", html, StringComparison.Ordinal);
        Assert.Contains("Search by name or clinic number", html, StringComparison.Ordinal);
        Assert.Contains("Scoped Alpha", html, StringComparison.Ordinal);
        Assert.Contains("Scoped Beta", html, StringComparison.Ordinal);
        Assert.Contains("Inactive", html, StringComparison.Ordinal);
        Assert.Contains("Clinic number: DEMO-101", html, StringComparison.Ordinal);
        AssertNoSensitiveFields(html);
    }

    [Fact]
    public async Task PatientRegistryShowsEmptyStateWithoutPatientFields()
    {
        var html = await RenderAsync(typeof(JdcV14PatientRegistry), new() { ["Patients"] = Array.Empty<PatientDetailsDto>() });
        Assert.Contains("No patient records available.", html, StringComparison.Ordinal);
        Assert.Contains("0 patient(s) shown", html, StringComparison.Ordinal);
        Assert.DoesNotContain("@bind", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Clinic number: DEMO-101", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(JdcV14Appointments))]
    [InlineData(typeof(JdcV14MobileAgenda))]
    public async Task AgendaIncludesOnlyKathmanduDayOverlapAndScopedPatientLabels(Type component)
    {
        var patient = Patient(ScopedPatientId, "Scoped Alpha");
        var rows = BoundaryAppointments();
        var html = await RenderAsync(component, ScheduleParameters(rows, [patient]));
        AssertBoundaryRows(html);
        Assert.Contains("Scoped Alpha", html, StringComparison.Ordinal);
        Assert.Contains("Patient details unavailable", html, StringComparison.Ordinal);
        Assert.Contains("Scheduled", html, StringComparison.Ordinal);
        Assert.Contains("No-show", html, StringComparison.Ordinal);
        AssertNoSensitiveFields(html);
    }

    [Theory]
    [InlineData(typeof(JdcV14Appointments), "No appointments match this date and status.")]
    [InlineData(typeof(JdcV14MobileAgenda), "No appointments for the selected clinic date.")]
    public async Task AgendaShowsEmptyDayEvenWhenOtherDaysContainAppointments(Type component, string message)
    {
        var rows = BoundaryAppointments().Where(row => row.ChairNumber == 8 || row.ChairNumber == 9).ToArray();
        var html = await RenderAsync(component, ScheduleParameters(rows, []));
        Assert.Contains(message, html, StringComparison.Ordinal);
        Assert.DoesNotContain("@bind", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 8", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 9", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DailySummaryCountsOnlyAppointmentsOverlappingTheClinicDay()
    {
        var rows = BoundaryAppointments();
        var html = await RenderAsync(typeof(JdcV14DailySummary), new() { ["Appointments"] = rows, ["ClinicDate"] = ClinicDate });
        Assert.Matches("<dt[^>]*>Scheduled</dt><dd[^>]*>1</dd>", html);
        Assert.Matches("<dt[^>]*>No-show</dt><dd[^>]*>1</dd>", html);
        Assert.Matches("<dt[^>]*>Completed</dt><dd[^>]*>0</dd>", html);
        Assert.Matches("<dt[^>]*>Cancelled</dt><dd[^>]*>0</dd>", html);
    }

    private static void AssertBoundaryRows(string html)
    {
        Assert.Contains("26 Dec 23:45", html, StringComparison.Ordinal);
        Assert.Contains("00:15", html, StringComparison.Ordinal);
        Assert.Contains("Chair 1", html, StringComparison.Ordinal);
        Assert.Contains("Chair 2", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 8", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 9", html, StringComparison.Ordinal);
        Assert.True(html.IndexOf("Chair 1", StringComparison.Ordinal) < html.IndexOf("Chair 2", StringComparison.Ordinal));
    }

    private static void AssertNoSensitiveFields(string html)
    {
        Assert.DoesNotContain(PrivatePhone, html, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateNote, html, StringComparison.Ordinal);
        Assert.DoesNotContain(ScopedPatientId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(UnavailablePatientId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain("1990-01-02", html, StringComparison.Ordinal);
    }

    private static PatientDetailsDto Patient(Guid id, string name, bool isActive = true) => new(id, "DEMO-101", name,
        PrivatePhone, new DateOnly(1990, 1, 2), PrivateNote, isActive, 1, ClinicMidnightUtc, ClinicMidnightUtc);

    private static AppointmentDto[] BoundaryAppointments() =>
    [
        Appointment(2, UnavailablePatientId, 60, 90, AppointmentStatus.NoShow),
        Appointment(8, ScopedPatientId, -30, 0, AppointmentStatus.Scheduled),
        Appointment(1, ScopedPatientId, -15, 15, AppointmentStatus.Scheduled),
        Appointment(9, ScopedPatientId, 1440, 1470, AppointmentStatus.Scheduled)
    ];

    private static AppointmentDto Appointment(int chair, Guid patient, int startOffset, int endOffset, string status) =>
        new(Guid.NewGuid(), patient, Guid.NewGuid(), null, chair, ClinicMidnightUtc.AddMinutes(startOffset),
            ClinicMidnightUtc.AddMinutes(endOffset), status, 1);

    private static Dictionary<string, object?> ScheduleParameters(AppointmentDto[] rows, PatientDetailsDto[] patients) => new()
    {
        ["Appointments"] = rows,
        ["Patients"] = patients,
        ["ClinicDate"] = ClinicDate
    };

    private static async Task<string> RenderAsync(Type component, Dictionary<string, object?> parameters)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync(component, ParameterView.FromDictionary(parameters));
            return result.ToHtmlString();
        });
    }
}
