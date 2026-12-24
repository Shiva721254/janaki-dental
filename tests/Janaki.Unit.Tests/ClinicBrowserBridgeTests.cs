using System.Text.Json;
using Janaki.Clinic.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicBrowserBridgeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 20, 1, 0, TimeSpan.Zero);

    [Fact]
    public async Task BrowserRegistrationResolvesTheSameWebCryptoAndLockAdapter()
    {
        var services = new ServiceCollection();
        services.AddScoped<IJSRuntime>(_ => new RecordingRuntime());
        services.AddClinicUiBrowserServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var receiptVerifier = scope.ServiceProvider.GetRequiredService<ISyncReceiptVerifier>();
        Assert.IsType<JsOfflineSecurityBridge>(receiptVerifier);
        Assert.Same(receiptVerifier, scope.ServiceProvider.GetRequiredService<IClinicUiOfflineLock>());
    }

    [Fact]
    public async Task BrowserBridgeSendsExactWireKeyShapeAndPreservesDecimalVersion()
    {
        var runtime = new RecordingRuntime();
        await using var bridge = new JsOfflineSecurityBridge(runtime);
        var operation = CreateOperation();
        var result = await bridge.VerifyAsync(new("synthetic-payload", "synthetic-signature"), [CreatePublicKey()], operation, Now, CancellationToken.None);
        Assert.True(result.IsValid);
        Assert.Equal("9223372036854775807", result.ServerRowVersion);
        Assert.Equal("verifyBrowserReceipt", runtime.Module.Identifier);
        AssertWireArguments(runtime.Module.Arguments, operation);
    }

    private static void AssertWireArguments(object?[]? arguments, SyncOperationEnvelopeInput operation)
    {
        Assert.NotNull(arguments);
        using var keys = JsonDocument.Parse(JsonSerializer.Serialize(arguments[1], Web));
        var first = keys.RootElement[0];
        Assert.Equal("fixture", first.GetProperty("key_id").GetString());
        Assert.False(first.GetProperty("public_jwk").TryGetProperty("d", out _));
        using var binding = JsonDocument.Parse(JsonSerializer.Serialize(arguments[2], Web));
        Assert.Equal(operation.DeviceId, binding.RootElement.GetProperty("deviceId").GetString());
        Assert.Equal(Now.ToUnixTimeMilliseconds(), Assert.IsType<long>(arguments[3]));
    }

    [Fact]
    public async Task BrowserBridgeFailsClosedWhenJavaScriptFailsAndDoesNotInvokeRawLockMetadata()
    {
        var runtime = new RecordingRuntime();
        await using var bridge = new JsOfflineSecurityBridge(runtime);
        Assert.True(await bridge.BroadcastCrossTabLockAsync(CancellationToken.None));
        Assert.Equal("broadcastBrowserLock", runtime.Module.Identifier);
        runtime.Module.ThrowOnInvoke = true;
        var result = await bridge.VerifyAsync(new("fixture", "fixture"), [CreatePublicKey()], CreateOperation(), Now, CancellationToken.None);
        Assert.False(result.IsValid);
        Assert.False(await bridge.BroadcastCrossTabLockAsync(CancellationToken.None));
    }

    private static SyncOperationEnvelopeInput CreateOperation() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Synthetic-Device", "patient.update", Guid.NewGuid(), 1, new { });

    private static SyncReceiptKeyViewModel CreatePublicKey() =>
        new("fixture", new("EC", "P-256", "public-x", "public-y"), Now.AddDays(-1), Now.AddDays(1));

    private sealed class RecordingRuntime : IJSRuntime
    {
        public RecordingModule Module { get; } = new();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Assert.Equal("import", identifier);
            return ValueTask.FromResult((TValue)(object)Module);
        }
    }

    private sealed class RecordingModule : IJSObjectReference
    {
        public bool ThrowOnInvoke { get; set; }
        public string? Identifier { get; private set; }
        public object?[]? Arguments { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Identifier = identifier;
            Arguments = args;
            if (ThrowOnInvoke) throw new JSException("Synthetic JS failure");
            if (identifier != "verifyBrowserReceipt") return ValueTask.FromResult(default(TValue)!);
            var result = new ReceiptVerificationResult(true, "accepted", "9223372036854775807", Guid.NewGuid(), null);
            return ValueTask.FromResult((TValue)(object)result);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
