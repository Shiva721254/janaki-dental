using System.Globalization;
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

    internal static object MapPublicKey(SyncReceiptKeyViewModel key) => new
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

public sealed class JsOfflineWorkspaceStore(IJSRuntime jsRuntime) : IClinicOfflineWorkspaceStore, IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<ExternalLockCallbackProxy>? _callbackRef;

    public async Task InitializeCrossTabLockAsync(Func<Task> onExternalLockAsync, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        _callbackRef?.Dispose();
        _callbackRef = DotNetObjectReference.Create(new ExternalLockCallbackProxy(onExternalLockAsync));
        await mod.InvokeVoidAsync("initWorkspaceLock", cancellationToken, _callbackRef, $"tab-{Guid.NewGuid():N}");
    }

    public async Task<UiActionFeedback> BootstrapOfflinePartitionAsync(
        Guid accountId, string deviceId, IReadOnlyList<string> roles, string passphrase,
        DateTimeOffset serverLastOnlineAuthUtc, object? offlineCopyPayload, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        var opts = new JsBootstrapArgs(accountId.ToString("D"), deviceId, roles, passphrase, serverLastOnlineAuthUtc.ToUnixTimeMilliseconds(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), offlineCopyPayload);
        var res = await mod.InvokeAsync<JsOpResult>("bootstrapOfflinePartition", cancellationToken, opts);
        return new UiActionFeedback(res.Ok, res.Ok ? "Encrypted offline partition ready." : $"Offline bootstrap failed ({res.Reason}).");
    }

    public async Task<UiActionFeedback> UnlockOfflineWorkspaceAsync(
        Guid accountId, IReadOnlyList<string> roles, string passphrase, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        var opts = new JsUnlockArgs(accountId.ToString("D"), roles, passphrase, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var res = await mod.InvokeAsync<JsOpResult>("unlockOfflineWorkspace", cancellationToken, opts);
        return new UiActionFeedback(res.Ok, res.Ok ? "Encrypted offline vault unlocked." : $"Offline unlock failed ({res.Reason}).");
    }

    public async Task<ColdStartOfflineUnlockResult> UnlockColdStartOfflineWorkspaceAsync(
        Guid accountId, string passphrase, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        var opts = new JsColdUnlockArgs(accountId.ToString("D"), passphrase, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var res = await mod.InvokeAsync<JsColdUnlockResult>("unlockColdStartOfflineWorkspace", cancellationToken, opts);
        if (!IsValidColdUnlock(res, accountId, out var id))
            return new(false, $"Offline unlock failed ({res?.Reason ?? "unverified_offline_identity"}).", null);
        var session = new ClinicSessionViewModel(true, id, $"offline:{id:D}"[..16], res!.Roles!, [], res.DeviceId, IsOfflineLocalSession: true);
        return new(true, "Offline local vault unlocked from verified encrypted copy.", session);
    }

    private static bool IsValidColdUnlock(JsColdUnlockResult? res, Guid expectedAccountId, out Guid parsedId)
    {
        parsedId = Guid.Empty;
        if (res is null || !res.Ok || !Guid.TryParse(res.AccountId, out parsedId) || parsedId != expectedAccountId) return false;
        if (string.IsNullOrWhiteSpace(res.DeviceId) || res.Roles is null || res.Roles.Length == 0) return false;
        return res.Roles.All(r => r is "Receptionist" or "Dentist" or "DentalAssistant" or "Administrator" or "Owner");
    }

    public async Task<CachedOfflineCopyResult> ReadCachedOfflineCopyAsync(CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        return await mod.InvokeAsync<CachedOfflineCopyResult>("readCachedOfflineCopy", cancellationToken, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            ?? new CachedOfflineCopyResult(false, "invalid_cache_result", null);
    }

    public async Task<bool> UpdateOfflineCacheAsync(object offlineCopyPayload, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        var res = await mod.InvokeAsync<JsOpResult>("updateEncryptedOfflineCache", cancellationToken, offlineCopyPayload, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return res.Ok;
    }

    public async Task<UiActionFeedback> EnqueueDurableOperationAsync(
        SyncOperationEnvelopeInput input, string summaryLabel, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        var versionText = input.ExpectedRowVersion.ToString(CultureInfo.InvariantCulture);
        var opts = new JsEnqueueArgs(input.OperationId.ToString("D"), input.AuthorAccountId.ToString("D"), input.DeviceId, input.OperationType, input.ResourceId.ToString("D"), versionText, summaryLabel, input.Payload, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var res = await mod.InvokeAsync<JsOpResult>("enqueueDurableOperation", cancellationToken, opts);
        return new UiActionFeedback(res.Ok, res.Ok ? "Encrypted offline operation queued." : $"Offline enqueue rejected ({res.Reason}).");
    }

    private sealed record JsBootstrapArgs(string AccountId, string DeviceId, IReadOnlyList<string> Roles, string Passphrase, long ServerLastOnlineAuthUtcMs, long NowUtcMs, object? OfflineCopyPayload);

    private sealed record JsUnlockArgs(string AccountId, IReadOnlyList<string> Roles, string Passphrase, long NowUtcMs);

    private sealed record JsColdUnlockArgs(string AccountId, string Passphrase, long NowUtcMs);

    private sealed record JsColdUnlockResult(bool Ok, string? Reason, string? AccountId, string? DeviceId, string[]? Roles);

    private sealed record JsEnqueueArgs(string OperationId, string AuthorAccountId, string DeviceId, string OperationType, string ResourceId, string ExpectedRowVersion, string SummaryLabel, object Payload, long NowUtcMs);

    public async Task<IReadOnlyList<DurableOutboxEntryMetadata>> ListDurableOperationsAsync(CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        return await mod.InvokeAsync<DurableOutboxEntryMetadata[]>("listDurableOperations", cancellationToken, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) ?? [];
    }

    public async Task<DecryptedDurableOperationResult> DecryptDurableOperationAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        return await mod.InvokeAsync<DecryptedDurableOperationResult>(
            "decryptDurableOperation", cancellationToken, operationId.ToString("D"), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public async Task<ReceiptVerificationResult> ApplyVerifiedReceiptAsync(
        Guid operationId, SignedReceiptEnvelopeViewModel envelope, IReadOnlyList<SyncReceiptKeyViewModel> keys,
        DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        var args = new
        {
            operationId = operationId.ToString("D"),
            envelope,
            keyset = keys.Select(JsOfflineSecurityBridge.MapPublicKey).ToArray(),
            nowUtcMs = nowUtc.ToUnixTimeMilliseconds()
        };
        return await mod.InvokeAsync<ReceiptVerificationResult>("applyVerifiedReceiptToDurableOperation", cancellationToken, args);
    }

    public async Task<bool> MarkConflictReviewedAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        return await mod.InvokeAsync<bool>("markDurableConflictReviewed", cancellationToken, operationId.ToString("D"), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public async Task<OfflineWorkspaceSecurityState> GetSecurityStateAsync(CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        return await mod.InvokeAsync<OfflineWorkspaceSecurityState>("getWorkspaceSecurityState", cancellationToken);
    }

    public async Task<bool> LockWorkspaceAsync(CancellationToken cancellationToken)
    {
        var mod = await GetModuleAsync(cancellationToken);
        return await mod.InvokeAsync<bool>("lockWorkspaceNow", cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _callbackRef?.Dispose();
        var mod = _module;
        _module = null;
        if (mod is not null) await mod.DisposeAsync();
    }

    private async Task<IJSObjectReference> GetModuleAsync(CancellationToken ct) =>
        _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", ct, "/js/clinicOfflineWorkspaceAdapter.js");

    private sealed record JsOpResult(bool Ok, string? Reason);

    public sealed class ExternalLockCallbackProxy(Func<Task> onLockAsync)
    {
        [JSInvokable]
        public Task OnExternalLockTriggeredAsync() => onLockAsync();
    }
}

public static class ClinicBrowserUiServiceExtensions
{
    public static IServiceCollection AddClinicUiBrowserServices(this IServiceCollection services)
    {
        services.AddClinicUiApiServices();
        services.AddScoped<JsOfflineSecurityBridge>();
        services.AddScoped<ISyncReceiptVerifier>(provider => provider.GetRequiredService<JsOfflineSecurityBridge>());
        services.AddScoped<IClinicUiOfflineLock>(provider => provider.GetRequiredService<JsOfflineSecurityBridge>());
        services.AddScoped<IClinicOfflineWorkspaceStore, JsOfflineWorkspaceStore>();
        return services;
    }
}
