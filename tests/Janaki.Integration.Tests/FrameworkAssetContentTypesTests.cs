using Janaki.Clinic.Api;
using Microsoft.AspNetCore.StaticFiles;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class FrameworkAssetContentTypesTests
{
    [Theory]
    [InlineData("/_framework/icudt_CJK.tjcz0u77k5.dat")]
    [InlineData("/_framework/icudt_EFIGS.tptq2av103.dat")]
    [InlineData("/_framework/icudt_no_CJK.lfu7j35m59.dat")]
    public void RecognizesOnlyPublishedIcuRuntimeFamilies(string path)
    {
        var provider = new FrameworkAssetContentTypes();
        Assert.True(provider.TryGetContentType(path, out var type));
        Assert.Equal("application/octet-stream", type);
    }

    [Theory]
    [InlineData("/other/icudt_EFIGS.tptq2av103.dat")]
    [InlineData("/_framework/nested/icudt_EFIGS.tptq2av103.dat")]
    [InlineData("/_framework/private.dat")]
    [InlineData("/_framework/icudt_EFIGS.dat")]
    [InlineData("/_framework/icudt_other.tptq2av103.dat")]
    [InlineData("/_framework/icudt_EFIGS.tptq2av103.dat.bak")]
    [InlineData("/_framework/icudt_EFIGS.invalid.dat")]
    [InlineData("/_framework/blazor.webassembly.js")]
    [InlineData("/images/brand/website-header.svg")]
    public void EveryOtherPathRetainsDefaultContentTypeBehavior(string path)
    {
        var provider = new FrameworkAssetContentTypes();
        var defaults = new FileExtensionContentTypeProvider();
        Assert.Equal(defaults.TryGetContentType(path, out var expected),
            provider.TryGetContentType(path, out var actual));
        Assert.Equal(expected, actual);
    }
}
