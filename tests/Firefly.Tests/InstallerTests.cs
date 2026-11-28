using Firefly.Models;
using Firefly.Services;

namespace Firefly.Tests;

public class InstallerTests : IDisposable
{
    private readonly TempDir _tmp = new();
    private readonly FakeHttpHandler _http = new();
    private readonly string _managed;

    public InstallerTests() => _managed = TestUtil.FakeGame(_tmp.Path);

    public void Dispose() => _tmp.Dispose();

    private ModInstaller NewInstaller() => new(new HttpClient(_http), _managed, Platform.Windows);

    private ModManifest Mod(string name, string version, byte[] payload, string file, params string[] deps)
    {
        var url = $"https://example.test/{name}/{file}";
        _http.Files[url] = payload;
        return new ModManifest
        {
            Name = name,
            Version = Version.Parse(version),
            Link = new ModLink(url, TestUtil.Sha(payload)),
            Dependencies = deps,
        };
    }

    private ApiManifest Api()
    {
        var zip = TestUtil.Zip(("Assembly-CSharp.dll", "modded"), ("MMHOOK_Assembly-CSharp.dll", "hooks"));
        _http.Files["https://example.test/api.zip"] = zip;
        return new ApiManifest
        {
            Version = 77,
            Links = new Dictionary<Platform, ModLink> { [Platform.Windows] = new("https://example.test/api.zip", TestUtil.Sha(zip)) },
        };
    }

    private string Asm => Path.Combine(_managed, "Assembly-CSharp.dll");

    [Fact]
    public async Task Installs_api_with_vanilla_backup_and_toggles()
    {
        var inst = NewInstaller();
        Assert.Equal(ApiStatus.NotInstalled, inst.ApiStatus);

        await inst.InstallApiAsync(Api());
        Assert.Equal(ApiStatus.Enabled, inst.ApiStatus);
        Assert.Equal("modded", File.ReadAllText(Asm));
        Assert.Equal("vanilla", File.ReadAllText(Asm + ".v"));
        Assert.True(inst.CanToggleApi);

        inst.ToggleApi();
        Assert.Equal(ApiStatus.Disabled, inst.ApiStatus);
        Assert.Equal("vanilla", File.ReadAllText(Asm));

        inst.ToggleApi();
        Assert.Equal(ApiStatus.Enabled, inst.ApiStatus);
        Assert.Equal("modded", File.ReadAllText(Asm));

        // Reinstalling while disabled must not overwrite the vanilla backup with modded files.
        inst.ToggleApi();
        await inst.InstallApiAsync(Api());
        Assert.Equal("vanilla", File.ReadAllText(Asm + ".v"));
        Assert.Equal("modded", File.ReadAllText(Asm));
    }

    [Fact]
    public async Task Installs_dependencies_first_and_tracks_state()
    {
        var lib = Mod("Satchel", "1.0.0.0", "satchel-dll"u8.ToArray(), "Satchel.dll");
        var core = Mod("Core", "2.0.0.0", TestUtil.Zip(("Core.dll", "x"), ("assets/a.txt", "y")), "Core.zip", "Satchel");
        var lookup = new[] { lib, core }.ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);

        var inst = NewInstaller();
        var report = await inst.InstallAsync(core, lookup);

        Assert.Equal(["Satchel", "Core"], report.Installed);
        Assert.True(File.Exists(Path.Combine(inst.ModsDir, "Satchel", "Satchel.dll")));
        Assert.True(File.Exists(Path.Combine(inst.ModsDir, "Core", "Core.dll")));
        Assert.True(File.Exists(Path.Combine(inst.ModsDir, "Core", "assets", "a.txt")));
        Assert.Equal("2.0.0.0", inst.State.Mods["core"].Version);

