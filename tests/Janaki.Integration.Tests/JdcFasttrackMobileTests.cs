using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrackMobileTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000131");
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task FilteredLinkedSlotCanBeClearedWithoutChangingFilter()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], row.AppointmentId, changes);
        Field("selectedStatus").SetValue(agenda, AppointmentStatus.Cancelled);
        Assert.Empty(VisibleRows(agenda, [row]));
        Assert.True(CanClear(agenda, row.AppointmentId));
        await Clear(agenda, row.AppointmentId);
        Assert.Null(Assert.Single(changes));
        Assert.Equal(AppointmentStatus.Cancelled, Field("selectedStatus").GetValue(agenda));
        Assert.Equal("Filters", Field("pendingFocus").GetValue(agenda)?.ToString());
    }

    [Fact]
    public async Task UnselectedVisibleLinkedSlotCanBeCleared()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [row], row.AppointmentId, changes);
        Assert.Null(Field("selectedAppointmentId").GetValue(agenda));
        Assert.True(CanClear(agenda, row.AppointmentId));
        await Clear(agenda, row.AppointmentId);
        Assert.Null(Assert.Single(changes));
    }

    [Fact]
    public async Task StaleClearDoesNotRemoveReplacementLink()
    {
        var original = Row();
        var replacement = Row() with { StartUtc = Start.AddHours(1), EndUtc = Start.AddMinutes(90) };
        var changes = new List<Guid?>();
        var agenda = Agenda(Patients(), [original, replacement], replacement.AppointmentId, changes);
        Assert.False(CanClear(agenda, original.AppointmentId));
        await Clear(agenda, original.AppointmentId);
        Assert.Empty(changes);
        Assert.True(CanClear(agenda, replacement.AppointmentId));
    }

    [Theory]
    [InlineData("missing link")]
    [InlineData("different link")]
    [InlineData("cancelled")]
    [InlineData("duplicate")]
    [InlineData("inactive patient")]
    [InlineData("wrong day")]
    public async Task InvalidLinkedSlotCannotInvokeClear(string reason)
    {
        var row = Row();
        var changes = new List<Guid?>();
        var agenda = InvalidAgenda(reason, row, changes);
        Assert.False(CanClear(agenda, row.AppointmentId));
        await Clear(agenda, row.AppointmentId);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task StandaloneAgendaNeverOffersGlobalClear()
    {
        var row = Row();
        var agenda = Agenda(Patients(), [row], row.AppointmentId, null);
        Assert.False(CanClear(agenda, row.AppointmentId));
        await Clear(agenda, row.AppointmentId);
        var html = await RenderAgenda(Patients(), [row], row.AppointmentId, null);
        Assert.DoesNotContain("jdc-fasttrack-clear-shared-review", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GlobalControlUsesGenericTextWithoutInternalIdentifiers()
    {
        var row = Row();
        var html = await RenderAgenda(Patients(), [row], row.AppointmentId, []);
        Assert.Contains("jdc-fasttrack-clear-shared-review", html, StringComparison.Ordinal);
        Assert.Contains("Clear linked advisory reviews", html, StringComparison.Ordinal);
        Assert.Contains("A slot is linked to both advisory reviews.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("jdc-v21-mobile-handoff", html, StringComparison.Ordinal);
        Assert.DoesNotContain(row.AppointmentId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(row.PatientId.ToString(), html, StringComparison.Ordinal);
    }

    private static JdcV14MobileAgenda InvalidAgenda(string reason, AppointmentDto row, List<Guid?> changes) => reason switch
    {
        "missing link" => Agenda(Patients(), [row], null, changes),
        "different link" => Agenda(Patients(), [row], Guid.NewGuid(), changes),
        "cancelled" => Agenda(Patients(), [row with { Status = AppointmentStatus.Cancelled }], row.AppointmentId, changes),
        "duplicate" => Agenda(Patients(), [row, row], row.AppointmentId, changes),
        "inactive patient" => Agenda([Patients()[0] with { IsActive = false }], [row], row.AppointmentId, changes),
        "wrong day" => Agenda(Patients(), [row with { StartUtc = Start.AddDays(-1), EndUtc = Start.AddDays(-1).AddMinutes(30) }], row.AppointmentId, changes),
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    private static JdcV14MobileAgenda Agenda(PatientDetailsDto[] patients, AppointmentDto[] rows, Guid? linkedId, List<Guid?>? changes)
    {
        var agenda = new JdcV14MobileAgenda();
        ParameterView.FromDictionary(Parameters(patients, rows, linkedId, changes)).SetParameterProperties(agenda);
        Call(agenda, "OnParametersSet");
        return agenda;
    }

    private static Dictionary<string, object?> Parameters(PatientDetailsDto[] patients, AppointmentDto[] rows, Guid? linkedId, List<Guid?>? changes) => new()
    {
        ["Patients"] = patients,
        ["Appointments"] = rows,
        ["ClinicDate"] = Day,
        ["ReviewAppointmentId"] = linkedId,
        ["OnReviewSelectionChanged"] = changes is null ? default(EventCallback<Guid?>) : EventCallback.Factory.Create<Guid?>(new object(), changes.Add)
    };

    private static async Task<string> RenderAgenda(PatientDetailsDto[] patients, AppointmentDto[] rows, Guid? linkedId, List<Guid?>? changes)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<JdcV14MobileAgenda>(ParameterView.FromDictionary(Parameters(patients, rows, linkedId, changes)));
            return result.ToHtmlString();
        });
    }

    private static FieldInfo Field(string name) => typeof(JdcV14MobileAgenda).GetField(name, PrivateInstance)!;
    private static object? Call(JdcV14MobileAgenda agenda, string method, params object?[] args) =>
        typeof(JdcV14MobileAgenda).GetMethod(method, PrivateInstance)!.Invoke(agenda, args);

    private static bool CanClear(JdcV14MobileAgenda agenda, Guid id) => (bool)Call(agenda, "CanClearLinkedReview", id)!;
    private static Task Clear(JdcV14MobileAgenda agenda, Guid id) => (Task)Call(agenda, "ClearLinkedReview", id)!;
    private static AppointmentDto[] VisibleRows(JdcV14MobileAgenda agenda, AppointmentDto[] rows) => (AppointmentDto[])Call(agenda, "VisibleRows", (object)rows)!;

    private static AppointmentDto Row() =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);

    private static PatientDetailsDto[] Patients() =>
        [new(PatientId, "SYN-131", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start)];
}
