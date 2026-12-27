using System.Text.Json;
using Janaki.Contracts;
using Janaki.Fixtures;
using Janaki.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class DevelopmentReceiptSigningTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task PersistentDevelopmentKeyPreservesIdentityAcrossProviderRestarts()
    {
        using var files = new SyntheticReceiptKeyFiles(Now);
        var first = await SignAndReadKeysAsync(files);
        var second = await SignAndReadKeysAsync(files);
        Assert.Equal(first.Keys, second.Keys);
        Assert.Equal(2, second.Keys.Length);
        Assert.True(SyntheticReceiptKeyFiles.VerifyReceipt(second.Keys.Single(k => k.KeyId == "active"), first.Receipt));
        Assert.True(SyntheticReceiptKeyFiles.VerifyReceipt(first.Keys.Single(k => k.KeyId == "active"), second.Receipt));
        Assert.DoesNotContain("private", JsonSerializer.Serialize(second.Keys), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(SignedSyncReceipt Receipt, SyncReceiptVerificationKey[] Keys)> SignAndReadKeysAsync(SyntheticReceiptKeyFiles files)
    {
        using var provider = BuildProvider(files);
        using var scope = provider.CreateScope();
        var signer = scope.ServiceProvider.GetRequiredService<ISyncReceiptSigner>();
        var receipt = await signer.SignAsync(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "synthetic-device", SyncReceiptOutcome.Accepted, 1, Now), CancellationToken.None);
        return (receipt, (await signer.GetVerificationKeysAsync(CancellationToken.None)).ToArray());
    }

    [Theory]
    [InlineData("wrong-password")]
    [InlineData("wrong-key")]
    [InlineData("duplicate-id")]
    [InlineData("missing-active")]
    [InlineData("expired-active")]
    [InlineData("private-jwk")]
    [InlineData("missing-file")]
    public async Task InvalidDevelopmentKeyConfigurationFailsClosedWithoutPublishingKeys(string fault)
    {
        using var files = new SyntheticReceiptKeyFiles(Now);
        files.ApplyFault(fault);
        using var provider = BuildProvider(files);
        using var scope = provider.CreateScope();
        var signer = scope.ServiceProvider.GetRequiredService<ISyncReceiptSigner>();
        await Assert.ThrowsAsync<SyncReceiptProviderUnavailableException>(() => signer.GetVerificationKeysAsync(CancellationToken.None));
        var keyProvider = scope.ServiceProvider.GetRequiredService<ISyncReceiptKeyProvider>();
        await Assert.ThrowsAsync<SyncReceiptProviderUnavailableException>(() => keyProvider.GetActiveAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void DevelopmentReceiptSigningIsForbiddenOutsideDevelopmentOrTesting(string environment)
    {
        using var files = new SyntheticReceiptKeyFiles(Now);
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddDevelopmentReceiptSigning(new ConfigurationBuilder().AddInMemoryCollection(files.Settings()).Build(), environment));
    }

    [Fact]
    public void DevelopmentKeyRegistrationRequiresExplicitOptInAndAbsoluteExternalPaths()
    {
        using var files = new SyntheticReceiptKeyFiles(Now);
        var config = new ConfigurationBuilder().AddInMemoryCollection(files.Settings()).Build();
        config["Janaki:DevelopmentReceiptSigning:Enabled"] = "false";
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddDevelopmentReceiptSigning(config, "Development"));
        config["Janaki:DevelopmentReceiptSigning:Enabled"] = "true";
        config["Janaki:DevelopmentReceiptSigning:EncryptedKeyPath"] = "relative.pem";
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddDevelopmentReceiptSigning(config, "Development"));
    }

    [Fact]
    public void MissingConfigurationDoesNotRegisterDevelopmentProvider()
    {
        var services = new ServiceCollection();
        services.AddDevelopmentReceiptSigning(new ConfigurationBuilder().Build(), "Production");
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(ISyncReceiptKeyProvider));
    }

    private static ServiceProvider BuildProvider(SyntheticReceiptKeyFiles files)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IClinicClock, FixedClock>();
        services.AddScoped<ISyncReceiptSigner, SyncReceiptSigner>();
        services.AddDevelopmentReceiptSigning(new ConfigurationBuilder().AddInMemoryCollection(files.Settings()).Build(), "Testing");
        return services.BuildServiceProvider();
    }

    private sealed class FixedClock : IClinicClock
    {
        public DateTimeOffset UtcNow => Now;
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }
}
