using Janaki.Clinic.Client;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrack003ReadSnapshotTests
{
    private static readonly DateOnly ClinicDate = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly JdcV15ReadRequest Original = new("Synthetic Patient A", ClinicDate);

    [Theory]
    [InlineData("Synthetic Patient A", 1)]
    [InlineData("Synthetic Patient B", 0)]
    [InlineData("Synthetic Patient B", 1)]
    public async Task DelayedSnapshotCannotMatchChangedControls(string stagedSearch, int stagedDay)
    {
        var reader = new DelayedReader();
        var read = JdcV15ReadSnapshot.RetrieveAsync(reader, Original, CancellationToken.None);
        var staged = new JdcV15ReadRequest(stagedSearch, ClinicDate.AddDays(stagedDay));
        Assert.False(read.IsCompleted);
        Assert.Equal(Original.Search, reader.ReceivedSearch);
        Assert.Equal(Original.ClinicDate, reader.ReceivedDate);
        reader.Complete();
        var snapshot = await read;
        Assert.False(snapshot.Matches(staged));
        Assert.True(snapshot.Matches(Original));
    }

    [Fact]
    public async Task SnapshotRequiresBothReadResultsAndRetainsIdentity()
    {
        var reader = new DelayedReader();
        var read = JdcV15ReadSnapshot.RetrieveAsync(reader, Original, CancellationToken.None);
        reader.CompletePatients();
        Assert.False(read.IsCompleted);
        reader.CompleteAppointments();
        var snapshot = await read;
        Assert.Equal(Original, snapshot.Request);
        Assert.Equal(reader.Patient, Assert.Single(snapshot.Patients));
        Assert.Equal(reader.Appointment, Assert.Single(snapshot.Appointments));
    }

    private sealed class DelayedReader : IJdcV15ReadClient
    {
        private readonly TaskCompletionSource<IReadOnlyList<PatientDetailsDto>> patients = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<IReadOnlyList<AppointmentDto>> appointments = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public PatientDetailsDto Patient { get; } = new(Guid.NewGuid(), "SYN-001", Original.Search, null, null, string.Empty, true, 1, Start, Start);
        public AppointmentDto Appointment { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 2, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 4);
        public string? ReceivedSearch { get; private set; }
        public DateOnly ReceivedDate { get; private set; }

        public Task<IReadOnlyList<PatientDetailsDto>> SearchPatientsAsync(string search, CancellationToken ct)
        {
            ReceivedSearch = search;
            return patients.Task;
        }

        public Task<IReadOnlyList<AppointmentDto>> ListAppointmentsAsync(DateOnly clinicDate, CancellationToken ct)
        {
            ReceivedDate = clinicDate;
            return appointments.Task;
        }

        public void CompletePatients() => patients.SetResult([Patient]);

        public void CompleteAppointments() => appointments.SetResult([Appointment]);

        public void Complete()
        {
            CompletePatients();
            CompleteAppointments();
        }
    }
}
