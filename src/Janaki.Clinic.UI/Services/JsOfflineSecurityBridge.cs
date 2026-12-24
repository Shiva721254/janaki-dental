using Microsoft.JSInterop;

namespace Janaki.Clinic.UI.Services;

public interface IOfflineSecurityJsBridge : IAsyncDisposable
{
    Task<bool> VerifyReceiptInBrowserAsync(
        SignedReceiptEnvelopeViewModel envelope,
        IReadOnlyList<SyncReceiptKeyViewModel> keys,
        SyncOperationEnvelopeInput expectedOperation,
        long nowUtcMs,
        CancellationToken cancellationToken);

    Task BroadcastCrossTabLockAsync(CancellationToken cancellationToken);
}

public sealed class JsOfflineSecurityBridge(IJSRuntime jsRuntime) : IOfflineSecurityJsBridge
{
    private IJSObjectReference? _verifierModule;
    private IJSObjectReference? _lockModule;

    public async Task<bool> VerifyReceiptInBrowserAsync(
        SignedReceiptEnvelopeViewModel envelope,
        IReadOnlyList<SyncReceiptKeyViewModel> keys,
        SyncOperationEnvelopeInput expectedOperation,
        long nowUtcMs,
        CancellationToken cancellationToken)
    {
        _verifierModule ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "/js/offlineReceiptVerifier.js");
        var binding = new { operationId = expectedOperation.OperationId.ToString("D"), actorAccountId = expectedOperation.AuthorAccountId.ToString("D"), deviceId = expectedOperation.DeviceId };
        var res = await _verifierModule.InvokeAsync<JsVerifyResult>("verifySyncReceipt", cancellationToken, envelope, keys, binding, nowUtcMs);
        return res.Ok;
    }

    public async Task BroadcastCrossTabLockAsync(CancellationToken cancellationToken)
    {
        _lockModule ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "/js/offlineLockCoordinator.js");
        await _lockModule.InvokeVoidAsync("writeLockMetadata", cancellationToken, "locked");
    }

    public async ValueTask DisposeAsync()
    {
        if (_verifierModule is not null) await _verifierModule.DisposeAsync();
        if (_lockModule is not null) await _lockModule.DisposeAsync();
    }

    private sealed record JsVerifyResult(bool Ok);
}
