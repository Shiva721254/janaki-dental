using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;

namespace Janaki.Clinic.Api;

public sealed partial class FrameworkAssetContentTypes : IContentTypeProvider
{
    private readonly FileExtensionContentTypeProvider defaults = new();

    public bool TryGetContentType(string subpath, [NotNullWhen(true)] out string? contentType)
    {
        if (PublishedIcuAsset().IsMatch(subpath))
        {
            contentType = "application/octet-stream";
            return true;
        }

        return defaults.TryGetContentType(subpath, out contentType);
    }

    [GeneratedRegex(@"\A/_framework/icudt_(?:CJK|EFIGS|no_CJK)\.[a-z0-9]{10}\.dat\z", RegexOptions.CultureInvariant)]
    private static partial Regex PublishedIcuAsset();
}
