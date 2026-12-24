using Janaki.Clinic.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicUiPresentationTests
{
    [Fact]
    public async Task PatientUiServiceSupportsSearchRegistrationAndDemographicEditing()
    {
        var svc = new SyntheticPatientUiService();
        var filtered = await svc.SearchAsync("SYN-001", CancellationToken.None);
        Assert.Single(filtered);
        var created = await svc.SaveAsync(new PatientFormModel { ClinicNumber = "SYN-009", FullName = "Synthetic New" }, null, CancellationToken.None);
        var updated = await svc.SaveAsync(new PatientFormModel { ClinicNumber = "SYN-001", FullName = "Aarav Updated" }, filtered[0].PatientId, CancellationToken.None);
        var invalid = await svc.SaveAsync(new PatientFormModel(), null, CancellationToken.None);
        Assert.True(created.Succeeded && updated.Succeeded && !invalid.Succeeded);
        Assert.Contains(await svc.SearchAsync("Aarav Updated", CancellationToken.None), p => p.RowVersion == 2L);
    }

    [Fact]
    public async Task CatalogueUiServiceSeparatesActiveAndInactiveHistoricalTreatments()
    {
        var svc = new SyntheticCatalogueUiService();
        var activeOnly = await svc.ListAsync(includeInactive: false, CancellationToken.None);
        var all = await svc.ListAsync(includeInactive: true, CancellationToken.None);
        Assert.True(all.Count > activeOnly.Count);
        Assert.All(activeOnly, t => Assert.True(t.IsActive));
        Assert.Contains(all, t => !t.IsActive && t.FormattedFeeNpr.StartsWith("NPR ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AppointmentUiServiceSupportsDailyWeeklyViewsAndVisibleChairConflicts()
    {
        var svc = new SyntheticAppointmentUiService();
        var daily = await svc.ListScheduleAsync("daily", CancellationToken.None);
        var weekly = await svc.ListScheduleAsync("weekly", CancellationToken.None);
        var dentistId = Guid.Parse("60000000-0000-0000-0000-000000000001");
        var conflict = await svc.SubmitBookingAsync(new AppointmentBookingInput(Guid.NewGuid(), dentistId, null, 1, "2027-03-10", "09:00", "09:30"), CancellationToken.None);
        var freeSlot = await svc.SubmitBookingAsync(new AppointmentBookingInput(Guid.NewGuid(), dentistId, null, 2, "2027-03-10", "10:00", "10:30"), CancellationToken.None);
        Assert.True(weekly.Count > daily.Count);
        Assert.Contains(daily, a => a.HasConflict && !string.IsNullOrWhiteSpace(a.ConflictReason));
        Assert.True(!conflict.Succeeded && conflict.IsConflict && freeSlot.Succeeded);
    }

    [Fact]
    public async Task OfflineSyncUiServiceManagesLockReauthAndConflictReviewWithoutSilentOverwrite()
    {
        var svc = new SyntheticOfflineSyncUiService();
        var locked = await svc.RequestLockAsync(CancellationToken.None);
        var unlocked = await svc.RequestReauthenticateAsync(CancellationToken.None);
        var items = await svc.ListPendingAndConflictsAsync(CancellationToken.None);
        var conflictItem = items.Single(i => i.State == "conflict");
        var reviewed = await svc.MarkConflictReviewedAsync(conflictItem.OperationId, CancellationToken.None);
        var afterState = await svc.GetBannerStateAsync(CancellationToken.None);
        Assert.True(locked.IsLocked && !unlocked.IsLocked && reviewed.Succeeded);
        Assert.Equal(0, afterState.ConflictCount);
        Assert.Equal(1, afterState.PendingSyncCount);
    }

    [Fact]
    public void ClinicUiPreviewServicesResolveViaDependencyInjection()
    {
        var services = new ServiceCollection();
        services.AddClinicUiPreviewServices();
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IClinicAuthUiService>());
        Assert.NotNull(provider.GetRequiredService<IPatientUiService>());
        Assert.NotNull(provider.GetRequiredService<ICatalogueUiService>());
        Assert.NotNull(provider.GetRequiredService<IAppointmentUiService>());
        Assert.NotNull(provider.GetRequiredService<IOfflineSyncUiService>());
    }

    [Fact]
    public void RazorComponentsIncludeWcagLandmarksSkipLinkLabelsAndZeroInlineScripts()
    {
        var uiDir = Path.Combine(LocateRepoRoot(), "src", "Janaki.Clinic.UI", "Components");
        var shell = File.ReadAllText(Path.Combine(uiDir, "ClinicWorkspaceShell.razor"));
        var status = File.ReadAllText(Path.Combine(uiDir, "OfflineStatusBar.razor"));
        var patients = File.ReadAllText(Path.Combine(uiDir, "PatientManagementPanel.razor"));
        Assert.Contains("skip-link", shell, StringComparison.Ordinal);
        Assert.Contains("<main id=\"main-content\"", shell, StringComparison.Ordinal);
        Assert.Contains("role=\"status\"", status, StringComparison.Ordinal);
        Assert.Contains("<label for=\"patient-search\">", patients, StringComparison.Ordinal);
        Assert.All(Directory.GetFiles(uiDir, "*.razor"), f => Assert.DoesNotContain("<script", File.ReadAllText(f), StringComparison.OrdinalIgnoreCase));
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
