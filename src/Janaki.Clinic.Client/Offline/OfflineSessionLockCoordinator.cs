using System.Security.Cryptography;
using Janaki.Contracts;

namespace Janaki.Clinic.Client.Offline;

public sealed class OfflineWebLockUnavailableException(string message) : InvalidOperationException(message);

public sealed record CrossTabLockMessage(
    string EventType,
    long LockEpoch,
    Guid? ActiveAccountId,
    string SourceTabId);

public sealed record CrossTabLockSnapshot(long LockEpoch, string LockState, Guid? ActiveAccountId);

public interface ICrossTabLockTransport
{
    long ReadLockEpoch();

    CrossTabLockSnapshot? ReadLockSnapshot();

    void WriteLockMetadata(long lockEpoch, string lockState, Guid? activeAccountId);

    void Broadcast(CrossTabLockMessage message);

    event Action<CrossTabLockMessage>? MessageReceived;
}

public interface IOfflineWebLockCoordinator
{
    bool IsAvailable { get; }

    Task<T> ExecuteExclusiveAsync<T>(
        string lockName,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken);
}

public interface IOfflineUnlockCredentialStore
{
    Task<OfflineUnlockState> ReadStateAsync(Guid accountId, CancellationToken cancellationToken);

    Task SaveStateAsync(OfflineUnlockState state, CancellationToken cancellationToken);

    Task WipeWrappedUnlockCredentialAsync(Guid accountId, CancellationToken cancellationToken);
}

public interface IOfflineSessionCoordinator
{
    string TabId { get; }

    long ObservedLockEpoch { get; }

    Task<OfflineUnlockDecision> TryUnlockOfflineAsync(
        Guid accountId,
        Func<CancellationToken, Task<byte[]?>> verifyPinAndUnwrapKey,
        CancellationToken cancellationToken);

    Task<OfflineUnlockDecision> EnsureActiveSessionAsync(Guid expectedAccountId, CancellationToken cancellationToken);

    Task LockAsync(CancellationToken cancellationToken);

    Task SwitchAccountAsync(Guid nextAccountId, CancellationToken cancellationToken);

    Task<bool> EvaluateInactivityAsync(CancellationToken cancellationToken);

    void RecordUserActivity();

    bool VerifyCurrentEpochOrLock(Guid? expectedAccountId = null);
}

public sealed class OfflineSessionCoordinator : IOfflineSessionCoordinator, IDisposable
{
    public const string OfflineMutexName = "janaki-offline-mutex";
    public const string LockNowEvent = "LOCK_NOW";
    public const string AccountSwitchedEvent = "ACCOUNT_SWITCHED";

    private readonly IOfflineDecryptedSessionState _vault;
    private readonly IOfflineUnlockCredentialStore _credentialStore;
    private readonly IOfflineSecurityPolicyEvaluator _policy;
    private readonly IOfflineWebLockCoordinator _webLocks;
    private readonly ICrossTabLockTransport _transport;
    private readonly IClinicClock _clock;
    private DateTimeOffset? _lastActivityUtc;

    public OfflineSessionCoordinator(
        IOfflineDecryptedSessionState vault,
        IOfflineUnlockCredentialStore credentialStore,
        IOfflineSecurityPolicyEvaluator policy,
        IOfflineWebLockCoordinator webLocks,
        ICrossTabLockTransport transport,
        IClinicClock clock,
        string? tabId = null)
    {
        _vault = vault ?? throw new ArgumentNullException(nameof(vault));
        _credentialStore = credentialStore ?? throw new ArgumentNullException(nameof(credentialStore));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _webLocks = webLocks ?? throw new ArgumentNullException(nameof(webLocks));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        TabId = string.IsNullOrWhiteSpace(tabId) ? Guid.NewGuid().ToString("N") : tabId;
        ObservedLockEpoch = SafeReadInitialEpoch();
        _transport.MessageReceived += OnCrossTabMessage;
    }

    public string TabId { get; }

    public long ObservedLockEpoch { get; private set; }

