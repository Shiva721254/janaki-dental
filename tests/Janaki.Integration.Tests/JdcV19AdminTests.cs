using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV19AdminTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void ChairFilterSelectsOnlyScheduledSlots()
    {
        var rows = Rows();
        var summary = Summary(rows);
        SetChair(summary, 1);
        Assert.Equal(rows[0], Assert.Single(Scheduled(summary, rows)));
        SetChair(summary, 3);
        Assert.Empty(Scheduled(summary, rows));
        SetChair(summary, 99);
        Assert.Empty(Scheduled(summary, rows));
        Call(summary, "ClearChairFilter");
        Assert.Equal(rows.Take(2), Scheduled(summary, rows));
    }

    [Fact]
    public void SameSnapshotRetainsChairUntilTheOperatorClearsIt()
    {
        var rows = Rows();
        var summary = Summary(rows);
        SetChair(summary, 2);
        Load(summary, rows, Day);
        Assert.Equal(rows[1], Assert.Single(Scheduled(summary, rows)));
        Call(summary, "ClearChairFilter");
        Assert.Equal(rows.Take(2), Scheduled(summary, rows));
    }

    [Fact]
    public void DifferentSnapshotClearsChairEvenWhenChairStillExists()
    {
        var rows = Rows();
        var summary = Summary(rows);
        SetChair(summary, 1);
        Load(summary, rows.ToArray(), Day);
        Assert.Equal(rows.Take(2), Scheduled(summary, rows));
    }

    [Fact]
    public void DifferentDayClearsChosenChair()
    {
        var rows = Rows();
        var summary = Summary(rows);
        SetChair(summary, 2);
        Load(summary, rows, Day.AddDays(1));
        Assert.Equal(rows.Take(2), Scheduled(summary, rows));
    }

    [Fact]
    public async Task ChairControlOffersLoadedChairsWithoutPatientIdentifiers()
    {
        var rows = Rows();
        var html = await RenderSummary(rows);
        Assert.Contains("for=\"jdc-v19-worklist-chair\"", html, StringComparison.Ordinal);
        Assert.Contains("All chairs", html, StringComparison.Ordinal);
        Assert.Matches("<option\\b[^>]*\\bvalue=\"3\"[^>]*>3</option>", html);
        Assert.Contains("2 scheduled slot(s)", html, StringComparison.Ordinal);
        Assert.Contains("Show all scheduled slots", html, StringComparison.Ordinal);
        Assert.DoesNotContain(rows[0].PatientId.ToString(), html, StringComparison.Ordinal);
    }

    private static AppointmentDto[] Rows() => [Row(1, 60), Row(2, 120), Row(3, 180, AppointmentStatus.Completed)];

    private static AppointmentDto Row(int chair, int minute, string status = AppointmentStatus.Scheduled) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, chair, Start.AddMinutes(minute),
            Start.AddMinutes(minute + 30), status, 1);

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

    private static void SetChair(JdcV14DailySummary summary, int value) =>
        typeof(JdcV14DailySummary).GetField("selectedChair", PrivateInstance)!.SetValue(summary, value);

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
