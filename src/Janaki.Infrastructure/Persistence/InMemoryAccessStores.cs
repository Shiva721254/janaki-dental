using System.Collections.Concurrent;
using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryStaffAccountStore : IStaffAccountStore
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, StaffAccountRecord> _accounts = [];
    private readonly Dictionary<Guid, RecoveryCodeRecord> _codes = [];

    public Task<int> CountAsync(CancellationToken cancellationToken)
    {
        lock (_sync) return Task.FromResult(_accounts.Count);
    }

    public Task<StaffAccountRecord?> FindByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        lock (_sync)
            return Task.FromResult(_accounts.Values.FirstOrDefault(a => string.Equals(a.Username, username, StringComparison.OrdinalIgnoreCase)));
    }

    public Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken)
    {
        lock (_sync) return Task.FromResult(_accounts.GetValueOrDefault(accountId));
    }

    public Task CreateAsync(StaffAccountRecord account, CancellationToken cancellationToken)
    {
        lock (_sync) _accounts[account.AccountId] = account;
        return Task.CompletedTask;
    }

    public Task<FailedAttemptOutcome> RecordFailedAttemptAsync(
        Guid accountId, int maxAttempts, DateTimeOffset lockoutUntilUtc, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (!_accounts.TryGetValue(accountId, out var a)) return Task.FromResult(new FailedAttemptOutcome(0, null));
            var count = a.FailedLoginCount + 1;
            var lockout = count >= maxAttempts ? lockoutUntilUtc : a.LockoutEndUtc;
            _accounts[accountId] = a with { FailedLoginCount = count, LockoutEndUtc = lockout };
            return Task.FromResult(new FailedAttemptOutcome(count, lockout));
        }
    }

    public Task ResetFailedAttemptsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_accounts.TryGetValue(accountId, out var a))
                _accounts[accountId] = a with { FailedLoginCount = 0, LockoutEndUtc = null };
        }
        return Task.CompletedTask;
    }

    public Task<bool> TryConsumeTotpStepAsync(Guid accountId, long matchedStep, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (!_accounts.TryGetValue(accountId, out var a) || a.LastTotpStep >= matchedStep) return Task.FromResult(false);
            _accounts[accountId] = a with { LastTotpStep = matchedStep };
            return Task.FromResult(true);
        }
    }

    public Task DeactivateAsync(Guid accountId, string newSecurityStamp, CancellationToken cancellationToken) =>
        MutateAccountAsync(accountId, a => a with { IsActive = false, SecurityStamp = newSecurityStamp });

    public Task UpdatePasswordAsync(Guid accountId, string newPasswordHash, string newSecurityStamp, CancellationToken cancellationToken) =>
        MutateAccountAsync(accountId, a => a with { PasswordHash = newPasswordHash, SecurityStamp = newSecurityStamp, FailedLoginCount = 0, LockoutEndUtc = null });

    public Task UpdateTotpSecretAsync(Guid accountId, string newProtectedSecret, string newSecurityStamp, CancellationToken cancellationToken) =>
        MutateAccountAsync(accountId, a => a with { TotpSecretProtected = newProtectedSecret, LastTotpStep = -1, SecurityStamp = newSecurityStamp });

    public Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, string newSecurityStamp, CancellationToken cancellationToken) =>
        MutateAccountAsync(accountId, a => a with { Roles = roles.ToArray(), SecurityStamp = newSecurityStamp });

    public Task ReplaceRecoveryCodesAsync(Guid accountId, IReadOnlyCollection<RecoveryCodeRecord> codes, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            foreach (var oldId in _codes.Values.Where(c => c.AccountId == accountId).Select(c => c.CodeId).ToArray())
                _codes.Remove(oldId);
            foreach (var code in codes) _codes[code.CodeId] = code;
        }
        return Task.CompletedTask;
    }

    public Task<bool> TryConsumeRecoveryCodeAsync(Guid accountId, string codeHash, DateTimeOffset usedUtc, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var match = _codes.Values.FirstOrDefault(c => c.AccountId == accountId && !c.UsedUtc.HasValue && string.Equals(c.CodeHash, codeHash, StringComparison.Ordinal));
            if (match is null) return Task.FromResult(false);
            _codes[match.CodeId] = match with { UsedUtc = usedUtc };
            return Task.FromResult(true);
        }
    }

    private Task MutateAccountAsync(Guid accountId, Func<StaffAccountRecord, StaffAccountRecord> mutator)
    {
        lock (_sync)
        {
            if (_accounts.TryGetValue(accountId, out var a)) _accounts[accountId] = mutator(a);
        }
        return Task.CompletedTask;
    }
}

