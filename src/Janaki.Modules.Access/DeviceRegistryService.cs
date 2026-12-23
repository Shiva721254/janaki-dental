using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class DeviceRegistryService(
    IDeviceStore deviceStore,
    ISessionStore sessionStore,
    IActivityAuditPort audit,
    IClinicClock clock) : IDeviceRegistryPort
{
    public async Task<RegisteredDeviceRecord> RegisterDeviceAsync(
        Guid? actorAccountId,
        RegisterDeviceRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId))
        {
            throw new ArgumentException("DeviceId is required.", nameof(request));
        }
        var record = new RegisteredDeviceRecord(request.DeviceId.Trim(), request.Label.Trim(), request.IsSharedWorkstation, false, clock.UtcNow);
        await deviceStore.UpsertAsync(record, cancellationToken);
        await audit.RecordAsync(actorAccountId, "device.register", "device", record.DeviceId, "allowed", cancellationToken);
        return record;
    }

    public async Task BlockDeviceAsync(Guid actorAccountId, string deviceId, CancellationToken cancellationToken)
    {
        await deviceStore.SetBlockedAsync(deviceId, true, cancellationToken);
        await sessionStore.RevokeByDeviceAsync(deviceId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "device.block", "device", deviceId, "allowed", cancellationToken);
    }

    public Task<IReadOnlyList<RegisteredDeviceRecord>> ListDevicesAsync(CancellationToken cancellationToken) =>
        deviceStore.ListAsync(cancellationToken);
}
