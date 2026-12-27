using Janaki.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Infrastructure.Security;

public static class DevelopmentReceiptSigningExtensions
{
    public static IServiceCollection AddDevelopmentReceiptSigning(this IServiceCollection services, IConfiguration configuration, string environmentName)
    {
        var section = configuration.GetSection("Janaki:DevelopmentReceiptSigning");
        if (!section.Exists()) return services;
        if (environmentName is not ("Development" or "Testing"))
            throw new InvalidOperationException("Development receipt signing is forbidden outside Development/Testing.");
        if (!string.Equals(section["Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Development receipt signing requires explicit enablement.");
        var paths = ReadPaths(section);
        services.AddScoped<ISyncReceiptKeyProvider>(sp => new DevelopmentReceiptKeyProvider(paths, sp.GetRequiredService<IClinicClock>()));
        return services;
    }

    private static DevelopmentReceiptKeyPaths ReadPaths(IConfiguration section)
    {
        var paths = new DevelopmentReceiptKeyPaths(section["ManifestPath"] ?? "", section["EncryptedKeyPath"] ?? "", section["PasswordFilePath"] ?? "");
        if (!Path.IsPathFullyQualified(paths.ManifestPath) || !Path.IsPathFullyQualified(paths.EncryptedKeyPath) || !Path.IsPathFullyQualified(paths.PasswordFilePath))
            throw new InvalidOperationException("Development receipt signing requires absolute external file paths.");
        return paths;
    }
}

internal sealed record DevelopmentReceiptKeyPaths(string ManifestPath, string EncryptedKeyPath, string PasswordFilePath)
{
    public override string ToString() => "DevelopmentReceiptKeyPaths { [REDACTED] }";
}
