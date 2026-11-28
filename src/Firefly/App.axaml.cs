using System.Net.Http.Headers;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Firefly.Localization;
using Firefly.Services;
using Firefly.ViewModels;
using Firefly.Views;

namespace Firefly;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Firefly", "1.0"));
        return http;
    }

    /// <summary>Builds the main view model; shared by the app and the UI tests.</summary>
    public static MainWindowViewModel CreateViewModel(HttpClient http)
    {
        var settings = new SettingsService();
        var s = settings.Current;
        Loc.Instance.Language = Loc.Normalize(s.Language);
        ThemeService.Apply(s.Appearance, ThemeService.MigrateAccent(s.Accent, s.Theme));
        var backups = new SaveBackupService(GameInfo.SavesFolder, Path.Combine(AppPaths.ConfigDir, "backups"));
        return new MainWindowViewModel(settings, new ModLinksService(http), new ProfileService(), backups, http);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = CreateViewModel(CreateHttpClient());
            var window = new MainWindow { DataContext = vm };
            vm.Dialogs = window;
            desktop.MainWindow = window;

            var args = desktop.Args ?? [];
            window.Opened += async (_, _) => await vm.InitializeAsync(args);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
