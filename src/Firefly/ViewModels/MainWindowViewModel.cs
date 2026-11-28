using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Firefly.Localization;
using Firefly.Models;
using Firefly.Services;

namespace Firefly.ViewModels;

public enum AppPage { Mods, Profiles, Settings }
public enum ModFilter { All, Installed, Updates }

public partial class MainWindowViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly ModLinksService _links;
    private readonly ProfileService _profiles;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _opLock = new(1, 1);

    private ModInstaller? _installer;
    private Dictionary<string, ModManifest> _lookup = new(StringComparer.OrdinalIgnoreCase);
    private ApiManifest? _api;

    public MainWindowViewModel(SettingsService settings, ModLinksService links, ProfileService profiles, HttpClient http)
    {
        _settings = settings;
        _links = links;
        _profiles = profiles;
        _http = http;

        Themes = ThemeService.Palettes.Select(p => new ThemeOption(p)).ToList();
        Languages =
        [
            new OptionItem("pt", () => "Português (Brasil)"),
            new OptionItem("en", () => "English"),
        ];
        SortOptions =
        [
            new OptionItem("name", () => Loc.T("SortName")),
            new OptionItem("author", () => Loc.T("SortAuthor")),
            new OptionItem("installed", () => Loc.T("SortInstalled")),
        ];
        _selectedSort = SortOptions[0];
        _selectedTheme = Themes.First(t => t.Key == ThemeService.Get(settings.Current.Theme).Key);
        _selectedLanguage = Languages.First(l => l.Key == Loc.Normalize(settings.Current.Language));
        _statusText = Loc.T("Ready");

        Loc.Instance.LanguageChanged += OnLanguageChanged;
        RebuildProfiles();
    }

    public IPlatformDialogs? Dialogs { get; set; }

    // ------------------------------------------------------------------ collections

    public List<ModItemViewModel> AllMods { get; } = [];

    [ObservableProperty] private IReadOnlyList<ModItemViewModel> _visibleMods = [];
    [ObservableProperty] private IReadOnlyList<TagFilterViewModel> _tags = [];
    public ObservableCollection<ProfileViewModel> Profiles { get; } = [];
    public IReadOnlyList<ThemeOption> Themes { get; }
    public IReadOnlyList<OptionItem> Languages { get; }
    public IReadOnlyList<OptionItem> SortOptions { get; }

    // ------------------------------------------------------------------ navigation & filters

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsModsPage), nameof(IsProfilesPage), nameof(IsSettingsPage))]
    private AppPage _currentPage = AppPage.Mods;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllFilter), nameof(IsInstalledFilter), nameof(IsUpdatesFilter), nameof(PageTitle))]
    private ModFilter _filter = ModFilter.All;

    public bool IsModsPage => CurrentPage == AppPage.Mods;
    public bool IsProfilesPage => CurrentPage == AppPage.Profiles;
    public bool IsSettingsPage => CurrentPage == AppPage.Settings;
    public bool IsAllFilter => IsModsPage && Filter == ModFilter.All;
    public bool IsInstalledFilter => IsModsPage && Filter == ModFilter.Installed;
    public bool IsUpdatesFilter => IsModsPage && Filter == ModFilter.Updates;

    public string PageTitle => Filter switch
    {
        ModFilter.Installed => Loc.T("Installed"),
        ModFilter.Updates => Loc.T("Updates"),
        _ => Loc.T("AllMods"),
    };

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _selectedTag = "";
    [ObservableProperty] private OptionItem _selectedSort;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private ModItemViewModel? _selectedMod;

    public bool HasSelection => SelectedMod is not null;

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedSortChanged(OptionItem value) => ApplyFilter();
    partial void OnFilterChanged(ModFilter value) => ApplyFilter();
    partial void OnCurrentPageChanged(AppPage value)
    {
        OnPropertyChanged(nameof(IsAllFilter));
        OnPropertyChanged(nameof(IsInstalledFilter));
        OnPropertyChanged(nameof(IsUpdatesFilter));
    }

    partial void OnSelectedTagChanged(string value)
    {
        foreach (var t in Tags) t.IsSelected = t.Key == value;
        ApplyFilter();
    }

    [RelayCommand]
    private void ShowMods(string? filter)
    {
        CurrentPage = AppPage.Mods;
        Filter = Enum.TryParse<ModFilter>(filter, out var f) ? f : ModFilter.All;
    }

    [RelayCommand] private void ShowProfiles() => CurrentPage = AppPage.Profiles;
    [RelayCommand] private void ShowSettings() => CurrentPage = AppPage.Settings;

    // ------------------------------------------------------------------ status

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _progressIndeterminate;
    [ObservableProperty] private bool _isLoadingList;
    [ObservableProperty] private DialogViewModel? _dialog;

    [ObservableProperty] private int _installedCount;
    [ObservableProperty] private int _updatesCount;
    public bool HasUpdates => UpdatesCount > 0;
    partial void OnUpdatesCountChanged(int value) => OnPropertyChanged(nameof(HasUpdates));

    // ------------------------------------------------------------------ game / API

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGame), nameof(NeedsSetup), nameof(GameFolderDisplay))]
    private string? _managedPath;

    public bool HasGame => _installer is not null;
    public bool NeedsSetup => !HasGame;

    [ObservableProperty] private bool _setupDismissed;
    public bool ShowSetup => NeedsSetup && !SetupDismissed && !IsLoadingList;
    partial void OnSetupDismissedChanged(bool value) => OnPropertyChanged(nameof(ShowSetup));

    [RelayCommand] private void DismissSetup() => SetupDismissed = true;
    public string GameFolderDisplay => ManagedPath is null ? Loc.T("GameNotFound") : GamePathFinder.GameRoot(ManagedPath);

    public ApiStatus ApiStatus => _installer?.ApiStatus ?? ApiStatus.NotInstalled;
    public bool ApiIsEnabled => ApiStatus == ApiStatus.Enabled;
    public bool ApiNeedsInstall => HasGame && (ApiStatus == ApiStatus.NotInstalled || (_api is not null && _installer!.ApiOutdated(_api)));
    public bool CanToggleApi => _installer?.CanToggleApi ?? false;

    public string ApiStatusText => ApiStatus switch
    {
        ApiStatus.Enabled => Loc.T("ApiEnabled", _installer?.State.ApiVersion?.ToString() ?? "?"),
        ApiStatus.Disabled => Loc.T("ApiDisabled"),
        _ => Loc.T("ApiNotInstalled"),
    };

    public string ApiActionText => ApiStatus == ApiStatus.NotInstalled ? Loc.T("InstallApi") : Loc.T("UpdateApi");
    public string ToggleApiText => ApiStatus == ApiStatus.Enabled ? Loc.T("ToggleApiOff") : Loc.T("ToggleApiOn");

    private void RaiseApi()
    {
        OnPropertyChanged(nameof(ApiStatus));
        OnPropertyChanged(nameof(ApiIsEnabled));
        OnPropertyChanged(nameof(ApiNeedsInstall));
        OnPropertyChanged(nameof(CanToggleApi));
        OnPropertyChanged(nameof(ApiStatusText));
        OnPropertyChanged(nameof(ApiActionText));
        OnPropertyChanged(nameof(ToggleApiText));
    }

    // ------------------------------------------------------------------ settings

    [ObservableProperty] private ThemeOption _selectedTheme;
    [ObservableProperty] private OptionItem _selectedLanguage;

    partial void OnSelectedThemeChanged(ThemeOption value)
    {
        ThemeService.Apply(value.Key);
        _settings.Current.Theme = value.Key;
        _settings.Save();
        OnPropertyChanged(nameof(ParticleColor));
    }

    partial void OnSelectedLanguageChanged(OptionItem value)
    {
        _settings.Current.Language = value.Key;
        _settings.Save();
        Loc.Instance.Language = value.Key;
    }

    public Avalonia.Media.Color ParticleColor => SelectedTheme.Palette.Accent;

    public bool Animations
    {
        get => _settings.Current.Animations;
        set { _settings.Current.Animations = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool AutoInstallDependencies
    {
        get => _settings.Current.AutoInstallDependencies;
        set { _settings.Current.AutoInstallDependencies = value; _settings.Save(); OnPropertyChanged(); }
    }

    public string CustomModLinksUrl
    {
        get => _settings.Current.CustomModLinksUrl ?? "";
        set { _settings.Current.CustomModLinksUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); _settings.Save(); OnPropertyChanged(); }
    }

    public string CustomApiLinksUrl
    {
        get => _settings.Current.CustomApiLinksUrl ?? "";
        set { _settings.Current.CustomApiLinksUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); _settings.Save(); OnPropertyChanged(); }
    }

    private void OnLanguageChanged()
    {
        foreach (var m in AllMods) m.RefreshLanguage();
        foreach (var t in Tags) t.RefreshLanguage();
        foreach (var p in Profiles) p.RefreshLanguage();
        foreach (var s in SortOptions) s.RefreshLanguage();
        foreach (var t in Themes) t.RefreshLanguage();
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(GameFolderDisplay));
        RaiseApi();
    }

    // ------------------------------------------------------------------ startup

    public async Task InitializeAsync(IReadOnlyList<string> args)
    {
        var managed = _settings.Current.ManagedPath;
        if (!GamePathFinder.IsValidManaged(managed))
            managed = GamePathFinder.AutoDetect();
        if (managed is not null)
            SetGame(managed);

        await LoadModLinksAsync();

        var link = args.FirstOrDefault(UrlSchemeService.IsLink);
        if (link is not null)
            await HandleLinkAsync(link);
    }

    internal void SetGame(string managed)
    {
        _installer = new ModInstaller(_http, managed);
        _settings.Current.ManagedPath = managed;
        _settings.Save();
        ManagedPath = managed;
        OnPropertyChanged(nameof(HasGame));
        OnPropertyChanged(nameof(NeedsSetup));
        OnPropertyChanged(nameof(ShowSetup));
        RefreshStates();
    }

    [RelayCommand]
    private async Task LoadModLinksAsync()
    {
        IsLoadingList = true;
        StatusText = Loc.T("Loading");
        try
        {
            var result = await _links.FetchAsync(_settings.Current);
            LoadManifests(result.Mods, result.Api);
            StatusText = result.FromCache ? Loc.T("LoadedCache") : Loc.T("ModsCount", result.Mods.Count);
        }
        catch (Exception e)
        {
            StatusText = Loc.T("LoadFailed", e.Message);
        }
        finally
        {
            IsLoadingList = false;
        }
    }

    /// <summary>Feeds parsed manifests into the UI (also used by tests).</summary>
    internal void LoadManifests(IEnumerable<ModManifest> mods, ApiManifest? api)
    {
        _api = api;
        _lookup = new Dictionary<string, ModManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods) _lookup[m.Name] = m;

        var selected = SelectedMod?.Name;
        AllMods.Clear();
        AllMods.AddRange(_lookup.Values.Select(m => new ModItemViewModel(this, m, m.Name)));

        Tags = new[] { new TagFilterViewModel(this, "", AllMods.Count) }
            .Concat(_lookup.Values.SelectMany(m => m.Tags)
                .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Select(g => new TagFilterViewModel(this, g.Key, g.Count())))
            .ToList();
        foreach (var t in Tags) t.IsSelected = t.Key == SelectedTag;

        RefreshStates();
        SelectedMod = AllMods.FirstOrDefault(m => m.Name == selected);
    }

    internal bool IsModInstalled(string name) => _installer?.IsInstalled(name) ?? false;
    internal bool IsKnownMod(string name) => _lookup.ContainsKey(name);

    /// <summary>Re-reads the game folder and updates every row.</summary>
    private void RefreshStates()
    {
        if (_installer is not null)
        {
            _installer.Scan();
            var state = _installer.State.Mods;

            // Mods installed by hand (not in ModLinks) show up as "local" rows.
            foreach (var name in state.Keys.Where(k => !_lookup.ContainsKey(k) && AllMods.All(m => !m.Name.Equals(k, StringComparison.OrdinalIgnoreCase))))
                AllMods.Add(new ModItemViewModel(this, null, name));
            AllMods.RemoveAll(m => m.IsLocal && !state.ContainsKey(m.Name));

            foreach (var item in AllMods)
            {
                if (state.TryGetValue(item.Name, out var inst))
                {
                    item.IsInstalled = true;
                    item.IsEnabled = inst.Enabled;
                    item.InstalledVersion = inst.Version;
                    item.HasUpdate = item.Manifest is not null && inst.Version != "local"
                                     && ModLinksParser.ParseVersion(inst.Version) < item.Manifest.Version;
                }
                else
                {
                    item.IsInstalled = false;
                    item.IsEnabled = false;
                    item.InstalledVersion = "";
                    item.HasUpdate = false;
                }
                item.RefreshDependencies();
            }
        }

        InstalledCount = AllMods.Count(m => m.IsInstalled);
        UpdatesCount = AllMods.Count(m => m.HasUpdate);
        RaiseApi();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IEnumerable<ModItemViewModel> q = AllMods;
        q = Filter switch
        {
            ModFilter.Installed => q.Where(m => m.IsInstalled),
            ModFilter.Updates => q.Where(m => m.HasUpdate),
            _ => q,
        };
        if (SelectedTag.Length > 0)
            q = q.Where(m => m.Tags.Contains(SelectedTag, StringComparer.OrdinalIgnoreCase));

        var terms = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length > 0)
            q = q.Where(m => terms.All(t => m.SearchBlob.Contains(t, StringComparison.OrdinalIgnoreCase)));

        q = SelectedSort.Key switch
        {
            "author" => q.OrderBy(m => m.Authors.FirstOrDefault() ?? "~", StringComparer.OrdinalIgnoreCase).ThenBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase),
            "installed" => q.OrderByDescending(m => m.IsInstalled).ThenBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase),
            _ => q.OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase),
        };

        VisibleMods = q.ToList();
        OnPropertyChanged(nameof(IsEmpty));
    }

    public bool IsEmpty => VisibleMods.Count == 0 && !IsLoadingList;
    partial void OnIsLoadingListChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowSetup));
    }

    // ------------------------------------------------------------------ operations

    private async Task RunAsync(string status, Func<ModInstaller, Task> op)
    {
        if (_installer is null)
        {
            StatusText = Loc.T("GameNotFound");
            return;
        }

        await _opLock.WaitAsync();
        IsBusy = true;
        StatusText = status;
        Progress = 0;
        ProgressIndeterminate = true;
        try
        {
            await op(_installer);
        }
        catch (HashMismatchException h)
        {
            StatusText = Loc.T("HashError", h.ModName);
        }
        catch (Exception e)
        {
            StatusText = Loc.T("Error", e.Message);
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
            _opLock.Release();
            RefreshStates();
        }
    }

    private IProgress<(string Name, double Value)> ModProgress() => new Progress<(string Name, double Value)>(p =>
    {
        StatusText = Loc.T("Downloading", p.Name);
        ProgressIndeterminate = p.Value < 0;
        if (p.Value >= 0) Progress = p.Value * 100;
    });

    private IProgress<double> SimpleProgress(string name) => new Progress<double>(v =>
    {
        StatusText = Loc.T("Downloading", name);
        ProgressIndeterminate = v < 0;
        if (v >= 0) Progress = v * 100;
    });

    /// <summary>Offers to install the Modding API when it's missing. Returns false if the user declined.</summary>
    private async Task<bool> EnsureApiAsync(ModInstaller installer)
    {
        if (installer.ApiStatus != ApiStatus.NotInstalled || _api is null)
            return true;
        if (!await ConfirmAsync(Loc.T("ModdingApi"), Loc.T("ApiRequired")))
            return true; // still allow installing the mod itself
        await installer.InstallApiAsync(_api, SimpleProgress("Modding API"));
        return true;
    }

    internal Task InstallModAsync(ModItemViewModel item) => RunAsync(Loc.T("Downloading", item.DisplayName), async inst =>
    {
        if (item.Manifest is null) return;
        await EnsureApiAsync(inst);
        var report = await inst.InstallAsync(item.Manifest, _lookup, AutoInstallDependencies, ModProgress());
        StatusText = report.MissingDependencies.Count > 0
            ? Loc.T("MissingDeps", string.Join(", ", report.MissingDependencies))
            : Loc.T("InstalledMsg", item.DisplayName);
    });

    internal Task UpdateModAsync(ModItemViewModel item) => InstallModAsync(item);

    internal async Task UninstallModAsync(ModItemViewModel item)
    {
        if (_installer is null) return;
        var dependents = _installer.InstalledDependents(item.Name, _lookup);
        if (dependents.Count > 0 &&
            !await ConfirmAsync(Loc.T("Uninstall"), Loc.T("DependentsWarn", item.DisplayName, string.Join(", ", dependents))))
            return;

        await RunAsync(Loc.T("Uninstall"), inst =>
        {
            inst.Uninstall(item.Name);
            StatusText = Loc.T("UninstalledMsg", item.DisplayName);
            return Task.CompletedTask;
        });
    }

    internal Task SetModEnabledAsync(ModItemViewModel item, bool enabled) => RunAsync(item.DisplayName, async inst =>
    {
        inst.SetEnabled(item.Name, enabled);
        if (enabled && item.Manifest is not null)
            await EnableDependenciesAsync(inst, item.Manifest);
        StatusText = $"{item.DisplayName}: {(enabled ? Loc.T("Enabled") : Loc.T("Disabled"))}";
    });

    private async Task EnableDependenciesAsync(ModInstaller inst, ModManifest mod)
    {
        var missing = new List<string>();
        foreach (var dep in ModInstaller.ResolveInstallOrder(mod, _lookup, missing).Where(d => d != mod))
        {
            if (!inst.IsInstalled(dep.Name))
            {
                if (AutoInstallDependencies)
                    await inst.InstallSingleAsync(dep, SimpleProgress(dep.DisplayName));
            }
            else if (!inst.IsEnabled(dep.Name))
            {
                inst.SetEnabled(dep.Name, true);
            }
        }
    }

    [RelayCommand]
    private Task UpdateAll() => RunAsync(Loc.T("UpdateAll"), async inst =>
    {
        var outdated = AllMods.Where(m => m.HasUpdate && m.Manifest is not null).ToList();
        if (outdated.Count == 0)
        {
            StatusText = Loc.T("NothingToUpdate");
            return;
        }
        foreach (var m in outdated)
            await inst.InstallAsync(m.Manifest!, _lookup, AutoInstallDependencies, ModProgress());
        StatusText = Loc.T("UpdatedAll", outdated.Count);
    });

    [RelayCommand]
    private Task SetAllEnabled(string? value) => RunAsync(Loc.T("Installed"), inst =>
    {
        var enabled = value == "true";
        foreach (var name in inst.State.Mods.Keys.ToList())
            inst.SetEnabled(name, enabled);
        StatusText = enabled ? Loc.T("EnableAll") : Loc.T("DisableAll");
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task InstallApi() => RunAsync(Loc.T("InstallApi"), async inst =>
    {
        if (_api is null) return;
        await inst.InstallApiAsync(_api, SimpleProgress("Modding API"));
        StatusText = Loc.T("ApiInstalledMsg", _api.Version);
    });

    [RelayCommand]
    private Task ToggleApi() => RunAsync(Loc.T("ModdingApi"), inst =>
    {
        inst.ToggleApi();
        StatusText = Loc.T("ModdingApi") + ": " + (inst.ApiStatus == ApiStatus.Enabled ? Loc.T("Enabled") : Loc.T("Disabled"));
        return Task.CompletedTask;
    });

    [RelayCommand]
    private void LaunchGame()
    {
        if (ManagedPath is null) return;
        try { GamePathFinder.Launch(ManagedPath); }
        catch (Exception e) { StatusText = Loc.T("Error", e.Message); }
    }

    [RelayCommand]
    private void OpenModsFolder()
    {
        if (_installer is null) return;
        Directory.CreateDirectory(_installer.ModsDir);
        OpenUrl(_installer.ModsDir);
    }

    internal void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try { GamePathFinder.OpenUri(url); }
        catch (Exception e) { StatusText = Loc.T("Error", e.Message); }
    }

    [RelayCommand]
    private void AutoDetectGame()
    {
        var managed = GamePathFinder.AutoDetect();
        if (managed is null) StatusText = Loc.T("GameNotFound");
        else SetGame(managed);
    }

    [RelayCommand]
    private async Task ChooseGameFolder()
    {
        if (Dialogs is null) return;
        var folder = await Dialogs.PickFolderAsync(Loc.T("SetupTitle"));
        if (folder is null) return;
        var managed = GamePathFinder.ResolveManaged(folder);
        if (managed is null)
        {
            await AlertAsync(Loc.T("GameFolder"), Loc.T("InvalidGameFolder"));
            return;
        }
        SetGame(managed);
        StatusText = Loc.T("Ready");
    }

    [RelayCommand]
    private async Task InstallFromFile()
    {
        if (Dialogs is null || _installer is null) return;
        var file = await Dialogs.PickFileAsync(Loc.T("InstallFromFile"), "Mod (.dll, .zip)", "*.dll", "*.zip");
        if (file is null) return;
        await RunAsync(Loc.T("InstallFromFile"), inst =>
        {
            var name = inst.InstallLocalFile(file);
            StatusText = Loc.T("InstalledMsg", name);
            return Task.CompletedTask;
        });
    }

    [RelayCommand]
    private void RegisterLinks() =>
        StatusText = UrlSchemeService.TryRegister() ? Loc.T("LinksRegistered") : Loc.T("LinksFailed");

    public async Task HandleLinkAsync(string link)
    {
        var names = UrlSchemeService.ParseDownloadLink(link);
        if (names.Count == 0) return;

        var known = names.Where(_lookup.ContainsKey).ToList();
        var unknown = names.Except(known, StringComparer.OrdinalIgnoreCase).ToList();
        if (known.Count > 0 && await ConfirmAsync(Loc.T("Install"), Loc.T("LinkInstall", string.Join(", ", known))))
        {
            foreach (var name in known)
                await InstallModAsync(AllMods.First(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }
        if (unknown.Count > 0)
            StatusText = Loc.T("UnknownMods", string.Join(", ", unknown));
    }

    // ------------------------------------------------------------------ profiles

    [ObservableProperty] private string _newProfileName = "";
    public bool HasProfiles => Profiles.Count > 0;

    private void RebuildProfiles()
    {
        Profiles.Clear();
        foreach (var p in _profiles.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            Profiles.Add(new ProfileViewModel(this, p));
        OnPropertyChanged(nameof(HasProfiles));
    }

    [RelayCommand]
    private void SaveProfile()
    {
        var name = NewProfileName.Trim();
        if (name.Length == 0 || _installer is null) return;
        var mods = _installer.State.Mods.Where(kv => kv.Value.Enabled).Select(kv => kv.Key);
        _profiles.Upsert(name, mods);
        NewProfileName = "";
        RebuildProfiles();
        StatusText = Loc.T("ProfileSaved", name);
    }

    internal Task ApplyProfileAsync(ProfileViewModel vm) => RunAsync(vm.Name, async inst =>
    {
        var wanted = ProfileService.WithDependencies(vm.Profile, _lookup);
        foreach (var name in inst.State.Mods.Keys.ToList())
            inst.SetEnabled(name, wanted.Contains(name));

        var unknown = new List<string>();
        foreach (var name in wanted.Where(n => !inst.IsInstalled(n)))
        {
            if (_lookup.TryGetValue(name, out var m))
                await inst.InstallSingleAsync(m, SimpleProgress(m.DisplayName));
            else
                unknown.Add(name);
        }
        StatusText = unknown.Count > 0
            ? Loc.T("UnknownMods", string.Join(", ", unknown))
            : Loc.T("ProfileApplied", vm.Name);
    });

    internal async Task ExportProfileAsync(ProfileViewModel vm)
    {
        if (Dialogs is null) return;
        var path = await Dialogs.SaveFileAsync(Loc.T("Export"), vm.Name + ".json");
        if (path is null) return;
        try { ProfileService.Export(vm.Profile, path); }
        catch (Exception e) { StatusText = Loc.T("Error", e.Message); }
    }

    internal async Task DeleteProfileAsync(ProfileViewModel vm)
    {
        if (!await ConfirmAsync(Loc.T("Delete"), Loc.T("DeleteProfileQ", vm.Name))) return;
        _profiles.Delete(vm.Profile);
        RebuildProfiles();
    }

    [RelayCommand]
    private async Task ImportProfile()
    {
        if (Dialogs is null) return;
        var file = await Dialogs.PickFileAsync(Loc.T("Import"), "Firefly profile (.json)", "*.json");
        if (file is null) return;
        try
        {
            var p = _profiles.Import(file);
            RebuildProfiles();
            StatusText = Loc.T("ProfileSaved", p.Name);
        }
        catch (Exception e)
        {
            StatusText = Loc.T("Error", e.Message);
        }
    }

    // ------------------------------------------------------------------ dialogs

    public async Task<bool> ConfirmAsync(string title, string message)
    {
        var dialog = new DialogViewModel { Title = title, Message = message };
        Dialog = dialog;
        try { return await dialog.Result; }
        finally { if (Dialog == dialog) Dialog = null; }
    }

    public async Task AlertAsync(string title, string message)
    {
        var dialog = new DialogViewModel { Title = title, Message = message, ShowCancel = false, ConfirmText = Loc.T("Ok") };
        Dialog = dialog;
        try { await dialog.Result; }
        finally { if (Dialog == dialog) Dialog = null; }
    }
}
