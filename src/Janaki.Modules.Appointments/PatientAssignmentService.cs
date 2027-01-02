using Janaki.Contracts;

namespace Janaki.Modules.Appointments;

internal sealed class PatientAssignmentService(IPatientAssignmentRepository repository) : IPatientAssignmentPort
{
    public Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(Guid dentistAccountId, CancellationToken cancellationToken) =>
        repository.GetAssignedPatientIdsAsync(dentistAccountId, cancellationToken);
}
