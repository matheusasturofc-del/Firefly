using Firefly.Models;
using Firefly.Services;

namespace Firefly.Tests;

public class ParserTests
{
    [Fact]
    public void Parses_real_modlinks_snapshot()
    {
        var mods = ModLinksParser.ParseModLinks(File.ReadAllText(TestUtil.DataFile("ModLinks.xml")));

        Assert.True(mods.Count > 500);
        Assert.All(mods, m => Assert.False(string.IsNullOrWhiteSpace(m.Name)));
        Assert.All(mods, m => Assert.NotNull(m.GetLink(Platform.Windows)));

        var gmic = mods.Single(m => m.Name == "core.GMIC");
        Assert.Equal("core.G'MIC", gmic.DisplayName);
        Assert.Equal(new Version(0, 1, 0, 0), gmic.Version);
        Assert.Contains("Satchel", gmic.Dependencies);
        Assert.Contains("Cosmetic", gmic.Tags);
        Assert.Equal("https://github.com/Pikatyu8/core.G-MIC", gmic.Repository);
        Assert.Equal(64, gmic.Link!.Sha256.Length);
    }

    [Fact]
    public void Parses_platform_specific_links()
    {
        var mods = ModLinksParser.ParseModLinks(File.ReadAllText(TestUtil.DataFile("ModLinks.xml")));
        var platformMods = mods.Where(m => m.PlatformLinks.Count == 3).ToList();

        Assert.NotEmpty(platformMods);
        var m = platformMods[0];
        Assert.NotEqual(m.GetLink(Platform.Windows)!.Url, m.GetLink(Platform.Linux)!.Url);
    }

    [Fact]
    public void Parses_api_links()
    {
        var api = ModLinksParser.ParseApiLinks(File.ReadAllText(TestUtil.DataFile("ApiLinks.xml")));

        Assert.True(api.Version >= 77);
        Assert.Equal(3, api.Links.Count);
        Assert.Contains("Assembly-CSharp.dll", api.Files);
    }

    [Theory]
    [InlineData("1.2.3.4", 1, 2, 3, 4)]
    [InlineData("v1.0", 1, 0, -1, -1)]
    [InlineData("garbage", 0, 0, -1, -1)]
    public void Parses_versions_leniently(string text, int a, int b, int c, int d)
    {
        var v = ModLinksParser.ParseVersion(text);
        Assert.Equal((a, b, c, d), (v.Major, v.Minor, v.Build, v.Revision));
    }
}
