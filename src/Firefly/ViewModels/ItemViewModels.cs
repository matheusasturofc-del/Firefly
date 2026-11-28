using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Firefly.Localization;
using Firefly.Models;
using Firefly.Services;

namespace Firefly.ViewModels;

public sealed record DependencyInfo(string Name, bool IsInstalled)
{
    public string StateText => IsInstalled ? Loc.T("IsInstalled") : "";
}

public partial class ModItemViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;

    public ModItemViewModel(MainWindowViewModel owner, ModManifest? manifest, string name)
    {
        _owner = owner;
        Manifest = manifest;
        Name = name;
        SearchBlob = string.Join('\n', Name, DisplayName, Description, string.Join(' ', Authors), string.Join(' ', Tags));
    }

    public ModManifest? Manifest { get; }
    public string Name { get; }
    public string DisplayName => Manifest?.DisplayName ?? Name;
    public string Description => Manifest?.Description ?? "";
    public string LatestVersion => Manifest?.Version.ToString() ?? "";
    public IReadOnlyList<string> Authors => Manifest?.Authors ?? [];
    public IReadOnlyList<string> Tags => Manifest?.Tags ?? [];
    public IReadOnlyList<string> Integrations => Manifest?.Integrations ?? [];
    public string Repository => Manifest?.Repository ?? "";
    public string Issues => Manifest?.Issues ?? "";
    public bool HasRepository => Repository.StartsWith("http", StringComparison.OrdinalIgnoreCase);
    public bool HasIssues => Issues.StartsWith("http", StringComparison.OrdinalIgnoreCase);
    public bool HasIntegrations => Integrations.Count > 0;
    public bool HasTags => Tags.Count > 0;
    public bool HasDependencies => (Manifest?.Dependencies.Count ?? 0) > 0;
    public bool HasDescription => Description.Length > 0;
    public bool IsLocal => Manifest is null;
    public string IntegrationsText => string.Join(", ", Integrations);
    public string TagsText => string.Join(", ", Tags);
    internal string SearchBlob { get; }

    public string AuthorsLine => Authors.Count > 0 ? Loc.T("By", string.Join(", ", Authors)) : "";
    public bool HasAuthors => Authors.Count > 0;

    public IReadOnlyList<DependencyInfo> DependencyInfos =>
        (Manifest?.Dependencies ?? []).Select(d => new DependencyInfo(d, _owner.IsModInstalled(d))).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall), nameof(VersionLine), nameof(Badge), nameof(HasBadge))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge), nameof(HasBadge))]
    private bool _isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionLine))]
    private string _installedVersion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge), nameof(HasBadge))]
    private bool _hasUpdate;

    public bool CanInstall => !IsInstalled && !IsLocal;

    private string InstalledVersionText => InstalledVersion switch
    {
        "?" or "" => Loc.T("UnknownVersion"),
        "local" => Loc.T("LocalMod"),
        _ => InstalledVersion,
    };

    /// <summary>"Version 1.2 · installed 1.1"</summary>
    public string VersionLine
    {
        get
        {
            var parts = new List<string>();
            if (!IsLocal) parts.Add(Loc.T("VersionLine", LatestVersion));
            if (IsInstalled && (InstalledVersion != LatestVersion || IsLocal)) parts.Add(Loc.T("InstalledLine", InstalledVersionText));
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Short status shown next to the name; empty when there's nothing worth saying.</summary>
    public string Badge =>
        HasUpdate ? Loc.T("UpdateAvailable")
        : IsLocal ? Loc.T("LocalMod")
        : IsInstalled && !IsEnabled ? Loc.T("DisabledTag")
        : "";

    public bool HasBadge => Badge.Length > 0;

    public void RefreshLanguage()
    {
        OnPropertyChanged(nameof(AuthorsLine));
        OnPropertyChanged(nameof(VersionLine));
        OnPropertyChanged(nameof(Badge));
        OnPropertyChanged(nameof(DependencyInfos));
    }

    /// <summary>Re-raises state so controls that toggled themselves (ToggleSwitch) snap back on failure.</summary>
    public void RefreshState()
    {
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(DependencyInfos));
    }

    [RelayCommand] private Task Install() => _owner.InstallModAsync(this);
    [RelayCommand] private Task Uninstall() => _owner.UninstallModAsync(this);
    [RelayCommand] private Task Update() => _owner.InstallModAsync(this);
    [RelayCommand] private Task ToggleEnabled() => _owner.SetModEnabledAsync(this, !IsEnabled);
    [RelayCommand] private void OpenRepository() => _owner.OpenUrl(Repository);
    [RelayCommand] private void OpenIssues() => _owner.OpenUrl(Issues);
}

public sealed class CategoryOption(string key, int count) : ObservableObject
{
    public string Key { get; } = key;
    public int Count { get; } = count;
    public string Display => Key.Length == 0 ? Loc.T("AllCategories") : $"{Key} ({Count})";
    public void RefreshLanguage() => OnPropertyChanged(nameof(Display));
}

public partial class ProfileViewModel(MainWindowViewModel owner, Profile profile) : ObservableObject
{
    public Profile Profile { get; } = profile;
    public string Name => Profile.Name;
    public string ModsLine => Loc.T("ProfileMods", Profile.Mods.Count);
    public string Preview => string.Join(", ", Profile.Mods.Take(6)) + (Profile.Mods.Count > 6 ? "…" : "");

    public void RefreshLanguage() => OnPropertyChanged(nameof(ModsLine));

    [RelayCommand] private Task Apply() => owner.ApplyProfileAsync(this);
    [RelayCommand] private Task Export() => owner.ExportProfileAsync(this);
    [RelayCommand] private Task Delete() => owner.DeleteProfileAsync(this);
}

public partial class BackupViewModel(MainWindowViewModel owner, SaveBackup backup) : ObservableObject
{
    public SaveBackup Backup { get; } = backup;
    public string DateText => Backup.Created.ToString("g", System.Globalization.CultureInfo.CurrentCulture);
    public string FilesText => Loc.T("BackupFiles", Backup.Files);

    [RelayCommand] private Task Restore() => owner.RestoreBackupAsync(this);
}

public sealed class OptionItem(string key, Func<string> display) : ObservableObject
{
    public string Key { get; } = key;
    public string Display => display();
    public void RefreshLanguage() => OnPropertyChanged(nameof(Display));
    public override string ToString() => Display;
}

public sealed class AccentOption(AccentColor accent) : ObservableObject
{
    private bool _light;

    public string Key => accent.Key;
    public string Display => accent.Name(Loc.Instance.Language);
    public IBrush Swatch => new SolidColorBrush(_light ? accent.Light : accent.Dark);

    public void Refresh(bool light)
    {
        _light = light;
        OnPropertyChanged(nameof(Swatch));
        OnPropertyChanged(nameof(Display));
    }
}

/// <summary>In-app modal (confirm / alert).</summary>
public partial class DialogViewModel : ObservableObject
{
    private readonly TaskCompletionSource<bool> _tcs = new();

    public required string Title { get; init; }
    public required string Message { get; init; }
    public string ConfirmText { get; init; } = Loc.T("Confirm");
    public string CancelText { get; init; } = Loc.T("Cancel");
    public bool ShowCancel { get; init; } = true;
    public bool Danger { get; init; }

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
