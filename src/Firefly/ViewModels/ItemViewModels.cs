using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Firefly.Localization;
using Firefly.Models;
using Firefly.Services;

namespace Firefly.ViewModels;

public sealed record DependencyInfo(string Name, bool IsInstalled, bool IsKnown);

public partial class ModItemViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;

    public ModItemViewModel(MainWindowViewModel owner, ModManifest? manifest, string name)
    {
        _owner = owner;
        Manifest = manifest;
        Name = name;
        SearchBlob = string.Join('\n', new[] { Name, DisplayName, Description, string.Join(' ', Authors), string.Join(' ', Tags) });
    }

    public ModManifest? Manifest { get; }
    public string Name { get; }
    public string DisplayName => Manifest?.DisplayName ?? Name;
    public string Description => Manifest?.Description ?? "";
    public string LatestVersion => Manifest?.Version.ToString() ?? "—";
    public IReadOnlyList<string> Authors => Manifest?.Authors ?? [];
    public IReadOnlyList<string> Tags => Manifest?.Tags ?? [];
    public IReadOnlyList<string> Integrations => Manifest?.Integrations ?? [];
    public string Repository => Manifest?.Repository ?? "";
    public string Issues => Manifest?.Issues ?? "";
    public bool HasRepository => Repository.StartsWith("http", StringComparison.OrdinalIgnoreCase);
    public bool HasIssues => Issues.StartsWith("http", StringComparison.OrdinalIgnoreCase);
    public bool HasIntegrations => Integrations.Count > 0;
    public bool HasDependencies => (Manifest?.Dependencies.Count ?? 0) > 0;
    public bool IsLocal => Manifest is null;
    public string Initial => DisplayName.Length > 0 ? char.ToUpperInvariant(DisplayName[0]).ToString() : "?";
    internal string SearchBlob { get; }

    public string AuthorsLine => Authors.Count > 0 ? Loc.T("By", string.Join(", ", Authors)) : "";

    public IReadOnlyList<DependencyInfo> DependencyInfos =>
        (Manifest?.Dependencies ?? []).Select(d => new DependencyInfo(d, _owner.IsModInstalled(d), _owner.IsKnownMod(d))).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall), nameof(InstalledVersionText), nameof(StatusLine))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLine))]
    private bool _isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstalledVersionText), nameof(StatusLine))]
    private string _installedVersion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLine))]
    private bool _hasUpdate;

    public bool CanInstall => !IsInstalled && !IsLocal;

    public string InstalledVersionText => !IsInstalled ? "—"
        : InstalledVersion is "?" or "" ? Loc.T("UnknownVersion")
        : InstalledVersion == "local" ? Loc.T("LocalMod")
        : InstalledVersion;

    public string StatusLine => !IsInstalled ? ""
        : HasUpdate ? Loc.T("UpdateAvailable")
        : IsEnabled ? Loc.T("Enabled") : Loc.T("Disabled");

    public void RefreshLanguage()
    {
        OnPropertyChanged(nameof(AuthorsLine));
        OnPropertyChanged(nameof(InstalledVersionText));
        OnPropertyChanged(nameof(StatusLine));
    }

    public void RefreshDependencies() => OnPropertyChanged(nameof(DependencyInfos));

    [RelayCommand] private Task Install() => _owner.InstallModAsync(this);
    [RelayCommand] private Task Uninstall() => _owner.UninstallModAsync(this);
    [RelayCommand] private Task Update() => _owner.UpdateModAsync(this);
    [RelayCommand] private Task ToggleEnabled() => _owner.SetModEnabledAsync(this, !IsEnabled);
    [RelayCommand] private void OpenRepository() => _owner.OpenUrl(Repository);
    [RelayCommand] private void OpenIssues() => _owner.OpenUrl(Issues);
}

public partial class TagFilterViewModel(MainWindowViewModel owner, string key, int count) : ObservableObject
{
    public string Key { get; } = key;
    public int Count { get; } = count;
    public string Display => Key.Length == 0 ? Loc.T("AllTags") : Key;

    [ObservableProperty] private bool _isSelected;

    public void RefreshLanguage() => OnPropertyChanged(nameof(Display));

    [RelayCommand] private void Select() => owner.SelectedTag = Key;
}

public partial class ProfileViewModel(MainWindowViewModel owner, Profile profile) : ObservableObject
{
    public Profile Profile { get; } = profile;
    public string Name => Profile.Name;
    public string ModsLine => Loc.T("ProfileMods", Profile.Mods.Count);
    public string Preview => string.Join(" · ", Profile.Mods.Take(8)) + (Profile.Mods.Count > 8 ? " …" : "");

    public void RefreshLanguage() => OnPropertyChanged(nameof(ModsLine));

    [RelayCommand] private Task Apply() => owner.ApplyProfileAsync(this);
    [RelayCommand] private Task Export() => owner.ExportProfileAsync(this);
    [RelayCommand] private Task Delete() => owner.DeleteProfileAsync(this);
}

public sealed class OptionItem(string key, Func<string> display) : ObservableObject
{
    public string Key { get; } = key;
    public string Display => display();
    public void RefreshLanguage() => OnPropertyChanged(nameof(Display));
    public override string ToString() => Display;
}

public sealed class ThemeOption(ThemePalette palette) : ObservableObject
{
    public ThemePalette Palette { get; } = palette;
    public string Key => Palette.Key;
    public string Display => Palette.Name(Loc.Instance.Language);
    public Avalonia.Media.IBrush AccentPreview => Palette.AccentPreview;
    public Avalonia.Media.IBrush BackgroundPreview => Palette.BackgroundPreview;
    public void RefreshLanguage() => OnPropertyChanged(nameof(Display));
}

/// <summary>Themed in-app modal (confirm / prompt).</summary>
public partial class DialogViewModel : ObservableObject
{
    private readonly TaskCompletionSource<bool> _tcs = new();

    public required string Title { get; init; }
    public required string Message { get; init; }
    public string ConfirmText { get; init; } = Loc.T("Confirm");
    public string CancelText { get; init; } = Loc.T("Cancel");
    public bool ShowCancel { get; init; } = true;
    public bool ShowInput { get; init; }

    [ObservableProperty] private string _input = "";

    public Task<bool> Result => _tcs.Task;

    [RelayCommand] private void Accept() => _tcs.TrySetResult(true);
    [RelayCommand] private void Cancel() => _tcs.TrySetResult(false);
}

/// <summary>Implemented by the view: native file/folder pickers.</summary>
public interface IPlatformDialogs
{
    Task<string?> PickFolderAsync(string title);
    Task<string?> PickFileAsync(string title, string patternName, params string[] patterns);
    Task<string?> SaveFileAsync(string title, string suggestedName);
}
