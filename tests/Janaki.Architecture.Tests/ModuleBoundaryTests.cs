using System.Reflection;
using Xunit;

namespace Janaki.Architecture.Tests;

public sealed class ModuleBoundaryTests
{
    private static readonly Assembly[] ModuleAssemblies =
    [
        typeof(Janaki.Modules.Patients.PatientsModuleExtensions).Assembly,
        typeof(Janaki.Modules.Appointments.AppointmentsModuleExtensions).Assembly,
        typeof(Janaki.Modules.Clinical.ClinicalModuleExtensions).Assembly,
        typeof(Janaki.Modules.Billing.BillingModuleExtensions).Assembly,
        typeof(Janaki.Modules.Catalogue.CatalogueModuleExtensions).Assembly,
        typeof(Janaki.Modules.Access.AccessModuleExtensions).Assembly
    ];

    [Fact]
    public void ModulesNeverReferenceOtherModulesOrInfrastructure()
    {
        foreach (var module in ModuleAssemblies)
        {
            var refs = GetReferencedNames(module);
            Assert.DoesNotContain(refs, r => r.StartsWith("Janaki.Modules.", StringComparison.Ordinal));
            Assert.DoesNotContain(refs, r => r == "Janaki.Infrastructure");
            Assert.DoesNotContain(refs, r => r.StartsWith("Janaki.Clinic.", StringComparison.Ordinal));
            Assert.DoesNotContain(refs, r => r == "Janaki.Public.Web");
        }
    }

    [Fact]
    public void ModuleServiceAndRepositoryImplementationsAreInternal()
    {
        foreach (var module in ModuleAssemblies)
        {
            var exported = module.GetExportedTypes();
            var forbidden = exported.Where(IsForbiddenPublicType).ToList();
            Assert.Empty(forbidden);
        }
    }

    [Fact]
    public void PublicWebsiteNeverReferencesClinicModulesOrInfrastructure()
    {
        var refs = GetReferencedNames(typeof(Janaki.Public.Web.Program).Assembly);
        Assert.DoesNotContain(refs, r => r.StartsWith("Janaki.Modules.", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.StartsWith("Janaki.Clinic.", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r == "Janaki.Infrastructure");
    }

    [Fact]
    public void BlazorClientNeverReferencesServerApiModulesOrDatabaseDrivers()
    {
        var refs = GetReferencedNames(typeof(Janaki.Clinic.Client.Program).Assembly);
        Assert.DoesNotContain(refs, r => r.StartsWith("Janaki.Modules.", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r == "Janaki.Clinic.Api");
        Assert.DoesNotContain(refs, r => r == "Janaki.Infrastructure");
        Assert.DoesNotContain(refs, r => r == "Npgsql");
    }

    [Fact]
    public void ContractsAssemblyHasZeroFrameworkOrDatabaseDependencies()
    {
        var refs = GetReferencedNames(typeof(Janaki.Contracts.IClinicClock).Assembly);
        Assert.DoesNotContain(refs, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r == "Npgsql");
    }

    private static string[] GetReferencedNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToArray();

    private static bool IsForbiddenPublicType(Type type) =>
        type.Name.EndsWith("Service", StringComparison.Ordinal) ||
        type.Name.EndsWith("Repository", StringComparison.Ordinal);
}
