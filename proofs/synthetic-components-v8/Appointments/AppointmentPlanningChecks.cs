using System;
using System.Linq;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;

namespace Janaki.Proofs.SyntheticComponents.Appointments;

internal static class AppointmentPlanningChecks
{
    private static readonly DateOnly Day = AppointmentFixture.DemoDay;

    public static int Run() => Filters() + Availability() + AvailabilityChanges() + InvalidSlots()
        + WaitingRequests() + WaitingBoundaries() + WaitingSeparation();

    private static int Filters()
    {
        var rows = AppointmentFixture.CreateSeed();
        return Check(AppointmentAgendaFilter.Apply(rows, "All", "All").SequenceEqual(rows), "all filters keep order")
            + Check(AppointmentAgendaFilter.Apply(rows, "Scheduled", "1").Count == 2, "combined filters")
            + Check(AppointmentAgendaFilter.Apply(rows, "CheckedIn", "2").Single().Id == "LAB-03", "chair and status")
            + Check(AppointmentAgendaFilter.Apply(rows, "Completed", "2").Count == 0, "empty status and chair")
            + Check(AppointmentAgendaFilter.Apply(rows, "Cancelled", "All").Count == 0, "cancelled filter")
            + Check(AppointmentAgendaFilter.Apply(rows, "Unknown", "All").Count == 0, "invalid status closed")
            + Check(AppointmentAgendaFilter.Apply(rows, "All", "3").Count == 0, "invalid chair closed");
    }

    private static int Availability()
    {
        var service = new AppointmentService(new InMemoryAppointmentRepository());
        var opening = service.GetChairAvailability(Day, new(9, 0), 30);
        var overlap = service.GetChairAvailability(Day, new(10, 0), 30);
        return Check(opening.SequenceEqual(new[] { new ChairAvailability(1, false), new ChairAvailability(2, true) }), "completed occupies chair")
            + Check(overlap.All(item => !item.Available), "scheduled and checked-in overlap")
            + Check(service.GetChairAvailability(Day, new(9, 30), 15).All(item => item.Available), "adjacent slot")
            + Check(service.GetChairAvailability(Day.AddDays(1), new(10, 0), 30).All(item => item.Available), "other demo day")
            + Check(service.GetHistory().Count == 4, "read-only availability");
    }

    private static int AvailabilityChanges()
    {
        var service = new AppointmentService(new InMemoryAppointmentRepository());
        var original = service.GetDay(Day).Single(row => row.Id == "LAB-04");
        var before = service.GetChairAvailability(Day, original.Start, original.DurationMinutes);
        return Check(!before[0].Available, "original occupied")
            + Check(service.Cancel(original).IsSuccess, "cancel for availability")
            + Check(service.GetChairAvailability(Day, original.Start, original.DurationMinutes)[0].Available, "cancellation releases chair")
            + Check(!before[0].Available, "availability snapshot remains unchanged")
            + Check(service.GetHistory().Count == 5, "only cancellation appends history");
    }

    private static int InvalidSlots()
    {
        var service = new AppointmentService(new InMemoryAppointmentRepository());
        return Check(service.GetChairAvailability(Day, new(8, 55), 30).Count == 0, "before opening")
            + Check(service.GetChairAvailability(Day, new(16, 50), 30).Count == 0, "crosses closing")
            + Check(service.GetChairAvailability(Day, new(9, 1), 30).Count == 0, "off-grid slot")
            + Check(service.GetChairAvailability(Day, new(9, 0), int.MaxValue).Count == 0, "overflow duration rejected")
            + Check(service.GetChairAvailability(Day.AddDays(3), new(9, 0), 30).Count == 0, "outside demo day range")
            + Check(service.GetChairAvailability(Day, new(16, 30), 30).All(item => item.Available), "ends at closing");
    }

    private static int WaitingRequests()
    {
        var service = NewWaiting();
        return Check(service.Add(Day, "JD-1001", "T01") == WaitingListResult.Added, "add fictional candidate")
            + Check(service.Add(Day, "JD-1001", "T02") == WaitingListResult.Duplicate, "one request per patient/day")
            + Check(service.Add(Day.AddDays(1), "JD-1001", "T02") == WaitingListResult.Added, "distinct days permitted")
            + Check(service.GetDay(Day).Single().TreatmentId == "T01", "duplicate preserves original")
            + Check(service.Remove(Day, "JD-1001") == WaitingListResult.Removed, "remove candidate")
            + Check(service.GetDay(Day).Count == 0 && service.GetDay(Day.AddDays(1)).Count == 1, "day-scoped removal")
            + Check(service.Remove(Day, "JD-1001") == WaitingListResult.NotFound, "repeat removal rejected");
    }

    private static int WaitingBoundaries()
    {
        var service = NewWaiting();
        return Check(service.Add(Day, "JD-1004", "T01") == WaitingListResult.InvalidSelection, "inactive patient denied")
            + Check(service.Add(Day, "UNKNOWN", "T01") == WaitingListResult.InvalidSelection, "unknown patient denied")
            + Check(service.Add(Day, "JD-1001", "UNKNOWN") == WaitingListResult.InvalidSelection, "unknown request denied")
            + Check(service.Add(Day.AddDays(3), "JD-1001", "T01") == WaitingListResult.InvalidSelection, "non-demo day denied")
            + Check(service.GetDay(Day).Count == 0, "invalid requests no mutation");
    }

    private static int WaitingSeparation()
    {
        var appointments = new AppointmentService(new InMemoryAppointmentRepository());
        var waiting = NewWaiting();
        var original = appointments.GetDay(Day);
        return Check(waiting.Add(Day, "JD-1001", "T01") == WaitingListResult.Added, "separate waiting candidate")
            + Check(appointments.GetDay(Day).SequenceEqual(original), "no automatic booking")
            + Check(appointments.GetHistory().Count == 4, "no appointment event")
            + Check(NewWaiting().GetDay(Day).Count == 0, "new review resets queue");
    }

    private static WaitingListService NewWaiting() =>
        new(new InMemoryWaitingListRepository(), new SharedSyntheticAppointmentPatientDirectory(new InMemorySyntheticPatientRepository()));

    private static int Check(bool condition, string label) => condition ? 1 : throw new InvalidOperationException($"Appointment V7 check failed: {label}");
}
