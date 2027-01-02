using System.Runtime.CompilerServices;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class StaffWorkspaceSafetyTests
{
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000501");
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 4, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MissingAllergyAnswerIsNeverShownAsNone()
    {
        Assert.Equal(AllergyState.NotRecorded, AllergySummary.From([]).State);
        Assert.Equal(AllergyState.NotRecorded, AllergySummary.From([Entry(1, ClinicalHistoryStatus.NotAsked, "-")]).State);
        Assert.Equal(AllergyState.Unknown, AllergySummary.From([Entry(1, ClinicalHistoryStatus.Unknown, "Unsure")]).State);
        Assert.Equal(AllergyState.NoneReported, AllergySummary.From([Entry(1, ClinicalHistoryStatus.NoneReported, "None")]).State);
    }

    [Fact]
    public void EveryCurrentAllergyIsShownNotOnlyTheNewest()
    {
        var view = AllergySummary.From([Entry(1, ClinicalHistoryStatus.Present, "Penicillin"), Entry(2, ClinicalHistoryStatus.Present, "Latex")]);
        Assert.Equal(AllergyState.Present, view.State);
        Assert.Equal("Latex; Penicillin", view.Text);
    }

    [Fact]
    public void AllergyStaysUntilAnEntryExplicitlyReplacesIt()
    {
        var penicillin = Entry(1, ClinicalHistoryStatus.Present, "Penicillin");
        var unlinked = AllergySummary.From([penicillin, Entry(2, ClinicalHistoryStatus.NoneReported, "None")]);
        Assert.Equal(AllergyState.Present, unlinked.State);
        Assert.Contains("check with the patient", unlinked.Text, StringComparison.Ordinal);
        var replaced = AllergySummary.From([penicillin, Entry(2, ClinicalHistoryStatus.NoneReported, "None", penicillin.EntryId)]);
        Assert.Equal(AllergyState.NoneReported, replaced.State);
    }

    [Fact]
    public async Task ToothButtonsCarryTheStyleScopeOfTheirComponent()
    {
        var html = await RenderChartAsync();
        var button = html[html.IndexOf("class=\"tooth-btn", StringComparison.Ordinal)..];
        Assert.Matches("^class=\"tooth-btn[^>]* b-[a-z0-9]+[ >]", button);
        Assert.Contains("aria-label=\"18: no recorded findings\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ClinicalWorkspacePanel")]
    [InlineData("BillingWorkspacePanel")]
    public void TypedTextIsBoundToOnePatient(string panel)
    {
        var page = ReadClientFile("ClinicMvpWorkspace.razor").ReplaceLineEndings("\n");
        Assert.Contains($"<{panel}\n                @key=\"SelectedPatient?.PatientId\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public void OfflineProgramCacheNeverAnswersServerRequests()
    {
        var worker = ReadClientFile(Path.Combine("wwwroot", "service-worker.published.js"));
        Assert.Contains(@"/^\/api(\/|$)/i", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("cache.put", worker, StringComparison.Ordinal);
    }

    private static MedicalHistoryEntryDto Entry(int minute, string status, string summary, Guid? replaces = null) =>
        new(Guid.NewGuid(), PatientId, ClinicalHistoryCategory.Allergies, status, summary, "Synthetic", null, null, replaces, Guid.NewGuid(), Start.AddMinutes(minute));

    private static async Task<string> RenderChartAsync()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<FdiOdontogram>(ParameterView.Empty)).ToHtmlString());
    }

    private static string ReadClientFile(string name, [CallerFilePath] string testFile = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(testFile)!, "..", "..", "src", "Janaki.Clinic.Client", name));
}
