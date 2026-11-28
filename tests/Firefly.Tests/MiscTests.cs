using Firefly.Models;
using Firefly.Services;

namespace Firefly.Tests;

public class MiscTests
{
    [Theory]
    [InlineData("firefly://download/Satchel", new[] { "Satchel" })]
    [InlineData("firefly://download/Randomizer%204/ItemChanger", new[] { "Randomizer 4", "ItemChanger" })]
    [InlineData("firefly://QoL/", new[] { "QoL" })]
    [InlineData("scarab://download/Satchel", new[] { "Satchel" })]
    [InlineData("https://example.com", new string[0])]
    public void Parses_one_click_links(string link, string[] expected) =>
        Assert.Equal(expected, UrlSchemeService.ParseDownloadLink(link));

    [Fact]
    public void Resolves_managed_folder_from_any_picked_folder()
    {
        using var tmp = new TempDir();
        var managed = TestUtil.FakeGame(tmp.Path);

        Assert.Equal(managed, GamePathFinder.ResolveManaged(tmp.Path));
        Assert.Equal(managed, GamePathFinder.ResolveManaged(Path.Combine(tmp.Path, "hollow_knight_Data")));
        Assert.Equal(managed, GamePathFinder.ResolveManaged(managed));
        Assert.Null(GamePathFinder.ResolveManaged(Path.GetTempPath()));
        Assert.Equal(Path.GetFullPath(tmp.Path), GamePathFinder.GameRoot(managed));
    }

    [Fact]
    public void Parses_steam_library_folders()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "C:\\Program Files (x86)\\Steam" }
                "1" { "path" "D:\\SteamLibrary" }
            }
            """;
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], GamePathFinder.ParseLibraryFolders(vdf));
    }

    [Fact]
    public void Profile_includes_transitive_dependencies()
    {
        var lookup = new Dictionary<string, ModManifest>(StringComparer.OrdinalIgnoreCase)
        {
            ["Rando"] = new() { Name = "Rando", Dependencies = ["ItemChanger"] },
            ["ItemChanger"] = new() { Name = "ItemChanger", Dependencies = ["MenuChanger"] },
            ["MenuChanger"] = new() { Name = "MenuChanger" },
        };
        var set = ProfileService.WithDependencies(new Profile { Name = "p", Mods = ["Rando"] }, lookup);
        Assert.Equal(3, set.Count);
        Assert.Contains("MenuChanger", set);
    }

    [Fact]
    public void Safe_names_strip_path_characters()
    {
        Assert.Equal("a_b_c", ModInstaller.SafeName("a/b\\c"));
        Assert.Equal("_", ModInstaller.SafeName("..."));
    }
}
