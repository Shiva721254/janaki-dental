using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class DeviceRegistryService(
    IDeviceStore deviceStore,
    ISessionStore sessionStore,
    IAccessAuthenticationPort authentication,
    IActivityAuditPort audit,
    IClinicClock clock) : IDeviceRegistryPort
{
    public async Task<DeviceEnrollmentDto> RegisterDeviceAsync(
        Guid actorAccountId,
        RegisterDeviceRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId)) throw new ArgumentException("DeviceId is required.", nameof(request));
        await RequireStepUpMfaAsync(actorAccountId, "device.register", request.DeviceId.Trim(), request.StepUpMfaCode, cancellationToken);
        var credential = OpaqueTokenGenerator.GenerateSessionToken();
        var record = new RegisteredDeviceRecord(request.DeviceId.Trim(), request.Label.Trim(), OpaqueTokenGenerator.HashSecret(credential), 1, request.IsSharedWorkstation, false, clock.UtcNow);
        if (!await deviceStore.TryCreateAsync(record, cancellationToken))
        {
            await audit.RecordAsync(actorAccountId, "device.register", "device", record.DeviceId, "denied:device_already_registered", cancellationToken);
            throw new InvalidOperationException("device_already_registered");
        }
        await audit.RecordAsync(actorAccountId, "device.register", "device", record.DeviceId, "allowed", cancellationToken);
        return new DeviceEnrollmentDto(record.DeviceId, record.Label, record.IsSharedWorkstation, record.IsBlocked, credential);
    }

    public async Task BlockDeviceAsync(Guid actorAccountId, string deviceId, CancellationToken cancellationToken)
    {
        await deviceStore.SetBlockedAsync(deviceId, true, cancellationToken);
        await sessionStore.RevokeByDeviceAsync(deviceId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "device.block", "device", deviceId, "allowed", cancellationToken);
    }

    public async Task<DeviceEnrollmentDto> ReactivateDeviceAsync(
        Guid actorAccountId, string deviceId, string stepUpMfaCode, CancellationToken cancellationToken)
    {
        var existing = await deviceStore.FindByIdAsync(deviceId, cancellationToken)
            ?? throw new KeyNotFoundException($"Device {deviceId} not found.");
        await RequireStepUpMfaAsync(actorAccountId, "device.reactivate", deviceId, stepUpMfaCode, cancellationToken);
        var newCredential = OpaqueTokenGenerator.GenerateSessionToken();
        await deviceStore.ReactivateWithNewCredentialAsync(deviceId, OpaqueTokenGenerator.HashSecret(newCredential), clock.UtcNow, cancellationToken);
        await sessionStore.RevokeByDeviceAsync(deviceId, clock.UtcNow, cancellationToken);
        await audit.RecordAsync(actorAccountId, "device.reactivate", "device", deviceId, "allowed", cancellationToken);
        return new DeviceEnrollmentDto(existing.DeviceId, existing.Label, existing.IsSharedWorkstation, false, newCredential);
    }

    public async Task<IReadOnlyList<DeviceSummaryDto>> ListDevicesAsync(CancellationToken cancellationToken)
    {
        var devices = await deviceStore.ListAsync(cancellationToken);
        return devices
            .Select(d => new DeviceSummaryDto(d.DeviceId, d.Label, d.IsSharedWorkstation, d.IsBlocked, d.LastContactUtc))
            .ToArray();
    }

    private async Task RequireStepUpMfaAsync(Guid actorId, string action, string deviceId, string mfaCode, CancellationToken ct)
    {
        if (!await authentication.VerifyStepUpMfaAsync(actorId, mfaCode, ct))
        {
            await audit.RecordAsync(actorId, action, "device", deviceId, "denied:step_up_mfa_required", ct);
            throw new UnauthorizedAccessException("step_up_mfa_required");
        }
    }
}
