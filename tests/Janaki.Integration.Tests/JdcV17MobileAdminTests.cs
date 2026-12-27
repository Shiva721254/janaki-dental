using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV17MobileAdminTests
{
    private static readonly DateOnly ClinicDate = new(2026, 12, 27);
    private static readonly DateTimeOffset ClinicMidnightUtc = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private static readonly Guid ScopedPatient = Guid.NewGuid();
    private static readonly Guid UnavailablePatient = Guid.NewGuid();

    [Fact]
    public async Task MobileReviewControlsStartUnselectedAndDoNotLeakIdentifiers()
    {
        var rows = Rows();
        var html = await RenderAsync(typeof(JdcV14MobileAgenda), AgendaParameters(rows));
        Assert.Contains("aria-pressed=\"false\"", html, StringComparison.Ordinal);
        Assert.Contains("Review slot 00:30 - 01:00, chair 1", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-pressed=\"true\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("agenda-selected-detail", html, StringComparison.Ordinal);
        Assert.DoesNotContain(ScopedPatient.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(rows[0].AppointmentId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain("SYNTHETIC-PRIVATE-NOTE", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChairBlockingMinutesClipBothDayBoundariesAndExcludeNonBlockingRows()
    {
        var html = await RenderAsync(typeof(JdcV14DailySummary), SummaryParameters(Rows()));
        Assert.Contains("Scheduled chair-blocking minutes: 25", html, StringComparison.Ordinal);
        Assert.Contains("Completed chair-blocking minutes: 30", html, StringComparison.Ordinal);
        Assert.Matches("(?s)Chair 1</h4>.*?Scheduled chair-blocking minutes: 15.*?Completed chair-blocking minutes: 30", html);
        Assert.Matches("(?s)Chair 2</h4>.*?Scheduled chair-blocking minutes: 10.*?Completed chair-blocking minutes: 0", html);
        Assert.DoesNotContain("Chair 9", html, StringComparison.Ordinal);
        Assert.Contains("not availability or actual utilisation", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoBlockingMinutesAreInventedForEmptyDay()
    {
        var html = await RenderAsync(typeof(JdcV14DailySummary), SummaryParameters([Rows()[5]]));
        Assert.Contains("Scheduled chair-blocking minutes: 0", html, StringComparison.Ordinal);
        Assert.Contains("Completed chair-blocking minutes: 0", html, StringComparison.Ordinal);
        Assert.Contains("No chair appointments for this clinic date.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("chair-summary-card", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BlockingDurationDisplaysFractionalMinutesWithoutTruncation()
    {
        var row = Appointment(1, ScopedPatient, 2, 2.5, AppointmentStatus.Scheduled);
        var html = await RenderAsync(typeof(JdcV14DailySummary), SummaryParameters([row]));
        Assert.Contains("Scheduled chair-blocking minutes: 0.5", html, StringComparison.Ordinal);
        Assert.Contains("Completed chair-blocking minutes: 0", html, StringComparison.Ordinal);
    }

    private static AppointmentDto[] Rows() =>
    [
        Appointment(1, ScopedPatient, -15, 15, AppointmentStatus.Scheduled),
        Appointment(1, ScopedPatient, 30, 60, AppointmentStatus.Completed),
        Appointment(2, UnavailablePatient, 1430, 1470, AppointmentStatus.Scheduled),
        Appointment(1, ScopedPatient, 60, 120, AppointmentStatus.Cancelled),
        Appointment(2, UnavailablePatient, 90, 150, AppointmentStatus.NoShow),
        Appointment(9, UnavailablePatient, 1440, 1470, AppointmentStatus.Scheduled)
    ];

    private static AppointmentDto Appointment(int chair, Guid patient, double startOffset, double endOffset, string status) =>
        new(Guid.NewGuid(), patient, Guid.NewGuid(), null, chair, ClinicMidnightUtc.AddMinutes(startOffset),
            ClinicMidnightUtc.AddMinutes(endOffset), status, 1);

    private static PatientDetailsDto Patient() => new(ScopedPatient, "DEMO-001", "Scoped Demo",
        "SYNTHETIC-PRIVATE-PHONE", null, "SYNTHETIC-PRIVATE-NOTE", true, 1, ClinicMidnightUtc, ClinicMidnightUtc);

    private static Dictionary<string, object?> AgendaParameters(AppointmentDto[] rows) => new()
    {
        ["Appointments"] = rows,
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
