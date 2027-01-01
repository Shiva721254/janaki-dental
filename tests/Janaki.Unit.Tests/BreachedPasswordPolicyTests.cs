using System.Reflection;
using System.Runtime.ExceptionServices;
using Janaki.Contracts;
using Janaki.Modules.Access;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class BreachedPasswordPolicyTests
{
    [Theory]
    [InlineData("password1234!")]
    [InlineData("Qwerty123456!")]
    [InlineData("Welcome12345!")]
    [InlineData("Admin1234567!")]
    [InlineData("Kathmandu123!")]
    [InlineData("DentalClinic1!")]
    [InlineData("P@ssw0rd1234")]
    [InlineData("Nepal@123456")]
    public async Task BootstrapRejectsCuratedBreachedPasswords(string breachedPassword)
    {
        using var ctx = new AccessTestContext();
        var req = new BootstrapOwnerRequest(AccessTestContext.BootstrapToken, "owner.sec", "Owner", breachedPassword, "desk-01", "Desk", false);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.BootstrapInitialOwnerAsync(req, AccessTestContext.BootstrapToken, CancellationToken.None));
        Assert.Equal("password", ex.ParamName);
        Assert.StartsWith("password_breached_or_weak", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("JanakiDental99!")]
    [InlineData("My-Janaki_Dental#2026")]
    [InlineData("99janakidentalAB")]
    public async Task BootstrapRejectsClinicBrandPasswords(string brandPassword)
    {
        using var ctx = new AccessTestContext();
        var req = new BootstrapOwnerRequest(AccessTestContext.BootstrapToken, "owner.brand", "Owner", brandPassword, "desk-01", "Desk", false);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            ctx.Accounts.BootstrapInitialOwnerAsync(req, AccessTestContext.BootstrapToken, CancellationToken.None));
        Assert.Equal("password", ex.ParamName);
        Assert.StartsWith("password_breached_or_weak", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dr.karki", "DrKarki#2026!")]
    [InlineData("reception01", "MyReception01#9")]
    [InlineData("sita.sharma", "99SitaSharma#")]
    public void ValidatorRejectsPasswordsContainingUsername(string username, string password)
    {
        var ex = Assert.Throws<ArgumentException>(() => InvokeValidate(password, username));
        Assert.Equal("password", ex.ParamName);
        Assert.StartsWith("password_breached_or_weak", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidatorAllowsPasswordWhenUsernameIsShorterThanFourCharacters()
    {
        var result = InvokeValidate("AbcCedar#8421", "abc");
        Assert.Null(result);
    }

    [Theory]
    [InlineData("MolarCrown#River74")]
    [InlineData("CedarValley!8821")]
    [InlineData("HimalayanMint#904")]
    public async Task BootstrapAcceptsStrongPassphrases(string strongPassphrase)
    {
        using var ctx = new AccessTestContext();
        var req = new BootstrapOwnerRequest(AccessTestContext.BootstrapToken, "owner.strong", "Owner", strongPassphrase, "desk-01", "Desk", false);
        var completed = await ctx.Accounts.BootstrapInitialOwnerAsync(req, AccessTestContext.BootstrapToken, CancellationToken.None);
        Assert.Equal("owner.strong", completed.Owner.Username);
    }

    private static string? InvokeValidate(string password, string? username)
    {
        var type = typeof(AccessModuleExtensions).Assembly.GetType("Janaki.Modules.Access.PasswordPolicyValidator", throwOnError: true)!;
        var method = type.GetMethod("Validate", [typeof(string), typeof(string)])!;
        try
        {
            return (string?)method.Invoke(null, [password, username]);
        }
        catch (TargetInvocationException ex)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
            throw;
        }
    }
}
