// NON-PRODUCTION PROTOTYPE ONLY (P00-R01).
// Prototype cookie authentication and server-side key recovery are NOT production-grade
// (no ASP.NET Core Identity, no MFA, no KMS key wrapping).
using P00ProofServer;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SyntheticStore>();
var app = builder.Build();

var swVersion = "1";
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        ctx.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        ctx.Response.Headers.Pragma = "no-cache";
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/sw.js", () => Results.Text(BuildServiceWorkerJs(swVersion), "application/javascript"));

app.MapPost("/api/v1/admin/sw-version/{version}", (string version) =>
{
    swVersion = version;
    return Results.Ok(new { swVersion });
});

app.MapPost("/api/v1/auth/login", (LoginRequest req, SyntheticStore store, HttpContext ctx) =>
{
    // JDC-SEC-003: always invalidate any prior session cookie before authenticating a new login attempt
    ctx.Response.Cookies.Delete("p00_session", new CookieOptions { Path = "/" });
    var user = store.Authenticate(req.Username, req.Password);
    if (user is null) return Results.Unauthorized();
    ctx.Response.Cookies.Append("p00_session", user.Username, new CookieOptions
    {
        HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/"
    });
    return Results.Ok(new { user.Username, user.Role, user.AllowedParts });
});

app.MapPost("/api/v1/auth/logout", (HttpContext ctx) =>
{
    ctx.Response.Cookies.Delete("p00_session");
    return Results.Ok();
});

app.MapGet("/api/v1/offline-copy", (SyntheticStore store, HttpContext ctx) =>
{
    var user = GetSessionUser(ctx, store);
    if (user is null) return Results.Unauthorized();
    var deviceId = ctx.Request.Headers["X-Device-Id"].ToString();
    if (!string.IsNullOrEmpty(deviceId) && store.IsDeviceBlocked(deviceId))
        return Results.StatusCode(403);
    return Results.Ok(store.GetOfflineCopy(user));
});

app.MapPut("/api/v1/appointments/{id:guid}", (Guid id, AppointmentWriteRequest req, SyntheticStore store, HttpContext ctx) =>
{
    var user = GetSessionUser(ctx, store);
    if (user is null) return Results.Unauthorized();
    if (user.Role is not ("reception" or "admin")) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var receipt = store.PutAppointment(id, req, user);
    if (ShouldDropResponse(ctx)) { ctx.Abort(); return Results.Empty; }
    return receipt.State is "conflict" or "operation_id_payload_mismatch" ? Results.Conflict(receipt) : Results.Ok(receipt);
});

app.MapPut("/api/v1/clinical/notes/{id:guid}", (Guid id, ClinicalNoteWriteRequest req, SyntheticStore store, HttpContext ctx) =>
{
    var user = GetSessionUser(ctx, store);
    if (user is null) return Results.Unauthorized();
    if (user.Role != "dentist") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var receipt = store.PutClinicalNote(id, req, user);
    if (ShouldDropResponse(ctx)) { ctx.Abort(); return Results.Empty; }
    return receipt.State == "operation_id_payload_mismatch" ? Results.Conflict(receipt) : Results.Ok(receipt);
});

app.MapPut("/api/v1/billing/payments/{id:guid}", (Guid id, PaymentWriteRequest req, SyntheticStore store, HttpContext ctx) =>
{
    var user = GetSessionUser(ctx, store);
    if (user is null) return Results.Unauthorized();
    if (user.Role != "reception") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var receipt = store.PutPayment(id, req, user);
    if (ShouldDropResponse(ctx)) { ctx.Abort(); return Results.Empty; }
    return receipt.State == "operation_id_payload_mismatch" ? Results.Conflict(receipt) : Results.Ok(receipt);
});

app.MapPost("/api/v1/recovery-key", (RecoveryKeyRegistration reg, SyntheticStore store, HttpContext ctx) =>
{
    var user = GetSessionUser(ctx, store);
    if (user is null) return Results.Unauthorized();
    if (!user.AllowedParts.Contains(reg.Part)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    store.RegisterRecoveryKey(reg.DeviceId, reg.Part, reg.WrappedKeyBase64);
    return Results.Ok(new { registered = true });
});

app.MapGet("/api/v1/recovery-key/{deviceId}/{part}", (string deviceId, string part, SyntheticStore store, HttpContext ctx) =>
{
    var user = GetSessionUser(ctx, store);
    if (user is null) return Results.Unauthorized();
    if (!user.AllowedParts.Contains(part)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (store.IsDeviceBlocked(deviceId)) return Results.StatusCode(403);
    var key = store.GetRecoveryKey(deviceId, part);
    return key is null ? Results.NotFound() : Results.Ok(new { wrappedKeyBase64 = key });
});

app.MapPost("/api/v1/admin/block-device/{deviceId}", (string deviceId, SyntheticStore store) =>
{
    store.BlockDevice(deviceId);
    return Results.Ok(new { blocked = deviceId });
});

app.MapGet("/api/v1/proof/stats", (SyntheticStore store) => Results.Ok(store.GetStats()));

app.Run();

static StaffUser? GetSessionUser(HttpContext ctx, SyntheticStore store)
{
    var username = ctx.Request.Cookies["p00_session"];
    return string.IsNullOrEmpty(username) ? null : store.FindUser(username);
}

static bool ShouldDropResponse(HttpContext ctx) =>
    ctx.Request.Headers["X-Fault-Drop-Response"].ToString() == "true";

static string BuildServiceWorkerJs(string version) => $$"""
const CACHE_NAME = 'p00-proof-cache-v{{version}}';
const ASSETS = ['/', '/index.html', '/crypto-store.js', '/app.js', '/manifest.json'];
self.addEventListener('install', e => {
  e.waitUntil(caches.open(CACHE_NAME).then(c => c.addAll(ASSETS)).then(() => self.skipWaiting()));
});
self.addEventListener('activate', e => {
  e.waitUntil(
    caches.keys().then(keys => Promise.all(keys.filter(k => k !== CACHE_NAME).map(k => caches.delete(k))))
      .then(() => self.clients.claim())
  );
});
self.addEventListener('fetch', e => {
  if (e.request.method !== 'GET' || e.request.url.includes('/api/')) return;
  e.respondWith(caches.match(e.request).then(r => r || fetch(e.request)));
});
""";

public sealed record LoginRequest(string Username, string Password);
