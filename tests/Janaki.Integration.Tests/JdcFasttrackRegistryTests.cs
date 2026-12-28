using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrackRegistryTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000240");
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task SelectedEligiblePatientAppointmentLinksAndUnlinksExplicitly()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        await Select(registry);
        Assert.True(CanLink(registry, row));
        await Toggle(registry, row);
        Set(registry, "ReviewAppointmentId", row.AppointmentId);
        await Toggle(registry, row);
        Assert.Equal(new Guid?[] { row.AppointmentId, null }, changes);
    }

    [Fact]
    public async Task UnselectedPatientAndUnknownAppointmentCannotLink()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        await Toggle(registry, row);
        await Select(registry);
        await Toggle(registry, Row());
        Assert.Empty(changes);
    }

    [Fact]
    public async Task FilteredPatientRejectsStaleEventBeforeAndAfterSelectionClears()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        await Select(registry);
        typeof(JdcV14PatientRegistry).GetField("query", PrivateInstance)!.SetValue(registry, "not present");
        await Toggle(registry, row);
        await (Task)Call(registry, "ClearHiddenSelection")!;
        await Toggle(registry, row);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task SummaryCloseNeverClearsAnExistingSharedReview()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        Set(registry, "ReviewAppointmentId", row.AppointmentId);
        await Select(registry);
        await Select(registry);
        Assert.Equal(row.AppointmentId, registry.ReviewAppointmentId);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task FilteredPatientCannotClearAnExistingSharedReview()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        Set(registry, "ReviewAppointmentId", row.AppointmentId);
        await Select(registry);
        typeof(JdcV14PatientRegistry).GetField("query", PrivateInstance)!.SetValue(registry, "not present");
        await (Task)Call(registry, "ClearHiddenSelection")!;
        await Toggle(registry, row);
        Assert.Equal(row.AppointmentId, registry.ReviewAppointmentId);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovedOrChangedAppointmentCannotInvokeOldHandoff(bool removed)
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        await Select(registry);
        Set(registry, "Appointments", removed ? Array.Empty<AppointmentDto>() : new[] { row with { Status = AppointmentStatus.Completed } });
        Assert.False(CanLink(registry, row));
        await Toggle(registry, row);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("other patient")]
    [InlineData("completed")]
    [InlineData("cancelled")]
    [InlineData("wrong duration")]
    [InlineData("version")]
    [InlineData("prior day")]
    [InlineData("empty id")]
    public async Task IneligibleRowsCannotLink(string reason)
    {
        var row = IneligibleRow(reason);
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row], changes);
        await Select(registry);
        Assert.False(CanLink(registry, row));
        await Toggle(registry, row);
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
        var registry = Registry(IneligiblePatients(reason), [row], changes);
        await Select(registry);
        Assert.False(CanLink(registry, row));
        await Toggle(registry, row);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task DuplicateAppointmentCannotLink()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var registry = Registry([Patient()], [row, row], changes);
        await Select(registry);
        Assert.False(CanLink(registry, row));
        await Toggle(registry, row);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task StandaloneRegistryAndMissingDayDoNotOfferHandoff()
    {
        var row = Row();
        var standalone = Registry([Patient()], [row], null);
        var withoutDay = Registry([Patient()], [row], []);
        Set(withoutDay, "ClinicDate", null);
        await Select(standalone);
        await Select(withoutDay);
        Assert.False(CanLink(standalone, row));
        Assert.False(CanLink(withoutDay, row));
    }

    [Fact]
    public void ReviewAccessibleNameDescribesActionAndSlotWithoutInternalIdentifiers()
    {
        var row = Row();
        var registry = Registry([Patient()], [row], []);
        Assert.Equal("Use registry slot in both reviews: 10:00 - 10:30, Chair 1", Assert.IsType<string>(Call(registry, "ReviewLabel", row, Day)));
        Set(registry, "ReviewAppointmentId", row.AppointmentId);
        var label = Assert.IsType<string>(Call(registry, "ReviewLabel", row, Day));
        Assert.Equal("Clear registry slot link: 10:00 - 10:30, Chair 1", label);
        Assert.DoesNotContain(row.AppointmentId.ToString(), label, StringComparison.Ordinal);
        Assert.DoesNotContain(PatientId.ToString(), label, StringComparison.Ordinal);
    }

    private static JdcV14PatientRegistry Registry(PatientDetailsDto[] patients, AppointmentDto[] rows, List<Guid?>? changes)
    {
        var registry = new JdcV14PatientRegistry();
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = patients,
            ["Appointments"] = rows,
            ["ClinicDate"] = Day,
            ["OnReviewSelectionChanged"] = changes is null ? default(EventCallback<Guid?>) : EventCallback.Factory.Create<Guid?>(new object(), changes.Add)
        }).SetParameterProperties(registry);
        return registry;
    }

    private static AppointmentDto IneligibleRow(string reason) => reason switch
    {
        "other patient" => Row() with { PatientId = Guid.NewGuid() },
        "completed" => Row() with { Status = AppointmentStatus.Completed },
        "cancelled" => Row() with { Status = AppointmentStatus.Cancelled },
        "wrong duration" => Row() with { EndUtc = Start.AddMinutes(15) },
        "version" => Row() with { RowVersion = long.MaxValue },
        "prior day" => Row() with { StartUtc = Start.AddDays(-1), EndUtc = Start.AddDays(-1).AddMinutes(30) },
        "empty id" => Row() with { AppointmentId = Guid.Empty },
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    private static PatientDetailsDto[] IneligiblePatients(string reason) => reason switch
    {
        "missing" => [],
        "ambiguous" => [Patient(), Patient()],
        "inactive" => [Patient() with { IsActive = false }],
        "empty id" => [Patient() with { PatientId = Guid.Empty }],
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    private static object? Call(JdcV14PatientRegistry registry, string method, params object?[] args) =>
        typeof(JdcV14PatientRegistry).GetMethod(method, PrivateInstance)!.Invoke(registry, args);

    private static void Set(JdcV14PatientRegistry registry, string name, object? value) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { [name] = value }).SetParameterProperties(registry);

    private static Task Select(JdcV14PatientRegistry registry) => (Task)Call(registry, "ToggleSummary", PatientId)!;
    private static bool CanLink(JdcV14PatientRegistry registry, AppointmentDto row) => (bool)Call(registry, "CanLinkReview", row.AppointmentId)!;
    private static Task Toggle(JdcV14PatientRegistry registry, AppointmentDto row) => (Task)Call(registry, "ToggleReviewLink", row.AppointmentId)!;

    private static AppointmentDto Row() =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);

    private static PatientDetailsDto Patient() =>
        new(PatientId, "SYN-240", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);
}