internal sealed class InMemorySessionStore(IStaffAccountStore accountStore) : ISessionStore
{
    private readonly ConcurrentDictionary<Guid, SessionRecord> _sessions = new();

    public async Task<bool> TryCreateIfAccountValidAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        var account = await accountStore.FindByIdAsync(session.AccountId, cancellationToken);
        if (account is null || !account.IsActive || !string.Equals(account.SecurityStamp, session.AccountSecurityStamp, StringComparison.Ordinal))
        {
            return false;
        }
        _sessions[session.SessionId] = session;
        return true;
    }

    public Task<SessionRecord?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(_sessions.Values.FirstOrDefault(s => string.Equals(s.TokenHash, tokenHash, StringComparison.Ordinal)));

    public Task TouchAsync(Guid sessionId, DateTimeOffset lastSeenUtc, CancellationToken cancellationToken)
    {
        if (_sessions.TryGetValue(sessionId, out var s)) _sessions[sessionId] = s with { LastSeenUtc = lastSeenUtc };
        return Task.CompletedTask;
    }

    public Task RevokeByIdAsync(Guid sessionId, DateTimeOffset revokedUtc, CancellationToken cancellationToken)
    {
        if (_sessions.TryGetValue(sessionId, out var s)) _sessions[sessionId] = s with { RevokedUtc = revokedUtc };
        return Task.CompletedTask;
    }

    public Task RevokeByAccountAsync(Guid accountId, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        RevokeMatchingAsync(s => s.AccountId == accountId && !s.RevokedUtc.HasValue, revokedUtc);

    public Task RevokeByDeviceAsync(string deviceId, DateTimeOffset revokedUtc, CancellationToken cancellationToken) =>
        RevokeMatchingAsync(s => string.Equals(s.DeviceId, deviceId, StringComparison.Ordinal) && !s.RevokedUtc.HasValue, revokedUtc);

    private Task RevokeMatchingAsync(Func<SessionRecord, bool> predicate, DateTimeOffset revokedUtc)
    {
        foreach (var s in _sessions.Values.Where(predicate).ToArray()) _sessions[s.SessionId] = s with { RevokedUtc = revokedUtc };
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryDeviceStore : IDeviceStore
{
    private readonly ConcurrentDictionary<string, RegisteredDeviceRecord> _devices = new(StringComparer.Ordinal);

    public Task<RegisteredDeviceRecord?> FindByIdAsync(string deviceId, CancellationToken cancellationToken) =>
        Task.FromResult(_devices.GetValueOrDefault(deviceId));

    public Task<bool> TryCreateAsync(RegisteredDeviceRecord device, CancellationToken cancellationToken) =>
        Task.FromResult(_devices.TryAdd(device.DeviceId, device));

    public Task SetBlockedAsync(string deviceId, bool isBlocked, CancellationToken cancellationToken)
    {
        if (_devices.TryGetValue(deviceId, out var d)) _devices[deviceId] = d with { IsBlocked = isBlocked };
        return Task.CompletedTask;
    }

    public Task ReactivateWithNewCredentialAsync(string deviceId, string newCredentialHash, DateTimeOffset lastContactUtc, CancellationToken cancellationToken)
    {
        if (_devices.TryGetValue(deviceId, out var d))
            _devices[deviceId] = d with { IsBlocked = false, CredentialHash = newCredentialHash, LastContactUtc = lastContactUtc };
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RegisteredDeviceRecord>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RegisteredDeviceRecord>>(_devices.Values.OrderBy(d => d.DeviceId, StringComparer.Ordinal).ToArray());
}

internal sealed class InMemoryActivityAuditStore : IActivityAuditStore
{
    private readonly ConcurrentQueue<ActivityAuditEntry> _entries = new();

    public Task AppendAsync(ActivityAuditEntry entry, CancellationToken cancellationToken)
    {
        _entries.Enqueue(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ActivityAuditEntry>> ListRecentAsync(int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ActivityAuditEntry>>(_entries.OrderByDescending(e => e.OccurredUtc).Take(limit).ToArray());
}
