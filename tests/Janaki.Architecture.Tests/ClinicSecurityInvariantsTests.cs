using System.Xml.Linq;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Architecture.Tests;

public sealed class ClinicSecurityInvariantsTests
{
    [Fact]
    public void ContractsInterfacesDoNotLeakIQueryableReturnTypes()
    {
        var interfaces = typeof(ClinicRole).Assembly.GetTypes().Where(t => t.IsInterface && t.IsPublic);
        var leaks = interfaces
            .SelectMany(t => t.GetMethods())
            .Where(m => ContainsIQueryable(m.ReturnType))
            .Select(m => $"{m.DeclaringType?.Name}.{m.Name}")
            .ToArray();
        Assert.Empty(leaks);
    }

    [Fact]
    public void PublicWebsiteProjectNeverReferencesClinicModulesOrClinicApi()
    {
        var csprojPath = Path.Combine(FindRepoRoot(), "src", "Janaki.Public.Web", "Janaki.Public.Web.csproj");
        var references = XDocument.Load(csprojPath)
            .Descendants("ProjectReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .ToArray();
        Assert.DoesNotContain(references, r => r.Contains("Janaki.Clinic.", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.Contains("Janaki.Modules.", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.Contains("Janaki.Infrastructure", StringComparison.OrdinalIgnoreCase));
    }

    private static bool ContainsIQueryable(Type type)
    {
        if (type == typeof(IQueryable) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IQueryable<>)))
            return true;
        return type.IsGenericType && type.GetGenericArguments().Any(ContainsIQueryable);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
