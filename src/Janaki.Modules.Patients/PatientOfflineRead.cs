using Janaki.Contracts;
using Janaki.Modules.Patients.Domain;

namespace Janaki.Modules.Patients;

internal sealed partial class PatientManagementService
{
    public async Task<IReadOnlyList<PatientDetailsDto>> ReadForOfflineAsync(Guid actor, IReadOnlyCollection<Guid> patientIds, CancellationToken ct)
    {
        transaction.RequireActive();
        if (patientIds.Count > OfflineCopyPolicy.MaximumRecords) throw new OfflineCopyLimitException();
        var access = await ResolveAccessAsync(actor, ct);
        if (access == PatientRegistryAccess.Denied) return [];
        var ids = await FilterOfflineIdsAsync(actor, access, patientIds, ct);
        if (ids.Count == 0) return [];
        var records = await repository.ListByIdsAsync(ids, ct);
        foreach (var record in records)
            await AuditAsync(actor, "patient.read", record.PatientId, "allowed", ct);
        return records.Select(record => new PatientAggregate(record).ToDto()).ToArray();
    }

    private async Task<IReadOnlyCollection<Guid>> FilterOfflineIdsAsync(Guid actor, PatientRegistryAccess access,
        IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (access == PatientRegistryAccess.Manage) return ids.Distinct().ToArray();
        var assigned = await assignments.GetAssignedPatientIdsAsync(actor, ct);
        return ids.Intersect(assigned).ToArray();
    }
}
