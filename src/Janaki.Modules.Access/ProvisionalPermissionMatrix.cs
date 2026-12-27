using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class ProvisionalPermissionMatrix : IAuthorizationPort
{
    private static readonly Dictionary<ClinicRole, string[]> RolePermissions = BuildMatrix();

    public IReadOnlyCollection<string> ResolvePermissions(IReadOnlyCollection<ClinicRole> roles)
    {
        var resolved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            if (RolePermissions.TryGetValue(role, out var perms))
            {
                resolved.UnionWith(perms);
            }
        }
        return resolved.OrderBy(p => p, StringComparer.Ordinal).ToArray();
    }

    public bool HasPermission(IReadOnlyCollection<ClinicRole> roles, string permission) =>
        ResolvePermissions(roles).Contains(permission, StringComparer.Ordinal);

    private static Dictionary<ClinicRole, string[]> BuildMatrix() => new()
    {
        [ClinicRole.Receptionist] = [ClinicPermissions.AppointmentsRead, ClinicPermissions.AppointmentsWrite, ClinicPermissions.BillingPaymentWrite, ClinicPermissions.CatalogueRead],
        [ClinicRole.Dentist] = [ClinicPermissions.AppointmentsRead, ClinicPermissions.ClinicalRead, ClinicPermissions.ClinicalWrite, ClinicPermissions.CatalogueRead],
        [ClinicRole.DentalAssistant] = [ClinicPermissions.AppointmentsRead, ClinicPermissions.ClinicalRead, ClinicPermissions.CatalogueRead],
        [ClinicRole.Administrator] = [ClinicPermissions.AppointmentsRead, ClinicPermissions.AppointmentsWrite, ClinicPermissions.BillingDiscountOrReversal, ClinicPermissions.AccessAccountsManage, ClinicPermissions.AccessActivityRead, ClinicPermissions.CatalogueRead, ClinicPermissions.CatalogueWrite],
        [ClinicRole.Owner] = [ClinicPermissions.AppointmentsRead, ClinicPermissions.BillingDiscountOrReversal, ClinicPermissions.AccessAccountsManage, ClinicPermissions.AccessActivityRead, ClinicPermissions.ExportFull, ClinicPermissions.CatalogueRead, ClinicPermissions.CatalogueWrite]
    };
}