    public async Task<OfflineUnlockDecision> TryUnlockOfflineAsync(
        Guid accountId,
        Func<CancellationToken, Task<byte[]?>> verifyPinAndUnwrapKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verifyPinAndUnwrapKey);
        if (accountId == Guid.Empty)
            return new OfflineUnlockDecision(false, OfflineUnlockBlockReason.InvalidTimestamp, "Account ID is required.");
        if (!_webLocks.IsAvailable)
            return FailClosedWebLocksUnavailable();
        return await _webLocks.ExecuteExclusiveAsync(
            OfflineMutexName,
            ct => ExecuteUnlockLockedAsync(accountId, verifyPinAndUnwrapKey, ct),
            cancellationToken);
    }

    public async Task<OfflineUnlockDecision> EnsureActiveSessionAsync(Guid expectedAccountId, CancellationToken cancellationToken)
    {
        if (!_webLocks.IsAvailable) return FailClosedWebLocksUnavailable();
        if (expectedAccountId == Guid.Empty || !_vault.IsUnlocked || !VerifyCurrentEpochOrLock(expectedAccountId))
            return LockAndDeny(OfflineUnlockBlockReason.LocalUnlockLockedOut, "Session is locked or epoch/account mismatch detected.");
        return await _webLocks.ExecuteExclusiveAsync(
            OfflineMutexName,
            ct => ValidateActiveSessionLockedAsync(expectedAccountId, ct),
            cancellationToken);
    }

    public async Task LockAsync(CancellationToken cancellationToken)
    {
        ClearLocalSession();
        await PropagateLockTransitionAsync(LockNowEvent, activeAccountId: null, cancellationToken);
    }

    public async Task SwitchAccountAsync(Guid nextAccountId, CancellationToken cancellationToken)
    {
        ClearLocalSession();
        Guid? target = nextAccountId == Guid.Empty ? null : nextAccountId;
        await PropagateLockTransitionAsync(AccountSwitchedEvent, target, cancellationToken);
    }

    public async Task<bool> EvaluateInactivityAsync(CancellationToken cancellationToken)
    {
        if (!_vault.IsUnlocked) return false;
        if (_lastActivityUtc is null || _policy.IsInactivityLockExpired(_lastActivityUtc.Value, _clock.UtcNow))
        {
            await LockAsync(cancellationToken);
            return true;
        }

        return false;
    }

    public void RecordUserActivity()
    {
        if (VerifyCurrentEpochOrLock(_vault.ActiveAccountId) && _vault.IsUnlocked)
            _lastActivityUtc = _clock.UtcNow;
    }

    public bool VerifyCurrentEpochOrLock(Guid? expectedAccountId = null)
    {
        try
        {
            var snap = _transport.ReadLockSnapshot();
            if (snap is null || snap.LockEpoch != ObservedLockEpoch || snap.LockEpoch < 0)
                return FailClosedEpochReset(snap?.LockEpoch);
            if (_vault.IsUnlocked && (!string.Equals(snap.LockState, "unlocked", StringComparison.Ordinal) || snap.ActiveAccountId != (expectedAccountId ?? _vault.ActiveAccountId)))
                return FailClosedEpochReset(snap.LockEpoch);
            return true;
        }
        catch { return FailClosedEpochReset(null); }
    }

    public void Dispose() => _transport.MessageReceived -= OnCrossTabMessage;

    private async Task<OfflineUnlockDecision> ValidateActiveSessionLockedAsync(Guid expectedAccountId, CancellationToken ct)
    {
        var nowUtc = _clock.UtcNow;
        if (_lastActivityUtc is null || _policy.IsInactivityLockExpired(_lastActivityUtc.Value, nowUtc))
            return LockAndDeny(OfflineUnlockBlockReason.OfflineWindowExpired, "Session locked due to inactivity.");
        var state = await _credentialStore.ReadStateAsync(expectedAccountId, ct);
        var decision = _policy.EvaluateUnlockEligibility(state, nowUtc);
        if (!decision.Allowed) return LockAndDeny(decision.Reason, decision.Message);
        await _credentialStore.SaveStateAsync(state with { LastObservedUtc = MaxUtc(state.LastObservedUtc, nowUtc) }, ct);
        _lastActivityUtc = nowUtc;
        return decision;
    }

    private async Task<OfflineUnlockDecision> ExecuteUnlockLockedAsync(
        Guid accountId, Func<CancellationToken, Task<byte[]?>> verifyPinAndUnwrapKey, CancellationToken ct)
    {
        var nowUtc = _clock.UtcNow;
        var state = await _credentialStore.ReadStateAsync(accountId, ct);
        var eligibility = _policy.EvaluateUnlockEligibility(state, nowUtc);
        if (!eligibility.Allowed)
        {
            ClearLocalSession();
            return eligibility;
        }

        return await VerifyCredentialAndApplyAsync(state, nowUtc, verifyPinAndUnwrapKey, ct);
    }

    private async Task<OfflineUnlockDecision> VerifyCredentialAndApplyAsync(
        OfflineUnlockState state, DateTimeOffset nowUtc, Func<CancellationToken, Task<byte[]?>> verifyPinAndUnwrapKey, CancellationToken ct)
    {
        var key = await verifyPinAndUnwrapKey(ct);
        if (key is null || key.Length == 0) return await HandleFailedUnlockAsync(state, nowUtc, ct);
        await SaveUnlockedStateAsync(state, nowUtc, key, ct);
        return new OfflineUnlockDecision(true, OfflineUnlockBlockReason.None, "Unlocked.");
    }

    private async Task SaveUnlockedStateAsync(OfflineUnlockState state, DateTimeOffset nowUtc, byte[] key, CancellationToken ct)
    {
        try
        {
            var updated = state with { FailedUnlockCount = 0, LastObservedUtc = MaxUtc(state.LastObservedUtc, nowUtc) };
            await _credentialStore.SaveStateAsync(updated, ct);
            _vault.Unlock(state.AccountId, key);
            _lastActivityUtc = nowUtc;
            ObservedLockEpoch = Math.Max(ObservedLockEpoch, _transport.ReadLockEpoch());
            _transport.WriteLockMetadata(ObservedLockEpoch, "unlocked", state.AccountId);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private async Task<OfflineUnlockDecision> HandleFailedUnlockAsync(OfflineUnlockState state, DateTimeOffset nowUtc, CancellationToken ct)
    {
        ClearLocalSession();
        var nextCount = state.FailedUnlockCount + 1;
        var lockedOut = nextCount >= _policy.Options.MaxFailedUnlockAttempts;
        var updated = BuildFailedState(state, nowUtc, nextCount, lockedOut);
        if (lockedOut) await ApplyLockoutAsync(state.AccountId, ct);
        await _credentialStore.SaveStateAsync(updated, ct);
        return BuildFailedDecision(lockedOut);
    }

    private async Task ApplyLockoutAsync(Guid accountId, CancellationToken ct)
    {
        await _credentialStore.WipeWrappedUnlockCredentialAsync(accountId, ct);
        AdvanceAndBroadcast(LockNowEvent, activeAccountId: null);
    }

    private OfflineUnlockDecision FailClosedWebLocksUnavailable() =>
        LockAndDeny(OfflineUnlockBlockReason.WebLockUnavailable, "Web Locks API unavailable; failing closed.");

    private OfflineUnlockDecision LockAndDeny(OfflineUnlockBlockReason reason, string message)
    {
        ClearLocalSession();
        return new OfflineUnlockDecision(false, reason, message);
    }

    private bool FailClosedEpochReset(long? observedEpoch)
    {
        if (observedEpoch is >= 0) ObservedLockEpoch = Math.Max(ObservedLockEpoch, observedEpoch.Value);
        ClearLocalSession();
        return false;
    }

    private void ClearLocalSession()
    {
        _vault.ClearAndLock();
        _lastActivityUtc = null;
    }

    private long SafeReadInitialEpoch()
    {
        try
        {
            var epoch = _transport.ReadLockEpoch();
            return epoch >= 0 ? epoch : 0L;
        }
        catch { return 0L; }
    }

    private static OfflineUnlockState BuildFailedState(OfflineUnlockState state, DateTimeOffset nowUtc, int nextCount, bool lockedOut) =>
        state with
        {
            FailedUnlockCount = nextCount,
            LastObservedUtc = MaxUtc(state.LastObservedUtc, nowUtc),
            HasWrappedUnlockCredential = !lockedOut && state.HasWrappedUnlockCredential
        };

    private static OfflineUnlockDecision BuildFailedDecision(bool lockedOut) =>
        lockedOut
            ? new OfflineUnlockDecision(false, OfflineUnlockBlockReason.LocalUnlockLockedOut, "Local unlock locked after 5 failed attempts; sealed outbox preserved.")
            : new OfflineUnlockDecision(false, OfflineUnlockBlockReason.InvalidLocalCredential, "Invalid local unlock credential.");

    private Task<long> PropagateLockTransitionAsync(string eventType, Guid? activeAccountId, CancellationToken ct) =>
        _webLocks.IsAvailable
            ? _webLocks.ExecuteExclusiveAsync(OfflineMutexName, _ => Task.FromResult(AdvanceAndBroadcast(eventType, activeAccountId)), ct)
            : throw new OfflineWebLockUnavailableException("Web Locks API unavailable for lock propagation.");

    private long AdvanceAndBroadcast(string eventType, Guid? activeAccountId)
    {
        var nextEpoch = Math.Max(ObservedLockEpoch, _transport.ReadLockEpoch()) + 1L;
        ObservedLockEpoch = nextEpoch;
        _transport.WriteLockMetadata(nextEpoch, "locked", activeAccountId);
        _transport.Broadcast(new CrossTabLockMessage(eventType, nextEpoch, activeAccountId, TabId));
        return nextEpoch;
    }

    private void OnCrossTabMessage(CrossTabLockMessage message)
    {
        if (message.SourceTabId == TabId || message.LockEpoch < 0) return;
        ObservedLockEpoch = Math.Max(ObservedLockEpoch, message.LockEpoch);
        if (message.EventType is LockNowEvent or AccountSwitchedEvent) ClearLocalSession();
    }

    private static DateTimeOffset MaxUtc(DateTimeOffset? previous, DateTimeOffset nowUtc) =>
        previous is not null && previous.Value > nowUtc ? previous.Value : nowUtc;
}
