using Janaki.Clinic.Client;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests
{
    [Fact]
    public async Task JdcV15ReceptionReadsAcceptedPatientAndAppointmentEndpointsAcrossClinicDates()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var first = await V15SeedAppointmentAsync(scope, setup, BookingRequest(setup));
        var next = await V15SeedAppointmentAsync(scope, setup, V15BookingAt(setup, Start.AddDays(1)));
        await using var factory = CreateAppointmentApiFactory();
        using var reception = await CreateWorkflowClientAsync(scope.ServiceProvider, factory, setup.Reception);
        await V15AssertReceptionReadsAsync(scope, setup, new JdcV15ReadClient(reception.Http), first, next);
    }

    private static async Task V15AssertReceptionReadsAsync(IServiceScope scope, BookingSetup setup,
        JdcV15ReadClient client, AppointmentDto first, AppointmentDto next)
    {
        var registry = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var patient = await registry.GetAsync(setup.Reception, setup.Patient, CancellationToken.None);
        Assert.NotNull(patient);
        Assert.Equal(patient, Assert.Single(await client.SearchPatientsAsync("Synthetic Patient", CancellationToken.None)));
        await V15AssertSingleDayAsync(client, first);
        await V15AssertSingleDayAsync(client, next);
        await V15AssertSingleDayAsync(client, first);
        Assert.Empty(await client.ListAppointmentsAsync(V15ClinicDay(next.StartUtc).AddDays(1), CancellationToken.None));
        Assert.Equal(patient, await registry.GetAsync(setup.Reception, setup.Patient, CancellationToken.None));
        Assert.Equal(first, await AppointmentService(scope).GetAsync(setup.Reception, first.AppointmentId, CancellationToken.None));
    }

    [Fact]
    public async Task JdcV15DentistReadsOnlyAssignedPatientAndOwnAppointmentThroughAcceptedEndpoints()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var own = await V15SeedAppointmentAsync(scope, setup, V15BookingAt(setup, DateTimeOffset.UtcNow.AddHours(2)));
        var other = await V15SeedOtherAppointmentAsync(scope, setup, own.StartUtc);
        await using var factory = CreateAppointmentApiFactory();
        using var reception = await CreateWorkflowClientAsync(scope.ServiceProvider, factory, setup.Reception);
        using var dentist = await CreateWorkflowClientAsync(scope.ServiceProvider, factory, setup.Dentist);
        await V15AssertRoleReadsAsync(new(reception.Http), new(dentist.Http), own, other);
    }

    private static async Task<AppointmentDto> V15SeedOtherAppointmentAsync(IServiceScope scope, BookingSetup setup, DateTimeOffset start)
    {
        var otherDentist = await SeedAccountAsync(scope.ServiceProvider, ClinicRole.Dentist);
        var registry = scope.ServiceProvider.GetRequiredService<IPatientManagementPort>();
        var request = new CreatePatientRequest(Guid.NewGuid(), $"JDC-{Guid.NewGuid():N}", new("Synthetic Other Patient", null, null, null));
        var result = await registry.CreateAsync(setup.Reception, request, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.NotNull(result.Patient);
        var otherSetup = setup with { Dentist = otherDentist, Patient = result.Patient.PatientId };
        var booking = V15BookingAt(otherSetup, start);
        return await V15SeedAppointmentAsync(scope, otherSetup, booking with { Slot = booking.Slot with { ChairNumber = 2 } });
    }

    private static async Task V15AssertRoleReadsAsync(JdcV15ReadClient reception, JdcV15ReadClient dentist, AppointmentDto own, AppointmentDto other)
    {
        var both = await reception.ListAppointmentsAsync(V15ClinicDay(own.StartUtc), CancellationToken.None);
        Assert.Equal(new[] { own, other }.OrderBy(item => item.AppointmentId), both.OrderBy(item => item.AppointmentId));
        Assert.Equal(other.PatientId, Assert.Single(await reception.SearchPatientsAsync("Synthetic Other Patient", CancellationToken.None)).PatientId);
        Assert.Equal(own.PatientId, Assert.Single(await dentist.SearchPatientsAsync("Synthetic Patient", CancellationToken.None)).PatientId);
        Assert.Empty(await dentist.SearchPatientsAsync("Synthetic Other Patient", CancellationToken.None));
        await V15AssertSingleDayAsync(dentist, own);
    }

    [Fact]
    public async Task JdcR01AcceptedReadsFeedScopedClinicAndMobileEligibility()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var setup = await SeedBookingAsync(scope.ServiceProvider);
        var own = await V15SeedAppointmentAsync(scope, setup, BookingRequest(setup));
        var other = await V15SeedOtherAppointmentAsync(scope, setup, own.StartUtc);
        await using var factory = CreateAppointmentApiFactory();
        using var reception = await CreateWorkflowClientAsync(scope.ServiceProvider, factory, setup.Reception);
        await R01AssertScopedReviewsAsync(new(reception.Http), own, other);
    }

    private static async Task R01AssertScopedReviewsAsync(JdcV15ReadClient reader, AppointmentDto own, AppointmentDto other)
    {
        var day = V15ClinicDay(own.StartUtc);
        var patients = await reader.SearchPatientsAsync("  synthetic   PATIENT  ", CancellationToken.None);
        var appointments = await reader.ListAppointmentsAsync(day, CancellationToken.None);
        Assert.Equal(own.PatientId, Assert.Single(patients).PatientId);
        Assert.Equal(new[] { own, other }.OrderBy(row => row.AppointmentId), appointments.OrderBy(row => row.AppointmentId));
        Assert.Equal(own, Assert.Single(JdcV17ReschedulePreview.Eligible(day, patients, appointments)));
        Assert.Equal(own, Assert.Single(JdcV18LifecyclePreview.Eligible(day, patients, appointments)));
        Assert.Equal(JdcV18LifecycleOutcome.ReviewOnly, JdcV18LifecyclePreview.Review(day, own.AppointmentId, AppointmentStatus.Cancelled, "before", patients, appointments));
        Assert.Equal(appointments.OrderBy(row => row.AppointmentId),
            (await reader.ListAppointmentsAsync(day, CancellationToken.None)).OrderBy(row => row.AppointmentId));
    }

    private static async Task<AppointmentDto> V15SeedAppointmentAsync(IServiceScope scope, BookingSetup setup, CreateAppointmentRequest request)
    {
        var result = await AppointmentService(scope).CreateAsync(setup.Reception, request, CancellationToken.None);
        Assert.Equal("accepted", result.Outcome);
        Assert.NotNull(result.Appointment);
        Assert.Equal(request.AppointmentId, result.Appointment.AppointmentId);
        Assert.Equal(request.PatientId, result.Appointment.PatientId);
        return result.Appointment;
    }

    private static CreateAppointmentRequest V15BookingAt(BookingSetup setup, DateTimeOffset start)
    {
        var rounded = DateTimeOffset.FromUnixTimeSeconds(start.ToUnixTimeSeconds());
        var request = BookingRequest(setup);
        return request with { Slot = request.Slot with { StartUtc = rounded, EndUtc = rounded.AddMinutes(30) } };
    }

    private static DateOnly V15ClinicDay(DateTimeOffset start) => DateOnly.FromDateTime(start.ToOffset(TimeSpan.FromMinutes(345)).DateTime);

    private static async Task V15AssertSingleDayAsync(JdcV15ReadClient client, AppointmentDto expected)
    {
        var actual = Assert.Single(await client.ListAppointmentsAsync(V15ClinicDay(expected.StartUtc), CancellationToken.None));
        Assert.Equal(expected, actual);
        Assert.Equal(1L, actual.RowVersion);
        Assert.Equal(AppointmentStatus.Scheduled, actual.Status);
    }
}
