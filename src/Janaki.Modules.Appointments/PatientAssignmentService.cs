using Janaki.Contracts;

namespace Janaki.Modules.Appointments;

internal sealed class PatientAssignmentService(IPatientAssignmentRepository repository, IClinicClock clock) : IPatientAssignmentPort
{
    public Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, CancellationToken cancellationToken) =>
        repository.GetAssignedPatientIdsAsync(dentistAccountId, clock.UtcNow, cancellationToken);
}
