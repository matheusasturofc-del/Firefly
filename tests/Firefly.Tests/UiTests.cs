using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Firefly.Localization;
using Firefly.Models;
using Firefly.Services;
using Firefly.ViewModels;
using Firefly.Views;

[assembly: AvaloniaTestApplication(typeof(Firefly.Tests.TestAppBuilder))]

namespace Firefly.Tests;

public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class UiTests
{
    /// <summary>Set FIREFLY_SCREENSHOTS=/some/dir to save PNGs of every page.</summary>
    private static readonly string? ShotDir = Environment.GetEnvironmentVariable("FIREFLY_SCREENSHOTS");

    private static void Shot(MainWindow window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (ShotDir is null) return;
        Directory.CreateDirectory(ShotDir);
        frame!.Save(Path.Combine(ShotDir, name + ".png"));
    }

    [AvaloniaFact]
    public void Main_window_renders_every_page_in_both_languages_and_themes()
    {
        using var tmp = new TempDir();
        AppPaths.ConfigDir = Path.Combine(tmp.Path, "config");
        Directory.CreateDirectory(AppPaths.ConfigDir);
        File.WriteAllText(AppPaths.SettingsFile, """{ "Language": "pt", "Appearance": "dark", "Accent": "soul" }""");

        // Fake game with a few installed mods (one outdated, one disabled).
        var managed = TestUtil.FakeGame(Path.Combine(tmp.Path, "Hollow Knight"));
        File.WriteAllText(Path.Combine(managed, "Assembly-CSharp.dll.v"), "vanilla");
        foreach (var dir in new[] { "Satchel", "Randomizer 4", "ItemChanger", "MenuChanger", "Disabled/Benchwarp" })
            Directory.CreateDirectory(Path.Combine(managed, "Mods", dir));
        var mods = ModLinksParser.ParseModLinks(File.ReadAllText(TestUtil.DataFile("ModLinks.xml")));
        var api = ModLinksParser.ParseApiLinks(File.ReadAllText(TestUtil.DataFile("ApiLinks.xml")));
        var state = new InstalledState { ApiVersion = api.Version };
        foreach (var n in new[] { "ItemChanger", "MenuChanger", "Benchwarp", "Randomizer 4" })
            state.Mods[n] = new InstalledMod { Version = mods.First(m => m.Name == n).Version.ToString(), Enabled = n != "Benchwarp" };
        state.Mods["Satchel"] = new InstalledMod { Version = "0.0.1.0" };
        File.WriteAllText(Path.Combine(managed, "Mods", ModInstaller.StateFileName), JsonSerializer.Serialize(state));

        var vm = App.CreateViewModel(new HttpClient(new FakeHttpHandler()));
        vm.SetGame(managed);
        vm.LoadManifests(mods, api);

        Assert.Equal(5, vm.InstalledCount);
        Assert.Equal(1, vm.UpdatesCount);
        Assert.Equal(ApiStatus.Enabled, vm.ApiStatus);
        Assert.False(vm.VersionMismatch);

        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 780 };
        vm.Dialogs = window;
        window.Show();

        vm.SelectedMod = vm.AllMods.First(m => m.Name == "Randomizer 4");
        Shot(window, "01-mods-pt");

        vm.SearchText = "boss";
        vm.SelectedCategory = vm.Categories.First(c => c.Key == "Boss");
        Shot(window, "02-search-boss");
        Assert.All(vm.VisibleMods, m => Assert.Contains("Boss", m.Tags));

        vm.SearchText = "";
        vm.SelectedCategory = vm.Categories[0];
        vm.ShowModsCommand.Execute("Installed");
        Assert.Equal(5, vm.VisibleMods.Count);
        Shot(window, "03-installed");

        vm.ShowModsCommand.Execute("Updates");
        Assert.Single(vm.VisibleMods);
        Assert.True(vm.ShowUpdateAll);

        vm.ShowProfilesCommand.Execute(null);
        vm.NewProfileName = "Randomizer";
        vm.SaveProfileCommand.Execute(null);
        Assert.Single(vm.Profiles);
        Shot(window, "04-profiles");

        vm.ShowSettingsCommand.Execute(null);
        Shot(window, "05-settings");

        vm.SelectedLanguage = vm.Languages.First(l => l.Key == "en");
        vm.SelectedAppearance = vm.Appearances.First(a => a.Key == "light");
        vm.SelectedAccent = vm.Accents.First(a => a.Key == "greenpath");
        vm.ShowModsCommand.Execute("All");
        Assert.Equal("Mods", vm.PageTitle);
        vm.SelectedMod = vm.AllMods.First(m => m.Name == "Satchel");
        Shot(window, "06-mods-en-light");

        // A newer game build than the API supports shows a warning.
        vm.GameVersion = "1.5.12459.0";
        Assert.True(vm.VersionMismatch);
        Shot(window, "07-version-warning");

        vm.SelectedAppearance = vm.Appearances.First(a => a.Key == "dark");
        vm.SelectedAccent = vm.Accents.First(a => a.Key == "soul");
        vm.GameVersion = null;
        _ = vm.ConfirmAsync(Loc.T("UninstallQ", "Custom Knight"), Loc.T("UninstallUserFiles"), Loc.T("Uninstall"), danger: true);
        Shot(window, "08-dialog");
        vm.Dialog!.AcceptCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Dialog);

        window.Close();
    }

    [AvaloniaFact]
    public void Setup_screen_shows_without_a_game()
    {
        using var tmp = new TempDir();
        AppPaths.ConfigDir = Path.Combine(tmp.Path, "config");

        var vm = App.CreateViewModel(new HttpClient(new FakeHttpHandler()));
        var mods = ModLinksParser.ParseModLinks(File.ReadAllText(TestUtil.DataFile("ModLinks.xml")));
        vm.LoadManifests(mods, null);
        Assert.True(vm.ShowSetup);

        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 780 };
        window.Show();
        Shot(window, "00-setup");
        window.Close();
    }

    [Fact]
    public void Every_string_has_both_languages()
    {
        var table = typeof(Loc).Assembly.GetType("Firefly.Localization.Strings")!
            .GetField("Table")!.GetValue(null) as Dictionary<string, Dictionary<string, string>>;
        Assert.NotNull(table);
        Assert.All(table!, kv =>
        {
            Assert.False(string.IsNullOrWhiteSpace(kv.Value.GetValueOrDefault("pt")), kv.Key + " pt");
            Assert.False(string.IsNullOrWhiteSpace(kv.Value.GetValueOrDefault("en")), kv.Key + " en");
        });
    }
}
