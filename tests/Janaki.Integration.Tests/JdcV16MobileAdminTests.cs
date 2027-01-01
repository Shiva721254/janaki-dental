using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV16MobileAdminTests
{
    private static readonly DateOnly ClinicDate = new(2026, 12, 27);
    private static readonly DateTimeOffset ClinicMidnightUtc = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private static readonly Guid ScopedPatient = Guid.NewGuid();
    private static readonly Guid UnavailablePatient = Guid.NewGuid();

    [Fact]
    public async Task MobileAgendaRendersDayScopedFilterOptionsAndDefaultResults()
    {
        var html = await RenderAsync(typeof(JdcV14MobileAgenda), AgendaParameters());
        Assert.Contains("id=\"jdc-v16-agenda-chair\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"jdc-v16-agenda-status\"", html, StringComparison.Ordinal);
        Assert.Contains("Reset agenda filters", html, StringComparison.Ordinal);
        Assert.Contains("3 of 3 appointments shown.", html, StringComparison.Ordinal);
        Assert.Matches("<option[^>]*>Chair 1</option>", html);
        Assert.Matches("<option[^>]*>Chair 2</option>", html);
        Assert.DoesNotContain("Chair 9", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MobileAgendaPreservesOnlyAuthorizedFixturePatientLabels()
    {
        var html = await RenderAsync(typeof(JdcV14MobileAgenda), AgendaParameters());
        Assert.Contains("Scoped Demo", html, StringComparison.Ordinal);
        Assert.Contains("Patient details unavailable", html, StringComparison.Ordinal);
        Assert.DoesNotContain("SYNTHETIC-PRIVATE-PHONE", html, StringComparison.Ordinal);
        Assert.DoesNotContain("SYNTHETIC-PRIVATE-NOTE", html, StringComparison.Ordinal);
        Assert.DoesNotContain(ScopedPatient.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(UnavailablePatient.ToString(), html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChairSummaryCountsDayOverlappingAppointmentsInChairOrder()
    {
        var html = await RenderAsync(typeof(JdcV14DailySummary), SummaryParameters(Rows()));
        Assert.Matches("(?s)Chair 1</h4>.*?2 appointment\\(s\\).*?Scheduled: 1.*?Completed: 1.*?Cancelled: 0.*?No-show: 0", html);
        Assert.Matches("(?s)Chair 2</h4>.*?1 appointment\\(s\\).*?Scheduled: 0.*?Completed: 0.*?Cancelled: 1", html);
        Assert.True(html.IndexOf("Chair 1", StringComparison.Ordinal) < html.IndexOf("Chair 2", StringComparison.Ordinal));
        Assert.DoesNotContain("Chair 9", html, StringComparison.Ordinal);
        Assert.DoesNotContain(ScopedPatient.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(UnavailablePatient.ToString(), html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChairSummaryEmptyDayDoesNotInventChairs()
    {
        var html = await RenderAsync(typeof(JdcV14DailySummary), SummaryParameters([Rows()[3]]));
        Assert.Contains("No chair appointments for this clinic date.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("chair-summary-card", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Chair 9", html, StringComparison.Ordinal);
    }

    private static AppointmentDto[] Rows() =>
    [
        Appointment(2, UnavailablePatient, 90, 120, AppointmentStatus.Cancelled),
        Appointment(1, ScopedPatient, -15, 15, AppointmentStatus.Scheduled),
        Appointment(1, ScopedPatient, 30, 60, AppointmentStatus.Completed),
        Appointment(9, UnavailablePatient, 1440, 1470, AppointmentStatus.Scheduled)
    ];

    private static AppointmentDto Appointment(int chair, Guid patient, int startOffset, int endOffset, string status) =>
        new(Guid.NewGuid(), patient, Guid.NewGuid(), null, chair, ClinicMidnightUtc.AddMinutes(startOffset),
            ClinicMidnightUtc.AddMinutes(endOffset), status, 1);

    private static PatientDetailsDto Patient() => new(ScopedPatient, "DEMO-001", "Scoped Demo",
        "SYNTHETIC-PRIVATE-PHONE", null, "SYNTHETIC-PRIVATE-NOTE", true, 1, ClinicMidnightUtc, ClinicMidnightUtc);

    private static Dictionary<string, object?> AgendaParameters() => new()
    {
        ["Appointments"] = Rows(),
        ["Patients"] = new[] { Patient() },
        ["ClinicDate"] = ClinicDate
    };

    private static Dictionary<string, object?> SummaryParameters(AppointmentDto[] rows) => new()
    {
        ["Appointments"] = rows,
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
