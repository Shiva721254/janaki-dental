using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV20AdminTimeTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Midnight = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData("am", 1)]
    [InlineData("pm", 2)]
    public void StartsAreClassifiedAtKathmanduNoon(string band, int expected)
    {
        var rows = Rows();
        var summary = Summary(rows);
        Set(summary, "selectedStartBand", band);
        var result = Scheduled(summary, rows);
        Assert.Equal(expected, result.Length);
        Assert.Equal(band == "am" ? rows.Skip(1).Take(1) : rows.Skip(2).Take(2), result);
    }

    [Fact]
    public void BandAndChairComposeAndResetTogether()
    {
        var rows = Rows();
        var summary = Summary(rows);
        Set(summary, "selectedStartBand", "pm");
        Set(summary, "selectedChair", 2);
        Assert.Equal(rows[3], Assert.Single(Scheduled(summary, rows)));
        Set(summary, "selectedStartBand", "am");
        Assert.Empty(Scheduled(summary, rows));
        Call(summary, "ClearWorklistFilters");
        Assert.Equal(rows.Take(4), Scheduled(summary, rows));
    }

    [Fact]
    public void SameSnapshotRetainsTimeFilter()
    {
        var rows = Rows();
        var summary = Summary(rows);
        Set(summary, "selectedStartBand", "am");
        Load(summary, rows, Day);
        Assert.Equal(rows[1], Assert.Single(Scheduled(summary, rows)));
    }

    [Fact]
    public void NewSnapshotResetsBothFilters()
    {
        var rows = Rows();
        var summary = Summary(rows);
        Set(summary, "selectedStartBand", "am");
        Set(summary, "selectedChair", 2);
        Load(summary, rows.ToArray(), Day);
        Assert.Equal(rows.Take(4), Scheduled(summary, rows));
    }

    [Fact]
    public void DifferentDateResetsBothFilters()
    {
        var rows = Rows();
        var summary = Summary(rows);
        Set(summary, "selectedStartBand", "pm");
        Set(summary, "selectedChair", 2);
        Load(summary, rows, Day.AddDays(1));
        Assert.Equal(rows.Take(4), Scheduled(summary, rows));
    }

    [Fact]
    public void UnknownBandDoesNotIncludeScheduledRows()
    {
        var rows = Rows();
        var summary = Summary(rows);
        Set(summary, "selectedStartBand", "unknown");
        Assert.Empty(Scheduled(summary, rows));
    }

    [Fact]
    public async Task InitialMarkupNamesTheTimeScopeAndPreservesAllTotals()
    {
        var rows = Rows();
        var html = await RenderSummary(rows);
        Assert.Contains("for=\"jdc-v20-worklist-time\"", html, StringComparison.Ordinal);
        Assert.Matches("<option\\b[^>]*\\bvalue=\"am\"[^>]*>Starts before noon</option>", html);
        Assert.Matches("<option\\b[^>]*\\bvalue=\"pm\"[^>]*>Starts at or after noon</option>", html);
        Assert.Contains("only starts on the selected Kathmandu date", html, StringComparison.Ordinal);
        Assert.Contains("4 scheduled slot(s)", html, StringComparison.Ordinal);
        Assert.Matches("<dt[^>]*>Scheduled</dt><dd[^>]*>4</dd>", html);
        Assert.DoesNotContain(rows[0].PatientId.ToString(), html, StringComparison.Ordinal);
    }

    private static AppointmentDto[] Rows() => [Row(1, -15), Row(1, 719), Row(1, 720), Row(2, 900),
        Row(2, 120, AppointmentStatus.Completed)];

    private static AppointmentDto Row(int chair, int minute, string status = AppointmentStatus.Scheduled) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, chair, Midnight.AddMinutes(minute),
            Midnight.AddMinutes(minute + 30), status, 1);

    private static JdcV14DailySummary Summary(AppointmentDto[] rows)
    {
        var summary = new JdcV14DailySummary();
        Load(summary, rows, Day);
        return summary;
    }

    private static void Load(JdcV14DailySummary summary, AppointmentDto[] rows, DateOnly day)
    {
        ParameterView.FromDictionary(Parameters(rows, day)).SetParameterProperties(summary);
        Call(summary, "OnParametersSet");
    }

    private static object? Call(JdcV14DailySummary summary, string name, params object[] arguments) =>
        typeof(JdcV14DailySummary).GetMethod(name, PrivateInstance)!.Invoke(summary, arguments);

    private static void Set(JdcV14DailySummary summary, string name, object value) =>
        typeof(JdcV14DailySummary).GetField(name, PrivateInstance)!.SetValue(summary, value);

    private static AppointmentDto[] Scheduled(JdcV14DailySummary summary, AppointmentDto[] rows) =>
        (AppointmentDto[])Call(summary, "ScheduledRows", (object)rows)!;

    private static Dictionary<string, object?> Parameters(AppointmentDto[] rows, DateOnly day) => new()
    {
        ["Appointments"] = rows,
        ["ClinicDate"] = day
    };

    private static async Task<string> RenderSummary(AppointmentDto[] rows)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<JdcV14DailySummary>(ParameterView.FromDictionary(Parameters(rows, Day)));
            return result.ToHtmlString();
        });
    }
}
