using Firefly.Models;
using Firefly.Services;

namespace Firefly.Tests;

/// <summary>Real downloads from the community ModLinks. Opt-in: set FIREFLY_NETWORK_TESTS=1.</summary>
public class NetworkTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("FIREFLY_NETWORK_TESTS") == "1";

    [Fact]
    public async Task Downloads_list_installs_api_and_mod_with_dependencies()
    {
        if (!Enabled) return;

        using var tmp = new TempDir();
        AppPaths.ConfigDir = Path.Combine(tmp.Path, "config");
        var http = App.CreateHttpClient();

        var result = await new ModLinksService(http).FetchAsync(new Settings());
        Assert.False(result.FromCache);
        Assert.True(result.Mods.Count > 500);

        var managed = TestUtil.FakeGame(tmp.Path);
        var inst = new ModInstaller(http, managed);
        await inst.InstallApiAsync(result.Api);
        Assert.Equal(ApiStatus.Enabled, inst.ApiStatus);
        Assert.True(File.Exists(Path.Combine(managed, "MMHOOK_Assembly-CSharp.dll")));

        var lookup = result.Mods.ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);
        var report = await inst.InstallAsync(lookup["Benchwarp"], lookup);
        Assert.Contains("Benchwarp", report.Installed);
        Assert.Empty(report.MissingDependencies);
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(inst.ModsDir, "Benchwarp"), "*.dll", SearchOption.AllDirectories));
    }
}
