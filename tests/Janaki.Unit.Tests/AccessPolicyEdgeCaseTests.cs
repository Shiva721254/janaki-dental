using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class AccessPolicyEdgeCaseTests
{
    [Theory]
    [InlineData("short")]
    [InlineData("Password12345!")]
    [InlineData("alllowercase12")]
    [InlineData("ALLUPPERCASE12")]
    [InlineData("NoDigitsHereAA")]
    public async Task BootstrapRejectsWeakOrBreachedPasswords(string weakPassword)
    {
        var ctx = new AccessTestContext();
        var req = new BootstrapOwnerRequest(AccessTestContext.BootstrapToken, "owner.weak", "Owner", weakPassword, "desk-01", "Desk", false);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.BootstrapInitialOwnerAsync(req, AccessTestContext.BootstrapToken, CancellationToken.None));
        Assert.Equal("password", ex.ParamName);
    }

    [Fact]
    public void ProvisionalPermissionMatrixDeniesUnknownAndEnforcesRoleIsolation()
    {
        var matrix = new AccessTestContext().Authorization;
        Assert.False(matrix.HasPermission([ClinicRole.Owner], "unknown.permission"));
        Assert.False(matrix.HasPermission([], ClinicPermissions.AppointmentsRead));
        Assert.False(matrix.HasPermission([ClinicRole.Receptionist], ClinicPermissions.ClinicalRead));
        Assert.False(matrix.HasPermission([ClinicRole.Owner], ClinicPermissions.ClinicalWrite));
        Assert.True(matrix.HasPermission([ClinicRole.Dentist], ClinicPermissions.ClinicalWrite));
        Assert.False(matrix.HasPermission([ClinicRole.DentalAssistant], ClinicPermissions.ClinicalWrite));
    }

    [Fact]
    public void TotpProviderAcceptsAdjacentStepsAndRejectsOutsideWindow()
    {
        var totp = new AccessTestContext().Totp;
        var secret = totp.GenerateSecretBase32();
        var now = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        Assert.True(totp.TryValidateCode(secret, totp.GenerateCode(secret, now.AddSeconds(-30)), now, out _));
        Assert.True(totp.TryValidateCode(secret, totp.GenerateCode(secret, now.AddSeconds(30)), now, out _));
        Assert.False(totp.TryValidateCode(secret, totp.GenerateCode(secret, now.AddSeconds(-60)), now, out _));
        Assert.False(totp.TryValidateCode(secret, totp.GenerateCode(secret, now.AddSeconds(60)), now, out _));
        Assert.False(totp.TryValidateCode(secret, "12345", now, out _));
        Assert.Contains("algorithm=SHA256", totp.BuildOtpAuthUri("Janaki Dental", "synth.rec", secret), StringComparison.Ordinal);
    }

    [Fact]
    public void TotpProviderGeneratesDistinctSecretsWithValidLength()
    {
        var totp = new AccessTestContext().Totp;
        var s1 = totp.GenerateSecretBase32();
        var s2 = totp.GenerateSecretBase32();
        Assert.Equal(32, s1.Length);
        Assert.NotEqual(s1, s2);
    }
}
