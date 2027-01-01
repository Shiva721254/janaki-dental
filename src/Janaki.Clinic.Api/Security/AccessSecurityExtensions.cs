using Janaki.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Janaki.Clinic.Api.Security;

public static class AccessSecurityExtensions
{
    private static readonly string[] AllPermissions =
    [
        ClinicPermissions.AppointmentsRead,
        ClinicPermissions.AppointmentsWrite,
        ClinicPermissions.ClinicalRead,
        ClinicPermissions.ClinicalWrite,
        ClinicPermissions.BillingPaymentWrite,
        ClinicPermissions.BillingDiscountOrReversal,
        ClinicPermissions.AccessAccountsManage,
        ClinicPermissions.AccessActivityRead,
        ClinicPermissions.ExportFull,
        ClinicPermissions.CatalogueRead,
        ClinicPermissions.CatalogueWrite
    ];

    public static IServiceCollection AddAccessSecurity(this IServiceCollection services)
    {
        services.AddSingleton<RememberedDeviceCookie>();
        services.AddAuthentication(JanakiSessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, JanakiSessionAuthenticationHandler>(
                JanakiSessionAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorization(ConfigurePolicies);
        services.AddAntiforgery(ConfigureAntiforgery);
        return services;
    }

    private static void ConfigurePolicies(AuthorizationOptions options)
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
        foreach (var permission in AllPermissions)
        {
            options.AddPolicy(permission, p => p.RequireClaim("permission", permission));
        }
    }

    private static void ConfigureAntiforgery(Microsoft.AspNetCore.Antiforgery.AntiforgeryOptions options)
    {
        options.HeaderName = "X-CSRF-TOKEN";
        options.Cookie.Name = "janaki_csrf";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    }
}