        // State survives a restart.
        var again = NewInstaller();
        Assert.True(again.IsInstalled("Satchel"));
        Assert.Equal(["Core"], again.InstalledDependents("Satchel", lookup));
    }

    [Fact]
    public async Task Reports_missing_dependencies()
    {
        var mod = Mod("Lonely", "1.0", "a"u8.ToArray(), "Lonely.dll", "DoesNotExist");
        var report = await NewInstaller().InstallAsync(mod, new Dictionary<string, ModManifest> { ["Lonely"] = mod });
        Assert.Equal(["DoesNotExist"], report.MissingDependencies);
    }

    [Fact]
    public async Task Rejects_hash_mismatch_without_touching_existing_install()
    {
        var good = Mod("M", "1.0", "good"u8.ToArray(), "M.dll");
        var inst = NewInstaller();
        await inst.InstallSingleAsync(good);

        var bad = new ModManifest { Name = "M", Version = new Version(2, 0), Link = new ModLink(good.Link!.Url, new string('0', 64)) };
        await Assert.ThrowsAsync<HashMismatchException>(() => inst.InstallSingleAsync(bad));

        Assert.Equal("good", File.ReadAllText(Path.Combine(inst.ModsDir, "M", "M.dll")));
        Assert.Equal("1.0", inst.State.Mods["M"].Version);
    }

    [Fact]
    public async Task Updating_keeps_user_files_like_skins_but_drops_old_code()
    {
        var v1 = Mod("Custom Knight", "1.0", TestUtil.Zip(("CustomKnight.dll", "v1"), ("Old.dll", "stale"), ("Skins/Default/Knight.png", "default-v1")), "CustomKnight.zip");
        var inst = NewInstaller();
        await inst.InstallSingleAsync(v1);

        var dir = Path.Combine(inst.ModsDir, "Custom Knight");
        Directory.CreateDirectory(Path.Combine(dir, "Skins", "MySkin"));
        File.WriteAllText(Path.Combine(dir, "Skins", "MySkin", "Knight.png"), "mine");
        Assert.True(inst.HasUserFiles("Custom Knight"));

        var v2 = Mod("Custom Knight", "2.0", TestUtil.Zip(("CustomKnight.dll", "v2"), ("Skins/Default/Knight.png", "default-v2")), "CustomKnight2.zip");
        await inst.InstallSingleAsync(v2);

        Assert.Equal("v2", File.ReadAllText(Path.Combine(dir, "CustomKnight.dll")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(dir, "Skins", "MySkin", "Knight.png")));
        Assert.Equal("default-v2", File.ReadAllText(Path.Combine(dir, "Skins", "Default", "Knight.png")));
        Assert.False(File.Exists(Path.Combine(dir, "Old.dll")));
    }

    [Fact]
    public void Installs_api_from_a_local_zip()
    {
        var zip = Path.Combine(_tmp.Path, "api-test.zip");
        File.WriteAllBytes(zip, TestUtil.Zip(("Assembly-CSharp.dll", "test-build"), ("MMHOOK_Assembly-CSharp.dll", "x")));

        var inst = NewInstaller();
        inst.InstallApiFromFile(zip);

        Assert.Equal(ApiStatus.Enabled, inst.ApiStatus);
        Assert.True(inst.State.ApiCustom);
        Assert.Equal("vanilla", File.ReadAllText(Asm + ".v"));
        Assert.False(inst.ApiOutdated(Api())); // a custom build isn't "outdated" by the official list
    }

    [Fact]
    public async Task Enables_disables_and_uninstalls()
    {
        var mod = Mod("Toggle", "1.0", "x"u8.ToArray(), "Toggle.dll");
        var inst = NewInstaller();
        await inst.InstallSingleAsync(mod);

        inst.SetEnabled("Toggle", false);
        Assert.False(Directory.Exists(Path.Combine(inst.ModsDir, "Toggle")));
        Assert.True(File.Exists(Path.Combine(inst.DisabledDir, "Toggle", "Toggle.dll")));
        Assert.False(inst.IsEnabled("Toggle"));

        inst.SetEnabled("Toggle", true);
        Assert.True(File.Exists(Path.Combine(inst.ModsDir, "Toggle", "Toggle.dll")));

        inst.Uninstall("Toggle");
        Assert.False(inst.IsInstalled("Toggle"));
        Assert.False(Directory.Exists(Path.Combine(inst.ModsDir, "Toggle")));
    }

    [Fact]
    public void Picks_up_mods_installed_by_other_managers()
    {
        Directory.CreateDirectory(Path.Combine(_managed, "Mods", "HandMade"));
        Directory.CreateDirectory(Path.Combine(_managed, "Mods", "Disabled", "Sleepy"));

        var inst = NewInstaller();

        Assert.True(inst.IsEnabled("HandMade"));
        Assert.True(inst.IsInstalled("Sleepy"));
        Assert.False(inst.IsEnabled("Sleepy"));
        Assert.Equal("?", inst.State.Mods["HandMade"].Version);
    }

    [Fact]
    public void Installs_local_dll()
    {
        var file = Path.Combine(_tmp.Path, "MyLocalMod.dll");
        File.WriteAllText(file, "local");

        var inst = NewInstaller();
        var name = inst.InstallLocalFile(file);

        Assert.Equal("MyLocalMod", name);
        Assert.True(File.Exists(Path.Combine(inst.ModsDir, "MyLocalMod", "MyLocalMod.dll")));
        Assert.Equal("local", inst.State.Mods[name].Version);
    }

    [Fact]
    public void Refuses_zip_slip()
    {
        var zipPath = Path.Combine(_tmp.Path, "evil.zip");
        File.WriteAllBytes(zipPath, TestUtil.Zip(("../../evil.txt", "boom")));
        var dest = Path.Combine(_tmp.Path, "out");
        Directory.CreateDirectory(dest);

        Assert.Throws<InvalidDataException>(() => ModInstaller.ExtractZip(zipPath, dest));
        Assert.False(File.Exists(Path.Combine(_tmp.Path, "evil.txt")));
    }

    [Fact]
    public void Resolves_install_order_without_looping_on_cycles()
    {
        var a = new ModManifest { Name = "A", Dependencies = ["B"] };
        var b = new ModManifest { Name = "B", Dependencies = ["C", "A"] };
        var c = new ModManifest { Name = "C" };
        var lookup = new[] { a, b, c }.ToDictionary(m => m.Name);

        var order = ModInstaller.ResolveInstallOrder(a, lookup).Select(m => m.Name).ToList();
        Assert.Equal(["C", "B", "A"], order);
    }
}
