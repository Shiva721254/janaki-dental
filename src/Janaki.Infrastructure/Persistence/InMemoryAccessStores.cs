using System.Collections.Concurrent;
using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryStaffAccountStore : IStaffAccountStore
{
    private readonly ConcurrentDictionary<Guid, StaffAccountRecord> _accounts = new();
    private readonly ConcurrentDictionary<Guid, RecoveryCodeRecord> _codes = new();

    public Task<StaffAccountRecord?> FindByUsernameAsync(string username, CancellationToken cancellationToken) =>
        Task.FromResult(_accounts.Values.FirstOrDefault(a => string.Equals(a.Username, username, StringComparison.OrdinalIgnoreCase)));

    public Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult(_accounts.GetValueOrDefault(accountId));

    public Task CreateAsync(StaffAccountRecord account, CancellationToken cancellationToken)
    {
        _accounts[account.AccountId] = account;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(StaffAccountRecord account, CancellationToken cancellationToken)
    {
        _accounts[account.AccountId] = account;
        return Task.CompletedTask;
    }

    public Task ReplaceRolesAsync(Guid accountId, IReadOnlyCollection<ClinicRole> roles, CancellationToken cancellationToken)
    {
        if (_accounts.TryGetValue(accountId, out var existing))
        {
            _accounts[accountId] = existing with { Roles = roles.ToArray() };
        }
        return Task.CompletedTask;
    }

    public Task SaveRecoveryCodesAsync(Guid accountId, IReadOnlyCollection<RecoveryCodeRecord> codes, CancellationToken cancellationToken)
    {
        foreach (var code in codes) _codes[code.CodeId] = code;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RecoveryCodeRecord>> GetUnusedRecoveryCodesAsync(Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecoveryCodeRecord>>(
            _codes.Values.Where(c => c.AccountId == accountId && !c.UsedUtc.HasValue).ToArray());

    public Task MarkRecoveryCodeUsedAsync(Guid codeId, DateTimeOffset usedUtc, CancellationToken cancellationToken)
    {
        if (_codes.TryGetValue(codeId, out var existing))
        {
            _codes[codeId] = existing with { UsedUtc = usedUtc };
        }
        return Task.CompletedTask;
    }
}

internal sealed class InMemorySessionStore : ISessionStore
{
    private readonly ConcurrentDictionary<Guid, SessionRecord> _sessions = new();

    public Task CreateAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        _sessions[session.SessionId] = session;
        return Task.CompletedTask;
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
        foreach (var s in _sessions.Values.Where(predicate).ToArray())
        {
            _sessions[s.SessionId] = s with { RevokedUtc = revokedUtc };
        }
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryDeviceStore : IDeviceStore
{
    private readonly ConcurrentDictionary<string, RegisteredDeviceRecord> _devices = new(StringComparer.Ordinal);

    public Task<RegisteredDeviceRecord?> FindByIdAsync(string deviceId, CancellationToken cancellationToken) =>
        Task.FromResult(_devices.GetValueOrDefault(deviceId));

    public Task UpsertAsync(RegisteredDeviceRecord device, CancellationToken cancellationToken)
    {
        _devices[device.DeviceId] = device;
        return Task.CompletedTask;
    }

    public Task SetBlockedAsync(string deviceId, bool isBlocked, CancellationToken cancellationToken)
    {
        if (_devices.TryGetValue(deviceId, out var d)) _devices[deviceId] = d with { IsBlocked = isBlocked };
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
        Task.FromResult<IReadOnlyList<ActivityAuditEntry>>(
            _entries.OrderByDescending(e => e.OccurredUtc).Take(limit).ToArray());
}
