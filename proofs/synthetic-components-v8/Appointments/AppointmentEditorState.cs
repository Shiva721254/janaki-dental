using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal sealed class AppointmentEditorState
{
    public static IReadOnlyList<string> DemoDays { get; } = Array.AsReadOnly(
        Enumerable.Range(0, AppointmentFixture.DemoDayCount).Select(offset => DayText(AppointmentFixture.DemoDay.AddDays(offset))).ToArray());

    public static IReadOnlyList<string> DemoTimes { get; } = Array.AsReadOnly(
        Enumerable.Range(0, 96).Select(offset => TimeText(new TimeOnly(9, 0).AddMinutes(offset * 5))).ToArray());

    public string Day { get; set; } = DayText(AppointmentFixture.DemoDay);
    public string PatientId { get; set; } = "JD-1001";
    public string TreatmentId { get; set; } = "T01";
    public string StartTime { get; set; } = "11:00";
    public int Chair { get; set; } = 1;
    public Appointment? Original { get; private set; }
    public AppointmentDraft? Preview { get; private set; }

    public static string DayText(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string TimeText(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public bool TryBegin(Appointment row)
    {
        if (row.Status != AppointmentStatus.Scheduled || Original is not null)
            return false;
        Original = row;
        Day = DayText(row.Day);
        PatientId = row.PatientId;
        TreatmentId = row.TreatmentId;
        StartTime = TimeText(row.Start);
        Chair = row.Chair;
        return true;
    }


    public void BeginWaitingCandidate(WaitingListEntry candidate)
    {
        Reset(DayText(candidate.Day));
        PatientId = candidate.PatientId;
        TreatmentId = candidate.TreatmentId;
    }

    public AppointmentDraft? CreateDraft()
    {
        var treatment = AppointmentFixture.Treatments.SingleOrDefault(item => item.Id == (Original?.TreatmentId ?? TreatmentId));
        if (treatment is null || !TryReadDay(out var day) || !TryReadTime(out var time))
            return null;
        return new AppointmentDraft(day, time, ResolveDuration(treatment), Original?.PatientId ?? PatientId, treatment.Id, Chair);
    }

    private int ResolveDuration(DemoTreatment treatment) =>
        Original?.DurationMinutes ?? treatment.DurationMinutes;

    private bool TryReadDay(out DateOnly day) =>
        DateOnly.TryParseExact(Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) &&
        DemoDays.Contains(Day, StringComparer.Ordinal);

    private bool TryReadTime(out TimeOnly time) =>
        TimeOnly.TryParseExact(StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time) &&
        DemoTimes.Contains(StartTime, StringComparer.Ordinal);

    public bool TryPreview()
    {
        if (Original is null)
            return false;
        Preview = CreateDraft();
        return Preview is not null;
    }

    public void Reopen() => Preview = null;

    public void Reset(string day)
    {
        Original = null;
        Preview = null;
        Day = day;
        PatientId = "JD-1001";
        TreatmentId = "T01";
        StartTime = "11:00";
        Chair = 1;
    }
}