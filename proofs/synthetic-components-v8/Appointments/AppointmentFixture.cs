using System;
using System.Collections.Generic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

public static class AppointmentFixture
{
    public static DateOnly DemoDay { get; } = new(2026, 12, 27);
    public const int DemoDayCount = 3;
    public static bool IsDemoDay(DateOnly day) => day >= DemoDay && day < DemoDay.AddDays(DemoDayCount);
    public const string ClinicTimeZone = "Asia/Kathmandu";

    public static IReadOnlyList<DemoPatient> Patients { get; } = Array.AsReadOnly(
        new DemoPatient[]
        {
            new("JD-1001", "Demo Patient A"),
            new("JD-1002", "Demo Patient B"),
            new("JD-1003", "Demo Patient C"),
            new("JD-1004", "Demo Patient D")
        });

    public static IReadOnlyList<DemoTreatment> Treatments { get; } = Array.AsReadOnly(
        new DemoTreatment[]
        {
            new("T01", "Consultation", 30, 500),
            new("T02", "Cleaning", 45, 1500),
            new("T03", "Filling", 45, 2000),
            new("T04", "Follow-up", 20, 300)
        });

    public static IReadOnlyList<Appointment> CreateSeed() =>
        Array.AsReadOnly(new Appointment[]
        {
            new("LAB-01", DemoDay, new(9, 0), 30, "JD-1001", "T01", 1, AppointmentStatus.Completed),
            new("LAB-02", DemoDay, new(9, 45), 45, "JD-1002", "T02", 1, AppointmentStatus.Scheduled),
            new("LAB-03", DemoDay, new(10, 0), 45, "JD-1003", "T03", 2, AppointmentStatus.CheckedIn),
            new("LAB-04", DemoDay, new(13, 0), 20, "JD-1004", "T04", 1, AppointmentStatus.Scheduled)
        });
}