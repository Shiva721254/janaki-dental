using System.Reflection;
using Microsoft.AspNetCore.Mvc;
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
    public void ModulesNeverReferenceOtherModulesOrInfrastructureDirectlyOrTransitively()
    {
        string[] forbidden = ["Janaki.Modules.", "Janaki.Infrastructure", "Janaki.Clinic.", "Janaki.Public.Web", "Npgsql"];
        foreach (var module in ModuleAssemblies)
        {
            var closure = CollectTransitiveJanakiAndDbRefs(module);
            var violations = FindViolations(closure, forbidden, module.GetName().Name!);
            Assert.Empty(violations);
        }
    }

    [Fact]
    public void ModuleServiceAndRepositoryImplementationsAreInternal()
    {
        foreach (var module in ModuleAssemblies)
        {
            var forbidden = module.GetExportedTypes().Where(IsForbiddenPublicType).ToList();
            Assert.Empty(forbidden);
        }
    }

    [Fact]
    public void PublicWebsiteNeverReferencesClinicModulesOrInfrastructureDirectlyOrTransitively()
    {
        var closure = CollectTransitiveJanakiAndDbRefs(typeof(Janaki.Public.Web.Program).Assembly);
        string[] forbidden = ["Janaki.Modules.", "Janaki.Clinic.", "Janaki.Infrastructure", "Janaki.Contracts"];
        Assert.Empty(FindViolations(closure, forbidden, "Janaki.Public.Web"));
    }

    [Fact]
    public void BlazorClientNeverReferencesServerApiModulesOrDatabaseDriversDirectlyOrTransitively()
    {
        var closure = CollectTransitiveJanakiAndDbRefs(typeof(Janaki.Clinic.Client.Program).Assembly);
        string[] forbidden = ["Janaki.Modules.", "Janaki.Clinic.Api", "Janaki.Infrastructure", "Npgsql"];
        Assert.Empty(FindViolations(closure, forbidden, "Janaki.Clinic.Client"));
    }

    [Fact]
    public void ContractsAssemblyHasZeroFrameworkOrDatabaseDependencies()
    {
        var closure = CollectTransitiveJanakiAndDbRefs(typeof(Janaki.Contracts.IClinicClock).Assembly);
        string[] forbidden = ["Microsoft.AspNetCore", "Npgsql"];
        Assert.Empty(FindViolations(closure, forbidden, "Janaki.Contracts"));
    }

    [Fact]
    public void ClinicApiControllersDependOnlyOnServiceInterfacesNotRepositoriesOrDatabase()
    {
        var controllers = typeof(Janaki.Clinic.Api.Program).Assembly
            .GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract);
        foreach (var controller in controllers)
        {
            var violations = FindForbiddenControllerDependencies(controller);
            Assert.Empty(violations);
        }
    }

    [Fact]
    public void NegativeFixtureDetectsForbiddenModuleAndControllerViolations()
    {
        string[] badModuleRefs = ["Janaki.Contracts", "Janaki.Modules.Clinical", "Npgsql"];
        string[] forbidden = ["Janaki.Modules.", "Npgsql"];
        Assert.Equal(2, FindViolations(badModuleRefs, forbidden, "Janaki.Modules.Billing").Count);
        var badControllerViolations = FindForbiddenControllerDependencies(typeof(ForbiddenSampleController));
        Assert.Single(badControllerViolations);
    }

    private static HashSet<string> CollectTransitiveJanakiAndDbRefs(Assembly root)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<Assembly>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            EnqueueDirectRefs(queue.Dequeue(), visited, queue);
        }
        return visited;
    }

    private static void EnqueueDirectRefs(Assembly current, HashSet<string> visited, Queue<Assembly> queue)
    {
        foreach (var refName in current.GetReferencedAssemblies())
        {
            var name = refName.Name ?? string.Empty;
            if (!visited.Add(name) || !name.StartsWith("Janaki.", StringComparison.Ordinal)) continue;
            TryEnqueueLoadedAssembly(refName, queue);
        }
    }

    private static void TryEnqueueLoadedAssembly(AssemblyName refName, Queue<Assembly> queue)
    {
        try { queue.Enqueue(Assembly.Load(refName)); }
        catch { /* non-loadable reference already recorded by name */ }
    }

    private static List<string> FindViolations(
        IEnumerable<string> refs, string[] forbiddenPrefixes, string selfName) =>
        refs.Where(r => r != selfName && forbiddenPrefixes.Any(p => r.StartsWith(p, StringComparison.Ordinal)))
            .ToList();

    private static List<string> FindForbiddenControllerDependencies(Type controllerType) =>
        controllerType.GetConstructors()
            .SelectMany(c => c.GetParameters())
            .Select(p => p.ParameterType.FullName ?? p.ParameterType.Name)
            .Where(n => n.Contains("Repository", StringComparison.Ordinal) || n.Contains("Npgsql", StringComparison.Ordinal))
            .ToList();

    private static bool IsForbiddenPublicType(Type type) =>
        type.Name.EndsWith("Service", StringComparison.Ordinal) ||
        type.Name.EndsWith("Repository", StringComparison.Ordinal);

    private interface IFakeRepository;

    private sealed class ForbiddenSampleController(IFakeRepository repository) : ControllerBase
    {
        public IFakeRepository Repository => repository;
    }
}
