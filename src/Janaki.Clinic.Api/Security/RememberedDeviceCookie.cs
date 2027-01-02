using System.Security.Cryptography;
using System.Text.Json;
using Janaki.Contracts;
using Microsoft.AspNetCore.DataProtection;

namespace Janaki.Clinic.Api.Security;

/// <summary>
/// Keeps a registered device's credential in an encrypted cookie that page scripts cannot read.
/// It replaces typing the credential only: password, MFA code and device block checks still apply at every sign-in.
/// </summary>
public sealed class RememberedDeviceCookie(IDataProtectionProvider protection)
{
    public const string CookieName = "janaki_device";
    private const string CookiePath = "/api/v1/auth";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("Janaki.Clinic.RememberedDevice.v1").ToTimeLimitedDataProtector();

    private sealed record DevicePayload(string DeviceId, string Credential);

    public string? ReadDeviceId(HttpRequest request) => Read(request)?.DeviceId;

    public LoginRequest Complete(HttpRequest http, LoginRequest login)
    {
        if (!string.IsNullOrWhiteSpace(login.DeviceCredential)) return login;
        var device = Read(http);
        return device is null ? login : login with { DeviceId = device.DeviceId, DeviceCredential = device.Credential };
    }

    public void Write(HttpResponse response, LoginRequest login)
    {
        var json = JsonSerializer.Serialize(new DevicePayload(login.DeviceId.Trim(), login.DeviceCredential));
        response.Cookies.Append(CookieName, _protector.Protect(json, Lifetime), BuildOptions(Lifetime));
    }

    public static void Forget(HttpResponse response) =>
        response.Cookies.Delete(CookieName, BuildOptions(null));

    private DevicePayload? Read(HttpRequest request)
    {
        if (!request.Cookies.TryGetValue(CookieName, out var value) || string.IsNullOrWhiteSpace(value)) return null;
        try { return JsonSerializer.Deserialize<DevicePayload>(_protector.Unprotect(value)); }
        catch (Exception ex) when (ex is CryptographicException or JsonException) { return null; }
    }

    private static CookieOptions BuildOptions(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = CookiePath,
        MaxAge = maxAge,
        IsEssential = true
    };
}
