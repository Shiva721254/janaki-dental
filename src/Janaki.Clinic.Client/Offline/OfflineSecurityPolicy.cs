namespace Janaki.Clinic.Client.Offline;

public enum OfflineUnlockBlockReason
{
    None = 0,
    InvalidTimestamp = 1,
    NoOnlineAuthRecorded = 2,
    OfflineWindowExpired = 3,
    ClockRollbackDetected = 4,
    LocalUnlockLockedOut = 5,
    WebLockUnavailable = 6,
    InvalidLocalCredential = 7
}

public sealed record OfflineUnlockDecision(
    bool Allowed,
    OfflineUnlockBlockReason Reason,
    string Message);

public sealed record OfflineUnlockState(
    Guid AccountId,
    DateTimeOffset? LastOnlineAuthUtc,
    DateTimeOffset? LastObservedUtc,
    int FailedUnlockCount,
    bool HasWrappedUnlockCredential);

public sealed record OfflineSecurityPolicyOptions
{
    public static readonly TimeSpan DefaultInactivityLockTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan DefaultOfflineUnlockLimit = TimeSpan.FromHours(24);
    public static readonly TimeSpan MinOfflineUnlockLimit = TimeSpan.FromHours(12);
    public static readonly TimeSpan MaxOfflineUnlockLimit = TimeSpan.FromDays(7);
    public static readonly TimeSpan ReadCacheRetentionWindow = TimeSpan.FromDays(7);
    public static readonly TimeSpan MaxClockRollbackTolerance = TimeSpan.FromMinutes(5);
    public const int MaxConsecutiveFailedUnlocks = 5;

    private OfflineSecurityPolicyOptions(TimeSpan offlineUnlockLimit)
    {
        OfflineUnlockLimit = offlineUnlockLimit;
        InactivityLockTimeout = DefaultInactivityLockTimeout;
        CacheRetentionWindow = ReadCacheRetentionWindow;
        ClockRollbackTolerance = MaxClockRollbackTolerance;
        MaxFailedUnlockAttempts = MaxConsecutiveFailedUnlocks;
    }

    public TimeSpan OfflineUnlockLimit { get; }

    public TimeSpan InactivityLockTimeout { get; }

    public TimeSpan CacheRetentionWindow { get; }

    public TimeSpan ClockRollbackTolerance { get; }

    public int MaxFailedUnlockAttempts { get; }

    public static OfflineSecurityPolicyOptions Create(TimeSpan? offlineUnlockLimit = null)
    {
        var resolved = offlineUnlockLimit ?? DefaultOfflineUnlockLimit;
        if (resolved < MinOfflineUnlockLimit || resolved > MaxOfflineUnlockLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offlineUnlockLimit),
                "Offline unlock limit must be between 12 hours and 7 days.");
        }

        return new OfflineSecurityPolicyOptions(resolved);
    }
}

public interface IOfflineSecurityPolicyEvaluator
{
    OfflineSecurityPolicyOptions Options { get; }

    bool IsInactivityLockExpired(DateTimeOffset lastActivityUtc, DateTimeOffset nowUtc);

    bool IsClockRollbackDetected(DateTimeOffset lastObservedUtc, DateTimeOffset nowUtc);

    bool IsReadCacheEntryExpired(DateTimeOffset cachedUtc, DateTimeOffset nowUtc);

    bool IsOutboxEntryPastRetentionWindow(DateTimeOffset createdUtc, DateTimeOffset nowUtc);

    OfflineUnlockDecision EvaluateUnlockEligibility(OfflineUnlockState state, DateTimeOffset nowUtc);
}

public sealed class OfflineSecurityPolicyEvaluator(OfflineSecurityPolicyOptions options)
    : IOfflineSecurityPolicyEvaluator
{
    public OfflineSecurityPolicyOptions Options { get; } = options ?? throw new ArgumentNullException(nameof(options));

    public bool IsInactivityLockExpired(DateTimeOffset lastActivityUtc, DateTimeOffset nowUtc)
    {
        if (!IsUtc(lastActivityUtc) || !IsUtc(nowUtc)) return true;
        return nowUtc - lastActivityUtc >= Options.InactivityLockTimeout;
    }

    public bool IsClockRollbackDetected(DateTimeOffset lastObservedUtc, DateTimeOffset nowUtc)
    {
        if (!IsUtc(lastObservedUtc) || !IsUtc(nowUtc)) return true;
        return lastObservedUtc - nowUtc > Options.ClockRollbackTolerance;
    }

    public bool IsReadCacheEntryExpired(DateTimeOffset cachedUtc, DateTimeOffset nowUtc) =>
        !IsUtc(cachedUtc) || !IsUtc(nowUtc) || nowUtc - cachedUtc > Options.CacheRetentionWindow;

    public bool IsOutboxEntryPastRetentionWindow(DateTimeOffset createdUtc, DateTimeOffset nowUtc) =>
        !IsUtc(createdUtc) || !IsUtc(nowUtc) || nowUtc - createdUtc > Options.CacheRetentionWindow;

    public OfflineUnlockDecision EvaluateUnlockEligibility(OfflineUnlockState state, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.AccountId == Guid.Empty || !IsUtc(nowUtc))
            return Deny(OfflineUnlockBlockReason.InvalidTimestamp, "Valid account ID and UTC timestamp are required.");
        if (state.FailedUnlockCount < 0 || state.FailedUnlockCount >= Options.MaxFailedUnlockAttempts || !state.HasWrappedUnlockCredential)
            return Deny(OfflineUnlockBlockReason.LocalUnlockLockedOut, "Local offline unlock is locked; online login with MFA is required.");
        if (state.LastOnlineAuthUtc is null || !IsUtc(state.LastOnlineAuthUtc.Value))
            return Deny(OfflineUnlockBlockReason.NoOnlineAuthRecorded, "Online server authentication is required before offline unlock.");
        return EvaluateClockAndWindow(state, nowUtc);
    }

    private OfflineUnlockDecision EvaluateClockAndWindow(OfflineUnlockState state, DateTimeOffset nowUtc)
    {
        var anchorUtc = MaxAnchorUtc(state.LastOnlineAuthUtc!.Value, state.LastObservedUtc);
        if (IsClockRollbackDetected(anchorUtc, nowUtc))
            return Deny(OfflineUnlockBlockReason.ClockRollbackDetected, "Clock rollback detected; online re-authentication is required.");
        if (nowUtc - state.LastOnlineAuthUtc.Value > Options.OfflineUnlockLimit)
            return Deny(OfflineUnlockBlockReason.OfflineWindowExpired, "Online Re-Authentication Required — Offline Unlock Window Expired.");
        return new OfflineUnlockDecision(true, OfflineUnlockBlockReason.None, "Offline unlock permitted.");
    }

    private static DateTimeOffset MaxAnchorUtc(DateTimeOffset lastOnlineAuthUtc, DateTimeOffset? lastObservedUtc) =>
        lastObservedUtc is not null && lastObservedUtc.Value > lastOnlineAuthUtc
            ? lastObservedUtc.Value
            : lastOnlineAuthUtc;

    private static OfflineUnlockDecision Deny(OfflineUnlockBlockReason reason, string message) =>
        new(false, reason, message);

    private static bool IsUtc(DateTimeOffset timestamp) => timestamp.Offset == TimeSpan.Zero;
}
