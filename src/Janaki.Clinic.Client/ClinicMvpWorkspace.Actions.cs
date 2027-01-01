using Janaki.Contracts;
using Microsoft.AspNetCore.Components.Routing;

namespace Janaki.Clinic.Client;

/// <summary>Navigation, device memory, and the actions that save to the server when staff are signed in.</summary>
public partial class ClinicMvpWorkspace
{
    public void Dispose()
    {
        Navigation.LocationChanged -= OnLocationChanged;
        GC.SuppressFinalize(this);
    }

    private bool IsHidden(string section) => activeTab != section;

    private void OpenSection(string section)
    {
        activeTab = section;
        Navigation.NavigateTo($"#{section}");
    }

    private void ListenForSectionLinks()
    {
        ApplySectionFromAddress(Navigation.Uri);
        Navigation.LocationChanged += OnLocationChanged;
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        ApplySectionFromAddress(e.Location);
        StateHasChanged();
    }

    private void ApplySectionFromAddress(string address)
    {
        var section = new Uri(address).Fragment.TrimStart('#');
        if (ShortcutTabs.Values.Contains(section)) activeTab = section;
    }

    private async Task LoadRememberedDeviceAsync()
    {
        try { rememberedDeviceId = await ApiClient.GetRememberedDeviceIdAsync(CancellationToken.None); }
        catch (HttpRequestException) { authUnavailable = true; }
    }

    private async Task HandleForgetDeviceAsync()
    {
        try
        {
            await ApiClient.ForgetDeviceAsync(CancellationToken.None);
            rememberedDeviceId = null;
        }
        catch (HttpRequestException ex) { authError = DescribeFailure(ex); }
    }

    private async Task HandleAddTreatmentAsync(TreatmentSummaryDto item)
    {
        if (!liveMode)
        {
            AddPracticeTreatment(item);
            return;
        }
        await RunCatalogueAsync(async () =>
        {
            var request = new CreateTreatmentRequest(item.Code, item.Name, item.DefaultDurationMinutes, item.DefaultFeeNpr);
            await ApiClient.CreateTreatmentAsync(request, CancellationToken.None);
            catalogueStatus = $"Added {item.Name} ({item.Code}).";
        });
    }

    private async Task HandleToggleTreatmentAsync(Guid treatmentId)
    {
        if (!liveMode)
        {
            TogglePracticeTreatment(treatmentId);
            return;
        }
        if (liveTreatments.FirstOrDefault(t => t.TreatmentId == treatmentId) is not { } current) return;
        await RunCatalogueAsync(async () =>
        {
            await ApiClient.SetTreatmentActiveAsync(current, !current.IsActive, CancellationToken.None);
            catalogueStatus = $"{current.Name} is now {(current.IsActive ? "inactive" : "active")}.";
        });
    }

    private async Task RunCatalogueAsync(Func<Task> action)
    {
        catalogueError = null;
        catalogueStatus = null;
        try { await action(); }
        catch (Exception ex)
        {
            catalogueError = $"Not saved. {DescribeFailure(ex)}";
            return;
        }
        await LoadLiveTreatmentsAsync();
    }

    private async Task HandleCreateRecallAsync(CreateRecallReminderRequest request)
    {
        if (!liveMode)
        {
            AddPracticeRecall(request);
            return;
        }
        await RunRecallAsync(async () =>
        {
            await ApiClient.CreateRecallAsync(request, CancellationToken.None);
            recallStatus = $"Recall saved for {request.DueDate:yyyy-MM-dd}.";
        });
    }

    private async Task HandleUpdateRecallStatusAsync((Guid RecallId, UpdateRecallStatusRequest Request) arg)
    {
        if (!liveMode)
        {
            UpdatePracticeRecall(arg);
            return;
        }
        await RunRecallAsync(async () =>
        {
            await ApiClient.UpdateRecallStatusAsync(arg.RecallId, arg.Request, CancellationToken.None);
            recallStatus = $"Recall marked {arg.Request.Status}.";
        });
    }

    private async Task RunRecallAsync(Func<Task> action)
    {
        recallError = null;
        recallStatus = null;
        try { await action(); }
        catch (Exception ex)
        {
            recallError = $"Not saved. {DescribeFailure(ex)}";
            return;
        }
        await LoadLiveRecallsAsync();
    }

    private async Task BuildLiveExportManifestAsync(string mfaStepUpCode)
    {
        liveExportManifest = null;
        liveExportManifest = await ApiClient.BuildExportManifestAsync(mfaStepUpCode, CancellationToken.None);
        adminStatus = $"The server created the export list ({liveExportManifest?.Artifacts.Count ?? 0} files).";
        await LoadLiveActivityAsync();
    }
}
