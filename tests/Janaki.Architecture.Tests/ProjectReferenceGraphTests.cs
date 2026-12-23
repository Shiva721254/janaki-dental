using System.Xml.Linq;
using Xunit;

namespace Janaki.Architecture.Tests;

public sealed class ProjectReferenceGraphTests
{
    private static readonly string[] ModuleNames =
    [
        "Janaki.Modules.Patients",
        "Janaki.Modules.Appointments",
        "Janaki.Modules.Clinical",
        "Janaki.Modules.Billing",
        "Janaki.Modules.Catalogue",
        "Janaki.Modules.Access"
    ];

    [Fact]
    public void ModuleProjectsHaveNoForbiddenDirectOrTransitiveProjectReferences()
    {
        var graph = LoadSolutionProjectGraph();
        string[] forbidden = ["Janaki.Modules.", "Janaki.Infrastructure", "Janaki.Clinic.", "Janaki.Public.Web"];
        foreach (var module in ModuleNames)
        {
            var closure = CollectTransitiveRefs(graph, module);
            Assert.Empty(FindForbidden(closure, forbidden, module));
        }
    }

    [Fact]
    public void PublicWebsiteProjectHasNoDirectOrTransitiveClinicReferences()
    {
        var graph = LoadSolutionProjectGraph();
        var closure = CollectTransitiveRefs(graph, "Janaki.Public.Web");
        string[] forbidden = ["Janaki.Modules.", "Janaki.Clinic.", "Janaki.Infrastructure", "Janaki.Contracts"];
        Assert.Empty(FindForbidden(closure, forbidden, "Janaki.Public.Web"));
    }

    [Fact]
    public void BlazorClientProjectHasNoDirectOrTransitiveServerOrModuleReferences()
    {
        var graph = LoadSolutionProjectGraph();
        var closure = CollectTransitiveRefs(graph, "Janaki.Clinic.Client");
        string[] forbidden = ["Janaki.Modules.", "Janaki.Clinic.Api", "Janaki.Infrastructure"];
        Assert.Empty(FindForbidden(closure, forbidden, "Janaki.Clinic.Client"));
    }

    [Fact]
    public void ContractsProjectHasZeroProjectReferences()
    {
        var graph = LoadSolutionProjectGraph();
        Assert.Empty(CollectTransitiveRefs(graph, "Janaki.Contracts"));
    }

    [Fact]
    public void NegativeFixtureDetectsDirectAndTransitiveForbiddenProjectReferences()
    {
        var synthetic = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Janaki.Public.Web"] = ["Janaki.Shared.Helper"],
            ["Janaki.Shared.Helper"] = ["Janaki.Clinic.Api"],
            ["Janaki.Modules.Billing"] = ["Janaki.Modules.Clinical"]
        };
        var pubClosure = CollectTransitiveRefs(synthetic, "Janaki.Public.Web");
        Assert.Single(FindForbidden(pubClosure, ["Janaki.Clinic."], "Janaki.Public.Web"));
        var billClosure = CollectTransitiveRefs(synthetic, "Janaki.Modules.Billing");
        Assert.Single(FindForbidden(billClosure, ["Janaki.Modules."], "Janaki.Modules.Billing"));
    }

    private static Dictionary<string, string[]> LoadSolutionProjectGraph()
    {
        var srcDir = Path.Combine(LocateRepoRoot(), "src");
        var graph = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var csproj in Directory.GetFiles(srcDir, "*.csproj", SearchOption.AllDirectories))
        {
            var name = Path.GetFileNameWithoutExtension(csproj);
            graph[name] = ReadDirectProjectRefs(csproj);
        }
        return graph;
    }

    private static string[] ReadDirectProjectRefs(string csprojPath)
    {
        var doc = XDocument.Load(csprojPath);
        return doc.Descendants()
            .Where(e => e.Name.LocalName == "ProjectReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .Where(v => !v.Contains("Janaki.Analyzers", StringComparison.Ordinal))
            .Select(v => Path.GetFileNameWithoutExtension(v.Replace('\\', '/')))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToArray();
    }

    private static HashSet<string> CollectTransitiveRefs(
        Dictionary<string, string[]> graph, string root)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            EnqueueChildren(graph, queue.Dequeue(), visited, queue);
        }
        return visited;
    }

    private static void EnqueueChildren(
        Dictionary<string, string[]> graph, string current, HashSet<string> visited, Queue<string> queue)
    {
        if (!graph.TryGetValue(current, out var children)) return;
        foreach (var child in children)
        {
            if (visited.Add(child)) queue.Enqueue(child);
        }
    }

    private static List<string> FindForbidden(
        IEnumerable<string> refs, string[] forbiddenPrefixes, string self) =>
        refs.Where(r => r != self && forbiddenPrefixes.Any(p => r.StartsWith(p, StringComparison.Ordinal)))
            .ToList();

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln")))
        {
            dir = dir.Parent;
        }
        return dir!.FullName;
    }
}
