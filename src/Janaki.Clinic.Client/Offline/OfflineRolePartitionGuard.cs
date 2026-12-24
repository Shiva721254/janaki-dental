using Janaki.Contracts;

namespace Janaki.Clinic.Client.Offline;

public enum OfflineKeyPartition
{
    ReceptionSchedule = 1,
    Clinical = 2
}

public interface IOfflineRolePartitionGuard
{
    bool CanAccessPartition(IReadOnlyCollection<ClinicRole> roles, OfflineKeyPartition partition);

    void EnsurePartitionAllowed(IReadOnlyCollection<ClinicRole> roles, OfflineKeyPartition partition);
}

public sealed class OfflineRolePartitionGuard : IOfflineRolePartitionGuard
{
    public bool CanAccessPartition(IReadOnlyCollection<ClinicRole> roles, OfflineKeyPartition partition)
    {
        if (roles is null || roles.Count == 0) return false;
        return partition switch
        {
            OfflineKeyPartition.ReceptionSchedule => roles.Any(IsClinicStaffRole),
            // P04 clinical partition is never accessible to Receptionist/Administrator-only roles.
            OfflineKeyPartition.Clinical => roles.Any(r => r is ClinicRole.Dentist or ClinicRole.DentalAssistant),
            _ => false
        };
    }

    public void EnsurePartitionAllowed(IReadOnlyCollection<ClinicRole> roles, OfflineKeyPartition partition)
    {
        if (!CanAccessPartition(roles, partition))
            throw new UnauthorizedAccessException($"Role set is not authorized for offline partition '{partition}'.");
    }

    private static bool IsClinicStaffRole(ClinicRole role) =>
        role is ClinicRole.Receptionist or ClinicRole.Dentist or ClinicRole.DentalAssistant or ClinicRole.Administrator or ClinicRole.Owner;
}
