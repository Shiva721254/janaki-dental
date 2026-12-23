using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal static class RoleDelegationPolicy
{
    private static bool IsPrivileged(ClinicRole role) =>
        role is ClinicRole.Owner or ClinicRole.Administrator;

    private static bool HasPrivilegedRole(IReadOnlyCollection<ClinicRole> roles) =>
        roles.Any(IsPrivileged);

    public static bool CanCreateAccount(
        IReadOnlyCollection<ClinicRole> actorRoles,
        IReadOnlyCollection<ClinicRole> requestedRoles)
    {
        if (HasPrivilegedRole(requestedRoles))
        {
            return actorRoles.Contains(ClinicRole.Owner);
        }
        return actorRoles.Contains(ClinicRole.Owner) || actorRoles.Contains(ClinicRole.Administrator);
    }

    public static bool CanModifyAccountRoles(
        IReadOnlyCollection<ClinicRole> actorRoles,
        IReadOnlyCollection<ClinicRole> targetCurrentRoles,
        IReadOnlyCollection<ClinicRole> requestedRoles,
        bool isSelf)
    {
        if (isSelf) return false;
        if (HasPrivilegedRole(targetCurrentRoles) || HasPrivilegedRole(requestedRoles))
        {
            return actorRoles.Contains(ClinicRole.Owner);
        }
        return actorRoles.Contains(ClinicRole.Owner) || actorRoles.Contains(ClinicRole.Administrator);
    }

    public static bool CanManageAccountLifecycle(
        IReadOnlyCollection<ClinicRole> actorRoles,
        IReadOnlyCollection<ClinicRole> targetCurrentRoles,
        bool isSelf)
    {
        if (isSelf) return false;
        if (HasPrivilegedRole(targetCurrentRoles))
        {
            return actorRoles.Contains(ClinicRole.Owner);
        }
        return actorRoles.Contains(ClinicRole.Owner) || actorRoles.Contains(ClinicRole.Administrator);
    }
}
