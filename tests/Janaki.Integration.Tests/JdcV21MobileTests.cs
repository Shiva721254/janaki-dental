using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV21MobileTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000121");
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task SelectedEligibleSlotLinksAndExplicitlyClears()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], changes);
        Select(agenda, row);
        Assert.True(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        SetLinked(agenda, row.AppointmentId);
        await ToggleLink(agenda, row);
        Assert.Equal(new Guid?[] { row.AppointmentId, null }, changes);
    }

    [Fact]
    public async Task UnselectedOrUnknownSlotCannotLink()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], changes);
        await ToggleLink(agenda, row);
        Select(agenda, row);
        await ToggleLink(agenda, Row());
        Assert.Empty(changes);
    }

    [Fact]
    public async Task HiddenSelectedSlotCannotInvokeStaleHandoff()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], changes);
        Select(agenda, row);
        typeof(JdcV14MobileAgenda).GetField("selectedChair", PrivateInstance)!.SetValue(agenda, 2);
        Assert.False(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task ChangingSnapshotClearsSelectionAndRejectsStaleHandoff()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], changes);
        Select(agenda, row);
        Set(agenda, "Appointments", new[] { row });
        Call(agenda, "OnParametersSet");
        Assert.False(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("chair")]
    [InlineData("time")]
    [InlineData("version")]
    public async Task SameIdMutationRejectsRepeatedStaleMobileHandoff(string change)
    {
        var rows = new[] { Row() };
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), rows, changes);
        Select(agenda, rows[0]);
        rows[0] = ChangedRow(rows[0], change);
        Assert.False(CanLink(agenda, rows[0]));
        await ToggleLink(agenda, rows[0]);
        await ToggleLink(agenda, rows[0]);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("chair")]
    [InlineData("time")]
    [InlineData("version")]
    public async Task SameIdMutationRequiresExplicitReselectionAfterLifecycle(string change)
    {
        var rows = new[] { Row() };
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), rows, changes);
        Select(agenda, rows[0]);
        rows[0] = ChangedRow(rows[0], change);
        Call(agenda, "OnParametersSet");
        await ToggleLink(agenda, rows[0]);
        Select(agenda, rows[0]);
        await ToggleLink(agenda, rows[0]);
        Assert.Equal(new Guid?[] { rows[0].AppointmentId }, changes);
    }

    [Fact]
    public async Task SameIdPatientMutationRejectsStaleMobileHandoff()
    {
        var patients = Patients();
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(patients, [row], changes);
        Select(agenda, row);
        patients[0] = patients[0] with { RowVersion = 2 };
        Assert.False(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task ExistingLinkCanStillBeClearedAfterEligibleSlotMutation()
    {
        var rows = new[] { Row() };
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), rows, changes);
        SetLinked(agenda, rows[0].AppointmentId);
        rows[0] = ChangedRow(rows[0], "chair");
        await (Task)Call(agenda, "ClearLinkedReview", rows[0].AppointmentId)!;
        Assert.Equal(new Guid?[] { null }, changes);
    }

    [Fact]
    public void NavigationAndFilterChangesNeverClearExistingLink()
    {
        var rows = new[] { Row(), Row() with { StartUtc = Start.AddHours(1), EndUtc = Start.AddMinutes(90) } };
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), rows, changes);
        SetLinked(agenda, rows[0].AppointmentId);
        Select(agenda, rows[0]);
        Call(agenda, "MoveSelection", 1);
        Call(agenda, "ResetFilters");
        Assert.Equal(rows[0].AppointmentId, agenda.ReviewAppointmentId);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("other patient")]
    [InlineData("completed")]
    [InlineData("short")]
    [InlineData("version")]
    [InlineData("prior day")]
    [InlineData("empty id")]
    public async Task IneligibleSlotCannotLink(string reason)
    {
        var row = IneligibleRow(reason);
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], changes);
        Select(agenda, row);
        Assert.False(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("ambiguous")]
    [InlineData("inactive")]
    [InlineData("empty id")]
    public async Task IneligiblePatientScopeCannotLink(string reason)
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(IneligiblePatients(reason), [row], changes);
        Select(agenda, row);
        Assert.False(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task DuplicateAppointmentCannotLink()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row, row], changes);
        Select(agenda, row);
        Assert.False(CanLink(agenda, row));
        await ToggleLink(agenda, row);
        Assert.Empty(changes);
    }

    [Fact]
    public void StandaloneAgendaDoesNotOfferHandoff()
    {
        var row = Row();
        var agenda = Agenda(Patients(), [row], null);
        Select(agenda, row);
        Assert.False(CanLink(agenda, row));
    }

    [Fact]
    public async Task LinkedStatusDoesNotExposeAppointmentIdentifierOrOfferUnselectedHandoff()
    {
        var row = Row();
        var html = await RenderAgenda(row);
        Assert.Contains("A slot is linked to both advisory reviews.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("jdc-v21-mobile-handoff", html, StringComparison.Ordinal);
        Assert.DoesNotContain(row.AppointmentId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(row.PatientId.ToString(), html, StringComparison.Ordinal);
    }

    private static AppointmentDto IneligibleRow(string reason) => reason switch
    {
        "other patient" => Row() with { PatientId = Guid.NewGuid() },
        "completed" => Row() with { Status = AppointmentStatus.Completed },
        "short" => Row() with { EndUtc = Start.AddMinutes(15) },
        "version" => Row() with { RowVersion = long.MaxValue },
        "prior day" => Row() with { StartUtc = Start.AddDays(-1), EndUtc = Start.AddDays(-1).AddMinutes(30) },
        "empty id" => Row() with { AppointmentId = Guid.Empty },
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    private static AppointmentDto ChangedRow(AppointmentDto row, string change) => change switch
    {
        "chair" => row with { ChairNumber = 2 },
        "time" => row with { StartUtc = row.StartUtc.AddHours(1), EndUtc = row.EndUtc.AddHours(1) },
        "version" => row with { RowVersion = 2 },
        _ => throw new ArgumentOutOfRangeException(nameof(change))
    };

    private static PatientDetailsDto[] IneligiblePatients(string reason) => reason switch
    {
        "missing" => [],
        "ambiguous" => [Patients()[0], Patients()[0]],
        "inactive" => [Patients()[0] with { IsActive = false }],
        "empty id" => [Patients()[0] with { PatientId = Guid.Empty }],
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    private static JdcV14MobileAgenda Agenda(PatientDetailsDto[] patients, AppointmentDto[] rows, List<Guid?>? changes)
    {
        var agenda = new JdcV14MobileAgenda();
        ParameterView.FromDictionary(Parameters(patients, rows, changes)).SetParameterProperties(agenda);
        Call(agenda, "OnParametersSet");
        return agenda;
    }

    private static Dictionary<string, object?> Parameters(PatientDetailsDto[] patients, AppointmentDto[] rows, List<Guid?>? changes) => new()
    {
        ["Patients"] = patients,
        ["Appointments"] = rows,
        ["ClinicDate"] = Day,
        ["OnReviewSelectionChanged"] = changes is null ? default(EventCallback<Guid?>) : EventCallback.Factory.Create<Guid?>(new object(), changes.Add)
    };

    private static async Task<string> RenderAgenda(AppointmentDto row)
    {
        var parameters = Parameters(Patients(), [row], []);
        parameters["ReviewAppointmentId"] = row.AppointmentId;
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<JdcV14MobileAgenda>(ParameterView.FromDictionary(parameters));
            return result.ToHtmlString();
        });
    }

    private static object? Call(JdcV14MobileAgenda agenda, string method, params object?[] args) =>
        typeof(JdcV14MobileAgenda).GetMethod(method, PrivateInstance)!.Invoke(agenda, args);

    private static void Set(JdcV14MobileAgenda agenda, string name, object? value) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { [name] = value }).SetParameterProperties(agenda);

    private static void SetLinked(JdcV14MobileAgenda agenda, Guid id) => Set(agenda, "ReviewAppointmentId", id);
    private static void Select(JdcV14MobileAgenda agenda, AppointmentDto row) => Call(agenda, "ToggleSelection", row.AppointmentId);
    private static bool CanLink(JdcV14MobileAgenda agenda, AppointmentDto row) => (bool)Call(agenda, "CanLinkReview", row.AppointmentId)!;
    private static Task ToggleLink(JdcV14MobileAgenda agenda, AppointmentDto row) => (Task)Call(agenda, "ToggleReviewLink", row.AppointmentId)!;

    private static AppointmentDto Row() =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);

    private static PatientDetailsDto[] Patients() =>
        [new(PatientId, "SYN-121", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start)];
}
