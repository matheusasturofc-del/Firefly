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
    private readonly SaveBackupService _backups;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _opLock = new(1, 1);

    private ModInstaller? _installer;
    private Dictionary<string, ModManifest> _lookup = new(StringComparer.OrdinalIgnoreCase);
    private ApiManifest? _api;

    public MainWindowViewModel(SettingsService settings, ModLinksService links, ProfileService profiles,
        SaveBackupService backups, HttpClient http)
    {
        _settings = settings;
        _links = links;
        _profiles = profiles;
        _backups = backups;
        _http = http;

        Languages =
        [
            new OptionItem("pt", () => "Português"),
            new OptionItem("en", () => "English"),
        ];
        Appearances =
        [
            new OptionItem("dark", () => Loc.T("Dark")),
            new OptionItem("light", () => Loc.T("Light")),
        ];
        SortOptions =
        [
            new OptionItem("name", () => Loc.T("SortName")),
            new OptionItem("author", () => Loc.T("SortAuthor")),
            new OptionItem("installed", () => Loc.T("SortInstalled")),
        ];
        Accents = ThemeService.Accents.Select(a => new AccentOption(a)).ToList();

        var s = settings.Current;
        _selectedSort = SortOptions[0];
        _selectedLanguage = Languages.First(l => l.Key == Loc.Normalize(s.Language));
        _selectedAppearance = Appearances.FirstOrDefault(a => a.Key == s.Appearance) ?? Appearances[0];
        _selectedAccent = Accents.First(a => a.Key == ThemeService.MigrateAccent(s.Accent, s.Theme));
        _categories = [new CategoryOption("", 0)];
        _selectedCategory = _categories[0];
        _statusText = Loc.T("Ready");
        foreach (var a in Accents) a.Refresh(_selectedAppearance.Key == "light");

        Loc.Instance.LanguageChanged += OnLanguageChanged;
        RebuildProfiles();
        RebuildBackups();
    }

    public IPlatformDialogs? Dialogs { get; set; }

    // ------------------------------------------------------------------ collections

    public List<ModItemViewModel> AllMods { get; } = [];

    [ObservableProperty] private IReadOnlyList<ModItemViewModel> _visibleMods = [];
    [ObservableProperty] private IReadOnlyList<CategoryOption> _categories;
    public ObservableCollection<ProfileViewModel> Profiles { get; } = [];
    public ObservableCollection<BackupViewModel> Backups { get; } = [];
    public IReadOnlyList<OptionItem> Languages { get; }
    public IReadOnlyList<OptionItem> Appearances { get; }
    public IReadOnlyList<OptionItem> SortOptions { get; }
    public IReadOnlyList<AccentOption> Accents { get; }

    // ------------------------------------------------------------------ navigation & filters

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsModsPage), nameof(IsProfilesPage), nameof(IsSettingsPage),
        nameof(IsAllFilter), nameof(IsInstalledFilter), nameof(IsUpdatesFilter))]
    private AppPage _currentPage = AppPage.Mods;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllFilter), nameof(IsInstalledFilter), nameof(IsUpdatesFilter),
        nameof(PageTitle), nameof(ShowUpdateAll))]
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
    [ObservableProperty] private CategoryOption _selectedCategory;
    [ObservableProperty] private OptionItem _selectedSort;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private ModItemViewModel? _selectedMod;

    public bool HasSelection => SelectedMod is not null;

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedSortChanged(OptionItem value) => ApplyFilter();
    partial void OnFilterChanged(ModFilter value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(CategoryOption value) => ApplyFilter();

    [RelayCommand]
    private void ShowMods(string? filter)
    {
        CurrentPage = AppPage.Mods;
        Filter = Enum.TryParse<ModFilter>(filter, out var f) ? f : ModFilter.All;
    }

    [RelayCommand] private void ShowProfiles() => CurrentPage = AppPage.Profiles;

    [RelayCommand]
    private void ShowSettings()
    {
        RebuildBackups();
        CurrentPage = AppPage.Settings;
    }

    // ------------------------------------------------------------------ status

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _progressIndeterminate;
    [ObservableProperty] private bool _isLoadingList;
    [ObservableProperty] private DialogViewModel? _dialog;

    [ObservableProperty] private int _installedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdates), nameof(ShowUpdateAll))]
    private int _updatesCount;

    public bool HasUpdates => UpdatesCount > 0;
    public bool ShowUpdateAll => HasUpdates && Filter == ModFilter.Updates;

    // ------------------------------------------------------------------ game / API

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGame), nameof(NeedsSetup), nameof(ShowSetup), nameof(GameFolderDisplay))]
    private string? _managedPath;

    public bool HasGame => _installer is not null;
    public bool NeedsSetup => !HasGame;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSetup))]
    private bool _setupDismissed;

    public bool ShowSetup => NeedsSetup && !SetupDismissed && !IsLoadingList;

    [RelayCommand] private void DismissSetup() => SetupDismissed = true;

    public string GameFolderDisplay => ManagedPath is null ? Loc.T("GameNotFound") : GamePathFinder.GameRoot(ManagedPath);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameVersionText), nameof(VersionMismatch), nameof(VersionMismatchText), nameof(VersionFixText))]
    private string? _gameVersion;

    partial void OnGameVersionChanged(string? value) => RaiseApi();

    public string GameVersionText => GameVersion is null ? "" : Loc.T("GameVersion", GameVersion);
    private string? ApiTargetVersion => GameInfo.ApiGameVersion(_api?.Links.GetValueOrDefault(AppPaths.CurrentPlatform)?.Url);

    /// <summary>The installed game is a version the official Modding API doesn't support.</summary>
    public bool VersionMismatch =>
        GameVersion is not null && ApiTargetVersion is { } target && GameVersion != target
        && !(_installer?.State.ApiCustom ?? false);

    public string VersionMismatchText => VersionMismatch ? Loc.T("VersionMismatch", GameVersion!, ApiTargetVersion!) : "";
    public string VersionFixText => VersionMismatch ? Loc.T("VersionMismatchFix", ApiTargetVersion!) : "";

    public ApiStatus ApiStatus => _installer?.ApiStatus ?? ApiStatus.NotInstalled;
    public bool ApiOk => ApiStatus == ApiStatus.Enabled && !VersionMismatch;
    public bool ApiWarn => HasGame && !ApiOk;
    public bool ApiNeedsInstall => HasGame && (ApiStatus == ApiStatus.NotInstalled || (_api is not null && _installer!.ApiOutdated(_api)));
    public bool CanToggleApi => _installer?.CanToggleApi ?? false;

    public string ApiStatusText => ApiStatus switch
    {
        ApiStatus.Enabled when _installer!.State.ApiCustom => Loc.T("ApiCustom"),
        ApiStatus.Enabled => Loc.T("ApiEnabled", _installer?.State.ApiVersion?.ToString() ?? "?"),
        ApiStatus.Disabled => Loc.T("ApiDisabled"),
        _ => Loc.T("ApiNotInstalled"),
    };

    public string ApiActionText => ApiStatus == ApiStatus.NotInstalled ? Loc.T("InstallApi") : Loc.T("UpdateApi");
    public string ToggleApiText => ApiStatus == ApiStatus.Enabled ? Loc.T("ToggleApiOff") : Loc.T("ToggleApiOn");

    private void RaiseApi()
    {
        foreach (var name in new[]
                 {
                     nameof(ApiStatus), nameof(ApiOk), nameof(ApiWarn), nameof(ApiNeedsInstall), nameof(CanToggleApi),
                     nameof(ApiStatusText), nameof(ApiActionText), nameof(ToggleApiText), nameof(VersionMismatch),
                     nameof(VersionMismatchText), nameof(VersionFixText), nameof(GameVersionText),
                 })
            OnPropertyChanged(name);
    }

    // ------------------------------------------------------------------ settings

    [ObservableProperty] private OptionItem _selectedLanguage;
    [ObservableProperty] private OptionItem _selectedAppearance;
    [ObservableProperty] private AccentOption _selectedAccent;

    partial void OnSelectedLanguageChanged(OptionItem value)
    {
        _settings.Current.Language = value.Key;
        _settings.Save();
        Loc.Instance.Language = value.Key;
    }

    partial void OnSelectedAppearanceChanged(OptionItem value) => ApplyTheme();
    partial void OnSelectedAccentChanged(AccentOption value) => ApplyTheme();

    private void ApplyTheme()
    {
        _settings.Current.Appearance = SelectedAppearance.Key;
        _settings.Current.Accent = SelectedAccent.Key;
        _settings.Current.Theme = null;
        _settings.Save();
        ThemeService.Apply(SelectedAppearance.Key, SelectedAccent.Key);
        foreach (var a in Accents) a.Refresh(SelectedAppearance.Key == "light");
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
        foreach (var c in Categories) c.RefreshLanguage();
        foreach (var p in Profiles) p.RefreshLanguage();
        foreach (var o in SortOptions.Concat(Appearances)) o.RefreshLanguage();
        foreach (var a in Accents) a.Refresh(SelectedAppearance.Key == "light");
        RebuildBackups();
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
        GameVersion = GameInfo.ReadGameVersion(managed);
        ManagedPath = managed;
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

    partial void OnIsLoadingListChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowSetup));
    }

    /// <summary>Feeds parsed manifests into the UI (also used by tests).</summary>
    internal void LoadManifests(IEnumerable<ModManifest> mods, ApiManifest? api)
    {
        _api = api;
        _lookup = new Dictionary<string, ModManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods) _lookup[m.Name] = m;

        var selected = SelectedMod?.Name;
        var category = SelectedCategory.Key;
        AllMods.Clear();
        AllMods.AddRange(_lookup.Values.Select(m => new ModItemViewModel(this, m, m.Name)));

        Categories = new[] { new CategoryOption("", AllMods.Count) }
            .Concat(_lookup.Values.SelectMany(m => m.Tags)
                .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Select(g => new CategoryOption(g.Key, g.Count())))
            .ToList();
        SelectedCategory = Categories.FirstOrDefault(c => c.Key == category) ?? Categories[0];

        RefreshStates();
        SelectedMod = AllMods.FirstOrDefault(m => m.Name == selected);
    }

    internal bool IsModInstalled(string name) => _installer?.IsInstalled(name) ?? false;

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
                item.RefreshState();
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
        if (SelectedCategory.Key.Length > 0)
            q = q.Where(m => m.Tags.Contains(SelectedCategory.Key, StringComparer.OrdinalIgnoreCase));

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

    private IProgress<double> DownloadProgress(string name) => new Progress<double>(v =>
    {
        StatusText = Loc.T("Downloading", name);
        ProgressIndeterminate = v < 0;
        if (v >= 0) Progress = v * 100;
    });

    private IProgress<(string Name, double Value)> ModProgress() => new Progress<(string Name, double Value)>(p =>
    {
        StatusText = Loc.T("Downloading", p.Name);
        ProgressIndeterminate = p.Value < 0;
        if (p.Value >= 0) Progress = p.Value * 100;
    });

    /// <summary>Backs up saves once before the game is modded for the first time.</summary>
    private void BackupBeforeFirstApiInstall(ModInstaller inst)
    {
        if (inst.ApiStatus != ApiStatus.NotInstalled || !_backups.HasSaves) return;
        try { _backups.Create(); } catch { /* best effort */ }
        RebuildBackups();
    }

    internal Task InstallModAsync(ModItemViewModel item) => RunAsync(Loc.T("Downloading", item.DisplayName), async inst =>
    {
        if (item.Manifest is null) return;

        if (inst.ApiStatus == ApiStatus.NotInstalled && _api is not null
            && await ConfirmAsync(Loc.T("ModdingApi"), Loc.T("ApiRequired")))
        {
            BackupBeforeFirstApiInstall(inst);
            await inst.InstallApiAsync(_api, DownloadProgress("Modding API"));
        }

        var report = await inst.InstallAsync(item.Manifest, _lookup, AutoInstallDependencies, ModProgress());
        StatusText = report.MissingDependencies.Count > 0
            ? Loc.T("MissingDeps", string.Join(", ", report.MissingDependencies))
            : Loc.T("InstalledMsg", item.DisplayName);
    });

    internal async Task UninstallModAsync(ModItemViewModel item)
    {
        if (_installer is null) return;

        var details = new List<string>();
        var dependents = _installer.InstalledDependents(item.Name, _lookup);
        if (dependents.Count > 0) details.Add(Loc.T("DependentsWarn", string.Join(", ", dependents)));
        if (_installer.HasUserFiles(item.Name)) details.Add(Loc.T("UninstallUserFiles"));

        var ok = await ConfirmAsync(Loc.T("UninstallQ", item.DisplayName), string.Join("\n\n", details),
            Loc.T("Uninstall"), danger: true);
        if (!ok) return;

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
        {
            foreach (var dep in ModInstaller.ResolveInstallOrder(item.Manifest, _lookup).Where(d => d != item.Manifest))
            {
                if (!inst.IsInstalled(dep.Name))
                {
                    if (AutoInstallDependencies)
                        await inst.InstallSingleAsync(dep, DownloadProgress(dep.DisplayName));
                }
                else if (!inst.IsEnabled(dep.Name))
                {
                    inst.SetEnabled(dep.Name, true);
                }
            }
        }
        StatusText = Loc.T(enabled ? "EnabledMsg" : "DisabledMsg", item.DisplayName);
    });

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
        BackupBeforeFirstApiInstall(inst);
        await inst.InstallApiAsync(_api, DownloadProgress("Modding API"));
        StatusText = Loc.T("ApiInstalledMsg", _api.Version);
    });

    [RelayCommand]
    private async Task InstallApiFromFile()
    {
        if (Dialogs is null || _installer is null) return;
        var file = await Dialogs.PickFileAsync(Loc.T("InstallApiFromFile"), "Modding API (.zip)", "*.zip");
        if (file is null) return;
        await RunAsync(Loc.T("InstallApi"), inst =>
        {
            BackupBeforeFirstApiInstall(inst);
            inst.InstallApiFromFile(file);
            StatusText = Loc.T("ApiCustomInstalled");
            return Task.CompletedTask;
        });
    }

    [RelayCommand]
    private Task ToggleApi() => RunAsync(Loc.T("ModdingApi"), inst =>
    {
        inst.ToggleApi();
        StatusText = Loc.T(inst.ApiStatus == ApiStatus.Enabled ? "ApiOnMsg" : "ApiOffMsg");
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
        if (known.Count > 0 && await ConfirmAsync(Loc.T("LinkInstall", string.Join(", ", known)), "", Loc.T("Install")))
        {
            foreach (var name in known)
                await InstallModAsync(AllMods.First(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }
        if (unknown.Count > 0)
            StatusText = Loc.T("UnknownMods", string.Join(", ", unknown));
    }

    // ------------------------------------------------------------------ saves

    public string SavesFolder => _backups.SavesFolder;
    public bool HasSaves => _backups.HasSaves;
    public bool HasBackups => Backups.Count > 0;

    private void RebuildBackups()
    {
        Backups.Clear();
        foreach (var b in _backups.List().Take(10))
            Backups.Add(new BackupViewModel(this, b));
        OnPropertyChanged(nameof(HasBackups));
        OnPropertyChanged(nameof(HasSaves));
    }

    [RelayCommand]
    private void BackupSaves()
    {
        try
        {
            _backups.Create();
            StatusText = Loc.T("BackupDone");
        }
        catch (DirectoryNotFoundException)
        {
            StatusText = Loc.T("NoSaves");
        }
        catch (Exception e)
        {
            StatusText = Loc.T("Error", e.Message);
        }
        RebuildBackups();
    }

    [RelayCommand]
    private void OpenBackups()
    {
        Directory.CreateDirectory(_backups.BackupsFolder);
        OpenUrl(_backups.BackupsFolder);
    }

    internal async Task RestoreBackupAsync(BackupViewModel vm)
    {
        if (!await ConfirmAsync(Loc.T("Restore"), Loc.T("RestoreQ", vm.DateText), Loc.T("Restore"))) return;
        try
        {
            _backups.Restore(vm.Backup);
            StatusText = Loc.T("RestoreDone");
        }
        catch (Exception e)
        {
            StatusText = Loc.T("Error", e.Message);
        }
        RebuildBackups();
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
                await inst.InstallSingleAsync(m, DownloadProgress(m.DisplayName));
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
        if (!await ConfirmAsync(Loc.T("DeleteProfileQ", vm.Name), "", Loc.T("Delete"), danger: true)) return;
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

    public async Task<bool> ConfirmAsync(string title, string message, string? confirmText = null, bool danger = false)
    {
        var dialog = new DialogViewModel
        {
            Title = title,
            Message = message,
            ConfirmText = confirmText ?? Loc.T("Confirm"),
            Danger = danger,
        };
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
