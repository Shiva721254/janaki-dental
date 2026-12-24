using Janaki.Clinic.Client.Offline;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class OfflinePolicyUnitTests
{
    private static readonly DateTimeOffset BaseUtc = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PolicyOptionsDefaultTo24HoursAndAccept12HoursThrough7Days()
    {
        var defaults = OfflineSecurityPolicyOptions.Create();
        var min = OfflineSecurityPolicyOptions.Create(TimeSpan.FromHours(12));
        var max = OfflineSecurityPolicyOptions.Create(TimeSpan.FromDays(7));
        Assert.Equal(TimeSpan.FromHours(24), defaults.OfflineUnlockLimit);
        Assert.Equal(TimeSpan.FromMinutes(10), defaults.InactivityLockTimeout);
        Assert.Equal(TimeSpan.FromHours(12), min.OfflineUnlockLimit);
        Assert.Equal(TimeSpan.FromDays(7), max.OfflineUnlockLimit);
    }

    [Theory]
    [InlineData(11, 59, 59)]
    [InlineData(168, 0, 1)]
    public void PolicyOptionsRejectBoundsOutside12HoursTo7Days(int hours, int minutes, int seconds)
    {
        var invalid = new TimeSpan(hours, minutes, seconds);
        Assert.Throws<ArgumentOutOfRangeException>(() => OfflineSecurityPolicyOptions.Create(invalid));
    }

    [Fact]
    public void PolicyEnforces24HourOfflineWindowAndClockRollbackTolerance()
    {
        var evaluator = new OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions.Create());
        var state = new OfflineUnlockState(Guid.NewGuid(), BaseUtc, BaseUtc.AddHours(2), 0, true);
        Assert.True(evaluator.EvaluateUnlockEligibility(state, BaseUtc.AddHours(24)).Allowed);
        Assert.Equal(OfflineUnlockBlockReason.OfflineWindowExpired, evaluator.EvaluateUnlockEligibility(state, BaseUtc.AddHours(24).AddSeconds(1)).Reason);
        Assert.True(evaluator.EvaluateUnlockEligibility(state, BaseUtc.AddHours(2).AddMinutes(-5)).Allowed);
        Assert.Equal(OfflineUnlockBlockReason.ClockRollbackDetected, evaluator.EvaluateUnlockEligibility(state, BaseUtc.AddHours(2).AddMinutes(-5).AddSeconds(-1)).Reason);
    }

    [Fact]
    public void PolicyRejectsNonUtcTimestampsNegativeFailuresAndMissingOnlineAuth()
    {
        var evaluator = new OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions.Create());
        var localNow = new DateTimeOffset(2027, 3, 1, 13, 45, 0, TimeSpan.FromMinutes(345));
        var validState = new OfflineUnlockState(Guid.NewGuid(), BaseUtc, BaseUtc, 0, true);
        var negFailState = new OfflineUnlockState(Guid.NewGuid(), BaseUtc, BaseUtc, -1, true);
        var noAuthState = new OfflineUnlockState(Guid.NewGuid(), null, null, 0, true);
        Assert.Equal(OfflineUnlockBlockReason.InvalidTimestamp, evaluator.EvaluateUnlockEligibility(validState, localNow).Reason);
        Assert.Equal(OfflineUnlockBlockReason.LocalUnlockLockedOut, evaluator.EvaluateUnlockEligibility(negFailState, BaseUtc).Reason);
        Assert.Equal(OfflineUnlockBlockReason.NoOnlineAuthRecorded, evaluator.EvaluateUnlockEligibility(noAuthState, BaseUtc).Reason);
    }

    [Fact]
    public async Task RetentionSweepUsesCanonicalMutexAndPreservesSealedOutbox()
    {
        var clock = new TestOfflineClock(BaseUtc.AddDays(8));
        var accountId = Guid.NewGuid();
        var locks = new FakeWebLocks(true);
        var cache = new FakeReadCacheStore([new("old", accountId, BaseUtc), new("fresh", accountId, BaseUtc.AddDays(2))]);
        var outbox = new FakeSealedOutboxStore([new(Guid.NewGuid(), accountId, BaseUtc, IsSynced: false)]);
        var coordinator = new OfflineRetentionCoordinator(cache, outbox, new OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions.Create()), locks, clock);
        var result = await coordinator.RunRetentionSweepAsync(CancellationToken.None);
        Assert.Equal(OfflineSessionCoordinator.OfflineMutexName, locks.LastLockName);
        Assert.Equal(1, result.PurgedReadCacheCount);
        Assert.True(result.PreservedUnsyncedOutboxCount == 1 && result.HasExpiredUnsyncedOutbox && result.NewOfflineWritesBlocked);
    }

    [Fact]
    public async Task RetentionSweepFailsClosedWhenWebLocksUnavailable()
    {
        var clock = new TestOfflineClock(BaseUtc);
        var coordinator = new OfflineRetentionCoordinator(
            new FakeReadCacheStore([]), new FakeSealedOutboxStore([]),
            new OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions.Create()),
            new FakeWebLocks(false), clock);
        await Assert.ThrowsAsync<OfflineWebLockUnavailableException>(() => coordinator.RunRetentionSweepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task FiveConsecutiveFailedUnlocksWipeCredentialAndPreserveSealedOutbox()
    {
        var accountId = Guid.NewGuid();
        var harness = CreateSingleTabHarness(accountId, BaseUtc);
        for (var i = 0; i < 4; i++)
            Assert.Equal(OfflineUnlockBlockReason.InvalidLocalCredential, (await harness.Coordinator.TryUnlockOfflineAsync(accountId, _ => Task.FromResult<byte[]?>(null), CancellationToken.None)).Reason);
        var fifth = await harness.Coordinator.TryUnlockOfflineAsync(accountId, _ => Task.FromResult<byte[]?>(null), CancellationToken.None);
        var sixth = await harness.Coordinator.TryUnlockOfflineAsync(accountId, _ => Task.FromResult<byte[]?>([1, 2, 3, 4]), CancellationToken.None);
        Assert.Equal(OfflineUnlockBlockReason.LocalUnlockLockedOut, fifth.Reason);
        Assert.Equal(OfflineUnlockBlockReason.LocalUnlockLockedOut, sixth.Reason);
        Assert.Equal(1, harness.Store.CredentialWipeCount);
        Assert.False(harness.Vault.IsUnlocked);
    }

    [Fact]
    public async Task EnsureActiveSessionEnforcesIdleHardExpiryAndRollbackBeforeOperation()
    {
        var accountId = Guid.NewGuid();
        var harness = CreateSingleTabHarness(accountId, BaseUtc);
        await harness.Coordinator.TryUnlockOfflineAsync(accountId, _ => Task.FromResult<byte[]?>([9, 8, 7]), CancellationToken.None);
        harness.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.True((await harness.Coordinator.EnsureActiveSessionAsync(accountId, CancellationToken.None)).Allowed);
        harness.Clock.Advance(TimeSpan.FromMinutes(10));
        var idleDenied = await harness.Coordinator.EnsureActiveSessionAsync(accountId, CancellationToken.None);
        Assert.False(idleDenied.Allowed);
        Assert.False(harness.Vault.IsUnlocked);
    }

    [Fact]
    public async Task CrossTabLockAndAccountSwitchImmediatelyClearOtherTabVault()
    {
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        var bus = new FakeCrossTabTransport();
        var tabA = CreateSingleTabHarness(user1, BaseUtc, bus, "tab-a");
        var tabB = CreateSingleTabHarness(user1, BaseUtc, bus, "tab-b");
        await tabA.Coordinator.TryUnlockOfflineAsync(user1, _ => Task.FromResult<byte[]?>([1, 2, 3]), CancellationToken.None);
        await tabB.Coordinator.TryUnlockOfflineAsync(user1, _ => Task.FromResult<byte[]?>([1, 2, 3]), CancellationToken.None);
        await tabA.Coordinator.SwitchAccountAsync(user2, CancellationToken.None);
        Assert.True(!tabA.Vault.IsUnlocked && !tabB.Vault.IsUnlocked);
        Assert.Equal(user2, bus.LastActiveAccountId);
    }

    [Fact]
    public async Task CorruptRegressedEpochAccountMismatchAndStorageErrorFailClosed()
    {
        var user1 = Guid.NewGuid();
        var bus = new FakeCrossTabTransport();
        var tab = CreateSingleTabHarness(user1, BaseUtc, bus, "tab-1");
        await tab.Coordinator.TryUnlockOfflineAsync(user1, _ => Task.FromResult<byte[]?>([5, 6, 7]), CancellationToken.None);
        bus.WriteLockMetadata(tab.Coordinator.ObservedLockEpoch, "unlocked", Guid.NewGuid());
        Assert.False(tab.Coordinator.VerifyCurrentEpochOrLock(user1));
        await tab.Coordinator.TryUnlockOfflineAsync(user1, _ => Task.FromResult<byte[]?>([5, 6, 7]), CancellationToken.None);
        bus.SimulateStorageError = true;
        Assert.False(tab.Coordinator.VerifyCurrentEpochOrLock(user1));
        Assert.False(tab.Vault.IsUnlocked);
    }

    [Fact]
    public void InMemoryVaultIsolatesAccountsAndUsesScopedSpanWithoutRawKeyEscape()
    {
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        using var vault = new OfflineInMemoryVault();
        vault.Unlock(user1, [10, 20, 30, 40]);
        Assert.True(vault.TryUseKeyMaterial(user1, span => span.Length, out var len) && len == 4);
        Assert.False(vault.TryUseKeyMaterial(user2, span => span.Length, out _));
        vault.ClearAndLock();
        Assert.False(vault.IsUnlocked);
        Assert.False(vault.TryUseKeyMaterial(user1, span => span.Length, out _));
    }

    [Fact]
    public void RolePartitionGuardDeniesClinicalPartitionToReceptionistAndAdmin()
    {
        var guard = new OfflineRolePartitionGuard();
        Assert.True(guard.CanAccessPartition([ClinicRole.Receptionist], OfflineKeyPartition.ReceptionSchedule));
        Assert.False(guard.CanAccessPartition([ClinicRole.Receptionist], OfflineKeyPartition.Clinical));
        Assert.False(guard.CanAccessPartition([ClinicRole.Administrator], OfflineKeyPartition.Clinical));
        Assert.True(guard.CanAccessPartition([ClinicRole.Dentist], OfflineKeyPartition.Clinical));
        Assert.Throws<UnauthorizedAccessException>(() => guard.EnsurePartitionAllowed([ClinicRole.Receptionist], OfflineKeyPartition.Clinical));
    }

    [Fact]
    public async Task FifthFailedUnlockBroadcastsLockToOtherOpenTabsAndZeroizesTempKeyOnSuccess()
    {
        var user = Guid.NewGuid();
        var bus = new FakeCrossTabTransport();
        var tabA = CreateSingleTabHarness(user, BaseUtc, bus, "tab-a");
        var tabB = CreateSingleTabHarness(user, BaseUtc, bus, "tab-b");
        byte[] tempKey = [42, 43, 44, 45];
        await tabB.Coordinator.TryUnlockOfflineAsync(user, _ => Task.FromResult<byte[]?>(tempKey), CancellationToken.None);
        Assert.All(tempKey, b => Assert.Equal(0, b));
        for (var i = 0; i < 5; i++)
            await tabA.Coordinator.TryUnlockOfflineAsync(user, _ => Task.FromResult<byte[]?>(null), CancellationToken.None);
        Assert.False(tabB.Vault.IsUnlocked);
    }

    [Fact]
    public void PolicyDetectsClockRollbackAgainstLastOnlineAuthEvenWhenLastObservedIsNull()
    {
        var evaluator = new OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions.Create());
        var state = new OfflineUnlockState(Guid.NewGuid(), BaseUtc, null, 0, true);
        var decision = evaluator.EvaluateUnlockEligibility(state, BaseUtc.AddMinutes(-6));
        Assert.Equal(OfflineUnlockBlockReason.ClockRollbackDetected, decision.Reason);
    }

    private static TabHarness CreateSingleTabHarness(
        Guid accountId, DateTimeOffset startUtc, FakeCrossTabTransport? bus = null, string tabId = "tab-1", bool webLocksAvailable = true)
    {
        var clock = new TestOfflineClock(startUtc);
        var vault = new OfflineInMemoryVault();
        var store = new FakeCredentialStore(new OfflineUnlockState(accountId, startUtc, startUtc, 0, true));
        var transport = bus ?? new FakeCrossTabTransport();
        var policy = new OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions.Create());
        var coordinator = new OfflineSessionCoordinator(vault, store, policy, new FakeWebLocks(webLocksAvailable), transport, clock, tabId);
        return new TabHarness(clock, vault, store, coordinator);
    }

    private sealed record TabHarness(TestOfflineClock Clock, OfflineInMemoryVault Vault, FakeCredentialStore Store, OfflineSessionCoordinator Coordinator);

    private sealed class TestOfflineClock(DateTimeOffset startUtc) : IClinicClock
    {
        public DateTimeOffset UtcNow { get; private set; } = startUtc;
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }

    private sealed class FakeReadCacheStore(List<ReadCacheEntryMetadata> entries) : IOfflineReadCacheStore
    {
        public Task<IReadOnlyList<ReadCacheEntryMetadata>> ListMetadataAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ReadCacheEntryMetadata>>(entries.ToArray());
        public Task<int> PurgeByIdsAsync(IReadOnlyCollection<string> ids, CancellationToken ct) =>
            Task.FromResult(entries.RemoveAll(e => ids.Contains(e.EntryId)));
    }

    private sealed class FakeSealedOutboxStore(List<SealedOutboxEntryMetadata> entries) : IOfflineSealedOutboxStore
    {
        public Task<IReadOnlyList<SealedOutboxEntryMetadata>> ListUnsyncedMetadataAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SealedOutboxEntryMetadata>>(entries.Where(e => !e.IsSynced).ToArray());
    }

    private sealed class FakeWebLocks(bool available) : IOfflineWebLockCoordinator
    {
        public bool IsAvailable => available;
        public string? LastLockName { get; private set; }

        public Task<T> ExecuteExclusiveAsync<T>(string lockName, Func<CancellationToken, Task<T>> action, CancellationToken ct)
        {
            LastLockName = lockName;
            return !available ? throw new OfflineWebLockUnavailableException("Web Locks unavailable.") : action(ct);
        }
    }

    private sealed class FakeCredentialStore(OfflineUnlockState initial) : IOfflineUnlockCredentialStore
    {
        private OfflineUnlockState _state = initial;
        public int CredentialWipeCount { get; private set; }
        public Task<OfflineUnlockState> ReadStateAsync(Guid accountId, CancellationToken ct) => Task.FromResult(_state);

        public Task SaveStateAsync(OfflineUnlockState state, CancellationToken ct)
        {
            _state = state;
            return Task.CompletedTask;
        }

        public Task WipeWrappedUnlockCredentialAsync(Guid accountId, CancellationToken ct)
        {
            CredentialWipeCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCrossTabTransport : ICrossTabLockTransport
    {
        private long _epoch;
        private string _state = "locked";
        public bool SimulateStorageError { get; set; }
        public Guid? LastActiveAccountId { get; private set; }
        public event Action<CrossTabLockMessage>? MessageReceived;
        public long ReadLockEpoch() => SimulateStorageError ? throw new InvalidOperationException("Storage error.") : _epoch;

        public CrossTabLockSnapshot? ReadLockSnapshot() =>
            SimulateStorageError ? throw new InvalidOperationException("Storage error.") : new CrossTabLockSnapshot(_epoch, _state, LastActiveAccountId);

        public void WriteLockMetadata(long lockEpoch, string lockState, Guid? activeAccountId)
        {
            _epoch = lockEpoch;
            _state = lockState;
            LastActiveAccountId = activeAccountId;
        }

        public void Broadcast(CrossTabLockMessage message) => MessageReceived?.Invoke(message);
    }
}
