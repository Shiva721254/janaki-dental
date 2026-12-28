using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV21RescheduleTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000121");
    private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string SameSlot = "Proposed chair and time match the original.";
    private const string ChangedSlot = "Proposed chair or time differs from the original.";

    [Theory]
    [InlineData(600, 1, "Chair 1, 10:00 - 10:30", SameSlot)]
    [InlineData(600, 2, "Chair 2, 10:00 - 10:30", ChangedSlot)]
    [InlineData(630, 1, "Chair 1, 10:30 - 11:00", ChangedSlot)]
    [InlineData(960, 3, "Chair 3, 16:00 - 16:30", ChangedSlot)]
    public void ReviewedComparisonUsesLocalTimesAndDoesNotMutateOriginal(int minute, int chair, string proposed, string change)
    {
        var original = Row();
        var component = Draft([original], original.AppointmentId);
        Review(component, chair, minute);
        Assert.Equal(original, ReviewedOriginal(component));
        Assert.Equal("Chair 1, 10:00 - 10:30", Invoke(component, "OriginalSlot", original));
        Assert.Equal(proposed, Property(component, "ProposedSlot"));
        Assert.Equal(change, Invoke(component, "ChangeSummary", original));
        Assert.Equal(original, Assert.Single(component.Appointments));
    }

    [Fact]
    public void SameSlotComparisonDoesNotOverrideVisibleConflict()
    {
        var original = Row();
        var conflict = Row() with { PatientId = Guid.NewGuid() };
        var component = Draft([original, conflict], original.AppointmentId);
        Review(component, 1, 600);
        Assert.Equal(JdcV17RescheduleOutcome.VisibleConflict, Field(component, "review").GetValue(component));
        Assert.Equal(original, ReviewedOriginal(component));
        Assert.Equal(SameSlot, Invoke(component, "ChangeSummary", original));
    }

    [Fact]
    public void OriginalCrossMidnightSlotDisplaysEndDate()
    {
        var original = Row() with { StartUtc = Start.AddHours(13.75), EndUtc = Start.AddHours(14.25) };
        var component = Draft([original], original.AppointmentId);
        Review(component, 1, 600);
        Assert.Equal(original, ReviewedOriginal(component));
        Assert.Equal("Chair 1, 23:45 - 28 Dec 00:15", Invoke(component, "OriginalSlot", original));
    }

    [Theory]
    [InlineData(4, 600)]
    [InlineData(1, 601)]
    public void InvalidReviewDoesNotShowComparison(int chair, int minute)
    {
        var row = Row();
        var component = Draft([row], row.AppointmentId);
        Review(component, chair, minute);
        Assert.Equal(JdcV17RescheduleOutcome.InvalidDraft, Field(component, "review").GetValue(component));
        Assert.Null(ReviewedOriginal(component));
    }

    [Fact]
    public void ComparisonIsHiddenBeforeReviewAndAfterEditingDraft()
    {
        var row = Row();
        var component = Draft([row], row.AppointmentId);
        Assert.Null(ReviewedOriginal(component));
        Review(component, 2, 630);
        Assert.Equal(row, ReviewedOriginal(component));
        Invoke(component, "ClearReview");
        Assert.Null(ReviewedOriginal(component));
    }

    [Fact]
    public void SnapshotRefreshClearsComparisonEvenWithSameAppointmentIdentity()
    {
        var row = Row();
        var component = Draft([row], row.AppointmentId);
        Review(component, 2, 630);
        Assert.Equal(row, ReviewedOriginal(component));
        Configure(component, component.Patients, [row], row.AppointmentId);
        Assert.Null(ReviewedOriginal(component));
    }

    [Fact]
    public void IneligibleAppointmentNeverProducesComparison()
    {
        var row = Row() with { Status = AppointmentStatus.Completed };
        var component = Draft([row], row.AppointmentId);
        Review(component, 1, 600);
        Assert.Equal(JdcV17RescheduleOutcome.IneligibleAppointment, Field(component, "review").GetValue(component));
        Assert.Null(ReviewedOriginal(component));
    }

    private static JdcV17RescheduleDraft Draft(AppointmentDto[] rows, Guid id)
    {
        var component = new JdcV17RescheduleDraft();
        Configure(component, [new(PatientId, "DEMO-121", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start)], rows, id);
        return component;
    }

    private static void Configure(JdcV17RescheduleDraft component, IReadOnlyList<PatientDetailsDto> patients, AppointmentDto[] rows, Guid id)
    {
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = patients,
            ["Appointments"] = rows,
            ["ClinicDate"] = Day,
            ["ReviewAppointmentId"] = id
        }).SetParameterProperties(component);
        Invoke(component, "OnParametersSet");
    }

    private static void Review(JdcV17RescheduleDraft component, int chair, int minute)
    {
        Field(component, "chair").SetValue(component, chair);
        Field(component, "minute").SetValue(component, minute);
        Invoke(component, "Review");
    }

    private static object? Invoke(JdcV17RescheduleDraft component, string name, params object?[] args) =>
        component.GetType().GetMethod(name, InstancePrivate)!.Invoke(component, args);

    private static object? Property(JdcV17RescheduleDraft component, string name) =>
        component.GetType().GetProperty(name, InstancePrivate)!.GetValue(component);

    private static AppointmentDto? ReviewedOriginal(JdcV17RescheduleDraft component) =>
        (AppointmentDto?)Property(component, "ReviewedOriginal");

    private static FieldInfo Field(JdcV17RescheduleDraft component, string name) =>
        component.GetType().GetField(name, InstancePrivate)!;

    private static AppointmentDto Row() =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);
}
