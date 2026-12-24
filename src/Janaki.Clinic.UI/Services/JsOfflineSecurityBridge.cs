using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Janaki.Clinic.UI.Services;

public sealed class JsOfflineSecurityBridge(IJSRuntime jsRuntime) : ISyncReceiptVerifier, IClinicUiOfflineLock, IAsyncDisposable
{
    private IJSObjectReference? _verifierModule;
    private IJSObjectReference? _lockModule;

    public async Task<ReceiptVerificationResult> VerifyAsync(
        SignedReceiptEnvelopeViewModel envelope,
        IReadOnlyList<SyncReceiptKeyViewModel> keys,
        SyncOperationEnvelopeInput expectedOperation,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        if (keys.Any(key => key.PublicJwk.D is not null)) return Fail("private_key_not_allowed");
        try
        {
            var result = await InvokeVerificationAsync(envelope, keys, expectedOperation, nowUtc, cancellationToken);
            return result is null ? Fail("invalid_browser_verification_result") : result;
        }
        catch (JSException) { return Fail("browser_verification_unavailable"); }
    }

    private async Task<ReceiptVerificationResult?> InvokeVerificationAsync(
        SignedReceiptEnvelopeViewModel envelope, IReadOnlyList<SyncReceiptKeyViewModel> keys,
        SyncOperationEnvelopeInput operation, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        _verifierModule ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "/js/offlineReceiptVerifier.js");
        return await _verifierModule.InvokeAsync<ReceiptVerificationResult?>("verifyBrowserReceipt", cancellationToken,
            envelope, keys.Select(MapPublicKey).ToArray(), BuildBinding(operation), nowUtc.ToUnixTimeMilliseconds());
    }

    private static object MapPublicKey(SyncReceiptKeyViewModel key) => new
    {
        key_id = key.KeyId,
        public_jwk = new { kty = key.PublicJwk.Kty, crv = key.PublicJwk.Crv, x = key.PublicJwk.X, y = key.PublicJwk.Y },
        not_before_utc = key.NotBeforeUtc,
        expires_utc = key.ExpiresUtc
    };

    private static object BuildBinding(SyncOperationEnvelopeInput operation) => new
    {
        operationId = operation.OperationId.ToString("D"),
        actorAccountId = operation.AuthorAccountId.ToString("D"),
        deviceId = operation.DeviceId
    };

    public async Task<bool> BroadcastCrossTabLockAsync(CancellationToken cancellationToken)
    {
        try
        {
            _lockModule ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "/js/offlineLockCoordinator.js");
            await _lockModule.InvokeVoidAsync("broadcastBrowserLock", cancellationToken);
            return true;
        }
        catch (JSException) { return false; }
    }

    public async ValueTask DisposeAsync()
    {
        var verifier = _verifierModule;
        var lockModule = _lockModule;
        _verifierModule = null;
        _lockModule = null;
        if (verifier is not null) await verifier.DisposeAsync();
        if (lockModule is not null) await lockModule.DisposeAsync();
    }

    private static ReceiptVerificationResult Fail(string reason) => new(false, null, null, null, reason);
}

public static class ClinicBrowserUiServiceExtensions
{
    public static IServiceCollection AddClinicUiBrowserServices(this IServiceCollection services)
    {
        services.AddClinicUiApiServices();
        services.AddScoped<JsOfflineSecurityBridge>();
        services.AddScoped<ISyncReceiptVerifier>(provider => provider.GetRequiredService<JsOfflineSecurityBridge>());
        services.AddScoped<IClinicUiOfflineLock>(provider => provider.GetRequiredService<JsOfflineSecurityBridge>());
        return services;
    }
}
