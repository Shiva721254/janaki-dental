using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrackR02AppointmentReviewTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000221");
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void InPlaceRowReplacementOrReorderingRejectsStaleReview(bool reschedule, bool moveOriginal)
    {
        var original = Row(Start, 1);
        var rows = new[] { original, Row(Start.AddMinutes(30), 2) };
        var draft = Draft(reschedule, rows, original.AppointmentId);
        PrepareReview(draft, reschedule);
        rows[0] = moveOriginal ? Move(original, Start.AddHours(1)) : Row(Start, 1);
        RejectReviewTwice(draft, reschedule);
        Invoke(draft, "OnParametersSet");
        Assert.Equal(-1, Field(draft, "selectedIndex").GetValue(draft));
        Assert.Null(Field(draft, "review").GetValue(draft));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HandoffChangedBeforeParameterLifecycleCannotReviewOldIndex(bool reschedule)
    {
        var original = Row(Start, 1);
        var other = Row(Start.AddMinutes(30), 2);
        var draft = Draft(reschedule, [original, other], original.AppointmentId);
        PrepareReview(draft, reschedule);
        SetParameters(draft, new() { ["ReviewAppointmentId"] = other.AppointmentId });
        RejectReviewTwice(draft, reschedule);
        AssertReprocessedHandoff(draft, reschedule);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LinkedIdentityMismatchDoesNotReviewDifferentAppointment(bool reschedule)
    {
        var original = Row(Start, 1);
        var other = Row(Start.AddMinutes(30), 2);
        var draft = Draft(reschedule, [original, other], original.AppointmentId);
        PrepareReview(draft, reschedule);
        Field(draft, "selectedIndex").SetValue(draft, 1);
        Invoke(draft, "Review");
        AssertRejected(draft, reschedule);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void StableLinkedOrManualSelectionStillReviewsWithoutChangingRows(bool reschedule, bool linked)
    {
        var original = Row(Start, 1);
        var other = Row(Start.AddMinutes(30), 2);
        var rows = new[] { original, other };
        var draft = Draft(reschedule, rows, linked ? original.AppointmentId : null);
        if (!linked) Field(draft, "selectedIndex").SetValue(draft, 0);
        PrepareReview(draft, reschedule);
        Assert.Equal(0, Field(draft, "selectedIndex").GetValue(draft));
        Assert.Equal(new[] { original, other }, rows);
    }

    private static void PrepareReview(ComponentBase draft, bool reschedule)
    {
        Invoke(draft, "Review");
        Assert.Equal(reschedule ? (object)JdcV17RescheduleOutcome.UnchangedSlot : JdcV18LifecycleOutcome.ReviewOnly, Field(draft, "review").GetValue(draft));
        if (reschedule) Invoke(draft, "ToggleAlternatives");
    }

    private static void AssertRejected(ComponentBase draft, bool reschedule)
    {
        Assert.Equal(-1, Field(draft, "selectedIndex").GetValue(draft));
        Assert.Equal(reschedule ? (object)JdcV17RescheduleOutcome.IneligibleAppointment : JdcV18LifecycleOutcome.IneligibleAppointment, Field(draft, "review").GetValue(draft));
        if (!reschedule) return;
        Assert.Null(Field(draft, "alternatives").GetValue(draft));
        Assert.Equal(false, Field(draft, "focusReview").GetValue(draft));
        Assert.Null(draft.GetType().GetProperty("ReviewedOriginal", PrivateInstance)!.GetValue(draft));
    }

    private static void RejectReviewTwice(ComponentBase draft, bool reschedule)
    {
        Invoke(draft, "Review");
        AssertRejected(draft, reschedule);
        Invoke(draft, "Review");
        AssertRejected(draft, reschedule);
    }

    private static void AssertReprocessedHandoff(ComponentBase draft, bool reschedule)
    {
        Invoke(draft, "OnParametersSet");
        Assert.Equal(1, Field(draft, "selectedIndex").GetValue(draft));
        Assert.Null(Field(draft, "review").GetValue(draft));
        Invoke(draft, "Review");
        Assert.Equal(reschedule ? (object)JdcV17RescheduleOutcome.VisibleConflict : JdcV18LifecycleOutcome.ReviewOnly, Field(draft, "review").GetValue(draft));
    }

    private static ComponentBase Draft(bool reschedule, AppointmentDto[] rows, Guid? id)
    {
        ComponentBase draft = reschedule ? new JdcV17RescheduleDraft() : new JdcV18LifecycleDraft();
        SetParameters(draft, new() { ["Patients"] = Patients(), ["Appointments"] = rows, ["ClinicDate"] = Day, ["ReviewAppointmentId"] = id });
        Invoke(draft, "OnParametersSet");
        return draft;
    }

    private static void SetParameters(ComponentBase draft, Dictionary<string, object?> parameters) =>
        ParameterView.FromDictionary(parameters).SetParameterProperties(draft);

    private static FieldInfo Field(ComponentBase draft, string name) => draft.GetType().GetField(name, PrivateInstance)!;
    private static object? Invoke(ComponentBase draft, string name) => draft.GetType().GetMethod(name, PrivateInstance)!.Invoke(draft, null);

    private static PatientDetailsDto[] Patients() =>
        [new(PatientId, "DEMO-R02", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start)];

    private static AppointmentDto Row(DateTimeOffset start, int chair) =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, chair, start, start.AddMinutes(30), AppointmentStatus.Scheduled, 1);

    private static AppointmentDto Move(AppointmentDto row, DateTimeOffset start) =>
        row with { StartUtc = start, EndUtc = start.AddMinutes(30) };
}
