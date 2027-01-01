using System.Reflection;
using System.Text.RegularExpressions;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV18MobileAdminTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void MobileNavigationCannotMoveBeforeFirstOrAfterLastSlot()
    {
        var rows = new[] { Row(1, 60), Row(2, 120), Row(3, 180) };
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", -1);
        Assert.Equal(0, Index(agenda, rows));
        Call(agenda, "MoveSelection", 1);
        Assert.Equal(1, Index(agenda, rows));
        Call(agenda, "MoveSelection", 1);
        Call(agenda, "MoveSelection", 1);
        Assert.Equal(2, Index(agenda, rows));
    }

    [Fact]
    public void MobileNavigationMovesOnlyWithinCurrentVisibleFilter()
    {
        var rows = new[] { Row(1, 60), Row(2, 120), Row(1, 180) };
        var agenda = Agenda(rows);
        SetField(agenda, "selectedChair", 1);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Assert.Equal(2, Index(agenda, rows));
        Call(agenda, "MoveSelection", -1);
        Assert.Equal(0, Index(agenda, rows));
    }

    [Fact]
    public void MobileSelectionClearsOnFilterChangeAndSnapshotRefresh()
    {
        var rows = new[] { Row(1, 60), Row(2, 120) };
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "ClearSelection");
        Call(agenda, "MoveSelection", 1);
        Assert.Equal(-1, Index(agenda, rows));
        Call(agenda, "ToggleSelection", rows[1].AppointmentId);
        Load(agenda, rows.ToArray(), Day);
        Assert.Equal(-1, Index(agenda, rows));
    }

    [Fact]
    public void MobileSelectionClearsOnDateChangeAndReset()
    {
        var rows = new[] { Row(1, 60), Row(2, 120) };
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "ResetFilters");
        Assert.Equal(-1, Index(agenda, rows));
        Call(agenda, "ToggleSelection", rows[1].AppointmentId);
        Load(agenda, rows, Day.AddDays(1));
        Assert.Equal(-1, Index(agenda, rows));
    }

    [Fact]
    public async Task AdminWorklistIsOrderedAndOnlyIncludesScheduledDaySlots()
    {
        var rows = WorklistRows();
        var worklist = Worklist(await RenderSummary(rows));
        Assert.Contains("3 scheduled slot(s)", worklist, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(worklist, "class=\"scheduled-worklist-slot\""));
        AssertOrdered(worklist, "26 Dec 23:45 - 00:15", "01:00 - 01:30", "23:50 - 28 Dec 00:20");
        Assert.DoesNotContain("Chair 9", worklist, StringComparison.Ordinal);
        Assert.DoesNotContain("Completed", worklist, StringComparison.Ordinal);
        Assert.DoesNotContain("Cancelled", worklist, StringComparison.Ordinal);
        Assert.DoesNotContain("No-show", worklist, StringComparison.Ordinal);
        AssertNoIdentifiers(worklist, rows);
    }

    [Fact]
    public async Task AdminWorklistStatesEmptyWhenDayHasOnlyTerminalSlots()
    {
        var worklist = Worklist(await RenderSummary([Row(1, 60, AppointmentStatus.Completed), Row(2, 1440)]));
        Assert.Contains("0 scheduled slot(s)", worklist, StringComparison.Ordinal);
        Assert.Contains("No scheduled slots for this clinic date.", worklist, StringComparison.Ordinal);
        Assert.DoesNotContain("scheduled-worklist-slot", worklist, StringComparison.Ordinal);
        Assert.Contains("not a live queue or availability", worklist, StringComparison.Ordinal);
    }

    private static void AssertNoIdentifiers(string worklist, AppointmentDto[] rows)
    {
        foreach (var row in rows)
        {
            Assert.DoesNotContain(row.AppointmentId.ToString(), worklist, StringComparison.Ordinal);
            Assert.DoesNotContain(row.PatientId.ToString(), worklist, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("Patient", worklist, StringComparison.Ordinal);
    }

    private static void AssertOrdered(string worklist, string first, string middle, string last)
    {
        var firstIndex = worklist.IndexOf(first, StringComparison.Ordinal);
        var middleIndex = worklist.IndexOf(middle, StringComparison.Ordinal);
        var lastIndex = worklist.IndexOf(last, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0 && firstIndex < middleIndex && middleIndex < lastIndex);
    }

    private static AppointmentDto[] WorklistRows() =>
    [
        Row(3, 1430), Row(9, 1440), Row(2, 60), Row(1, -15),
        Row(9, 120, AppointmentStatus.Completed), Row(9, 180, AppointmentStatus.Cancelled),
        Row(9, 240, AppointmentStatus.NoShow)
    ];

    private static AppointmentDto Row(int chair, int minute, string status = AppointmentStatus.Scheduled) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, chair, Start.AddMinutes(minute),
            Start.AddMinutes(minute + 30), status, 1);

    private static JdcV14MobileAgenda Agenda(AppointmentDto[] rows)
    {
        var agenda = new JdcV14MobileAgenda();
        Load(agenda, rows, Day);
        return agenda;
    }

    private static void Load(JdcV14MobileAgenda agenda, AppointmentDto[] rows, DateOnly day)
    {
        ParameterView.FromDictionary(Parameters(rows, day)).SetParameterProperties(agenda);
        Call(agenda, "OnParametersSet");
    }

    private static object? Call(JdcV14MobileAgenda agenda, string name, params object[] arguments) =>
        typeof(JdcV14MobileAgenda).GetMethod(name, PrivateInstance)!.Invoke(agenda, arguments);

    private static void SetField(JdcV14MobileAgenda agenda, string name, object value) =>
        typeof(JdcV14MobileAgenda).GetField(name, PrivateInstance)!.SetValue(agenda, value);

    private static int Index(JdcV14MobileAgenda agenda, AppointmentDto[] rows) => (int)Call(agenda, "SelectionIndex", (object)rows)!;

    private static Dictionary<string, object?> Parameters(AppointmentDto[] rows, DateOnly day) => new()
    {
        ["Appointments"] = rows,
        ["ClinicDate"] = day
    };

    private static string Worklist(string html) => Regex.Match(html, "(?s)<section class=\"scheduled-worklist\".*?</section>").Value;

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
