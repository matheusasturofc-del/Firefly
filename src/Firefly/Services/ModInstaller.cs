using System.IO.Compression;
using System.Security.Cryptography;
using Firefly.Models;

namespace Firefly.Services;

public enum ApiStatus
{
    NotInstalled,
    Enabled,
    /// <summary>API files are present but the vanilla Assembly-CSharp.dll is active.</summary>
    Disabled,
}

public sealed class HashMismatchException(string name, string expected, string actual)
    : Exception($"SHA256 mismatch for {name}: expected {expected}, got {actual}")
{
    public string ModName { get; } = name;
}

public sealed record InstallReport(IReadOnlyList<string> Installed, IReadOnlyList<string> MissingDependencies);

/// <summary>
/// Everything that touches the game folder: Modding API install/toggle and mod
/// install/update/uninstall/enable/disable. Uses the same layout as the classic
/// Scarab / Lumafly managers (Managed/Mods/&lt;Mod&gt; and Managed/Mods/Disabled/&lt;Mod&gt;),
/// so installs from those tools are picked up automatically.
/// </summary>
public sealed class ModInstaller
{
    public const string StateFileName = "FireflyMods.json";
    private const string AssemblyName = "Assembly-CSharp.dll";

    private readonly HttpClient _http;
    private readonly Platform _platform;

    public string Managed { get; }
    public string ModsDir => Path.Combine(Managed, "Mods");
    public string DisabledDir => Path.Combine(ModsDir, "Disabled");
    private string StatePath => Path.Combine(ModsDir, StateFileName);
    private string StagingDir => Path.Combine(Managed, ".firefly-staging");

    public InstalledState State { get; private set; }

    public ModInstaller(HttpClient http, string managed, Platform? platform = null)
    {
        _http = http;
        _platform = platform ?? AppPaths.CurrentPlatform;
        Managed = managed;
        State = JsonStore.Load<InstalledState>(StatePath);
        // System.Text.Json drops the comparer, restore case-insensitive lookups.
        State.Mods = new Dictionary<string, InstalledMod>(State.Mods, StringComparer.OrdinalIgnoreCase);
        Scan();
    }

    // ------------------------------------------------------------------ API

    public ApiStatus ApiStatus
    {
        get
        {
            if (File.Exists(Path.Combine(Managed, AssemblyName + ".m")))
                return ApiStatus.Disabled;
            if (File.Exists(Path.Combine(Managed, AssemblyName + ".v"))
                || File.Exists(Path.Combine(Managed, "MMHOOK_Assembly-CSharp.dll")))
                return ApiStatus.Enabled;
            return ApiStatus.NotInstalled;
        }
    }

    /// <summary>Whether a vanilla backup exists, so the API can be toggled off.</summary>
    public bool CanToggleApi => ApiStatus switch
    {
        ApiStatus.Enabled => File.Exists(Path.Combine(Managed, AssemblyName + ".v")),
        ApiStatus.Disabled => true,
        _ => false,
    };

    public bool ApiOutdated(ApiManifest api) =>
        ApiStatus != ApiStatus.NotInstalled && !State.ApiCustom && (State.ApiVersion is null || State.ApiVersion < api.Version);

    public async Task InstallApiAsync(ApiManifest api, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!api.Links.TryGetValue(_platform, out var link))
            throw new PlatformNotSupportedException($"No Modding API build for {_platform}");

        var tmp = await DownloadAsync(link.Url, progress, ct);
        try
        {
            VerifyHash(tmp, link.Sha256, "Modding API");
            await Task.Run(() => PlaceApi(tmp), ct);
            State.ApiVersion = api.Version;
            State.ApiCustom = false;
            SaveState();
        }
        finally
        {
            TryDelete(tmp);
        }
    }

    /// <summary>Installs a Modding API zip picked by the user (e.g. a community test build for a newer game version).</summary>
    public void InstallApiFromFile(string zipPath)
    {
        if (!IsZip(zipPath))
            throw new InvalidDataException("Not a .zip file");
        PlaceApi(zipPath);
        State.ApiVersion = null;
        State.ApiCustom = true;
        SaveState();
    }

    private void PlaceApi(string zipPath)
    {
        if (ApiStatus == ApiStatus.Disabled)
            ToggleApi(); // bring modded files back so ".v" keeps holding vanilla

        var asm = Path.Combine(Managed, AssemblyName);
        var vanilla = asm + ".v";
        if (ApiStatus == ApiStatus.NotInstalled && File.Exists(asm) && !File.Exists(vanilla))
            File.Copy(asm, vanilla);

        ExtractZip(zipPath, Managed);
        Directory.CreateDirectory(ModsDir);
    }

    /// <summary>Swaps between the modded and the vanilla Assembly-CSharp.dll.</summary>
    public void ToggleApi()
    {
        var asm = Path.Combine(Managed, AssemblyName);
        var vanilla = asm + ".v";
        var modded = asm + ".m";

        switch (ApiStatus)
        {
            case ApiStatus.Enabled when File.Exists(vanilla):
                File.Move(asm, modded, overwrite: true);
                File.Move(vanilla, asm, overwrite: true);
                break;
            case ApiStatus.Disabled:
                File.Move(asm, vanilla, overwrite: true);
                File.Move(modded, asm, overwrite: true);
                break;
            default:
                throw new InvalidOperationException("No vanilla backup available; reinstall the game files via Steam/GOG first.");
        }
    }

    // ------------------------------------------------------------------ mods

    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return safe.Length == 0 ? "_" : safe;
    }

    public bool IsInstalled(string name) => State.Mods.ContainsKey(name);
    public bool IsEnabled(string name) => State.Mods.TryGetValue(name, out var m) && m.Enabled;

    /// <summary>Synchronises the state file with what is actually on disk.</summary>
    public void Scan()
    {
        var onDisk = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(ModsDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(ModsDir))
            {
                var n = Path.GetFileName(dir);
                if (n.Equals("Disabled", StringComparison.OrdinalIgnoreCase) || n.StartsWith('.')) continue;
                onDisk[n] = true;
            }
        }
        if (Directory.Exists(DisabledDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(DisabledDir))
                onDisk.TryAdd(Path.GetFileName(dir), false);
        }

        var changed = false;
        foreach (var key in State.Mods.Keys.ToList())
        {
            if (onDisk.Remove(SafeName(key), out var enabled))
            {
                if (State.Mods[key].Enabled != enabled) { State.Mods[key].Enabled = enabled; changed = true; }
            }
            else
            {
                State.Mods.Remove(key);
                changed = true;
            }
        }
        foreach (var (folder, enabled) in onDisk)
        {
            State.Mods[folder] = new InstalledMod { Version = "?", Enabled = enabled };
            changed = true;
        }
        if (changed && Directory.Exists(ModsDir))
            SaveState();
    }

    /// <summary>Dependencies first, the mod itself last. Unknown names go to <paramref name="missing"/>.</summary>
    public static List<ModManifest> ResolveInstallOrder(
        ModManifest target, IReadOnlyDictionary<string, ModManifest> lookup, ICollection<string>? missing = null)
    {
        var order = new List<ModManifest>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Visit(ModManifest m)
        {
            if (!visited.Add(m.Name)) return;
            foreach (var dep in m.Dependencies)
            {
                if (lookup.TryGetValue(dep, out var d)) Visit(d);
                else if (missing is not null && !missing.Contains(dep)) missing.Add(dep);
            }
            order.Add(m);
        }

        Visit(target);
        return order;
    }

    public async Task<InstallReport> InstallAsync(
        ModManifest target,
        IReadOnlyDictionary<string, ModManifest> lookup,
        bool withDependencies = true,
        IProgress<(string Name, double Progress)>? progress = null,
        CancellationToken ct = default)
    {
        var missing = new List<string>();
        var plan = withDependencies ? ResolveInstallOrder(target, lookup, missing) : [target];
        var installed = new List<string>();

        foreach (var mod in plan)
        {
            var isTarget = ReferenceEquals(mod, target);
            if (!isTarget && State.Mods.TryGetValue(mod.Name, out var existing))
            {
                if (!existing.Enabled)
                    SetEnabled(mod.Name, true);
                if (ModLinksParser.ParseVersion(existing.Version) >= mod.Version)
                    continue;
            }

            var p = progress is null ? null : new Progress<double>(v => progress.Report((mod.Name, v)));
            await InstallSingleAsync(mod, p, ct);
            installed.Add(mod.Name);
        }

        return new InstallReport(installed, missing);
    }

    public async Task InstallSingleAsync(ModManifest mod, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var link = mod.GetLink(_platform)
                   ?? throw new PlatformNotSupportedException($"{mod.Name} has no download for {_platform}");

        var tmp = await DownloadAsync(link.Url, progress, ct);
        try
        {
            VerifyHash(tmp, link.Sha256, mod.Name);
            var fileName = FileNameFromUrl(link.Url, mod.Name);
            await Task.Run(() => PlaceMod(mod.Name, tmp, fileName), ct);
            State.Mods[mod.Name] = new InstalledMod { Version = mod.Version.ToString(), Enabled = true };
            SaveState();
        }
        finally
        {
            TryDelete(tmp);
        }
    }

    /// <summary>Installs a .dll or .zip picked by the user. Returns the mod name used.</summary>
    public string InstallLocalFile(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        PlaceMod(name, path, Path.GetFileName(path));
        State.Mods[name] = new InstalledMod { Version = "local", Enabled = true };
        SaveState();
        return name;
    }

    public void Uninstall(string name)
    {
        var folder = SafeName(name);
        DeleteDir(Path.Combine(ModsDir, folder));
        DeleteDir(Path.Combine(DisabledDir, folder));
        State.Mods.Remove(name);
        SaveState();
    }

    public void SetEnabled(string name, bool enabled)
    {
        var folder = SafeName(name);
        var on = Path.Combine(ModsDir, folder);
        var off = Path.Combine(DisabledDir, folder);
        var (from, to) = enabled ? (off, on) : (on, off);

        if (Directory.Exists(from))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            DeleteDir(to);
            Directory.Move(from, to);
        }

        if (State.Mods.TryGetValue(name, out var m))
            m.Enabled = enabled;
        SaveState();
    }

    /// <summary>Installed mods that depend on <paramref name="name"/>.</summary>
    public List<string> InstalledDependents(string name, IReadOnlyDictionary<string, ModManifest> lookup) =>
        State.Mods.Keys
            .Where(k => lookup.TryGetValue(k, out var m)
                        && m.Dependencies.Contains(name, StringComparer.OrdinalIgnoreCase))
            .ToList();

    // ------------------------------------------------------------------ helpers

    private void PlaceMod(string name, string sourceFile, string fileName)
    {
        DeleteDir(StagingDir);
        Directory.CreateDirectory(StagingDir);
        try
        {
            if (IsZip(sourceFile))
                ExtractZip(sourceFile, StagingDir);
            else
                File.Copy(sourceFile, Path.Combine(StagingDir, fileName), overwrite: true);

            var folder = SafeName(name);
            var target = Path.Combine(ModsDir, folder);
            var disabled = Path.Combine(DisabledDir, folder);
            Directory.CreateDirectory(ModsDir);

            // Keep files the user added to the old folder (e.g. Custom Knight skins).
            var previous = Directory.Exists(target) ? target : Directory.Exists(disabled) ? disabled : null;
            if (previous is not null)
                CarryOverUserFiles(previous, StagingDir);

            DeleteDir(disabled);
            DeleteDir(target);
            Directory.Move(StagingDir, target);
        }
        finally
        {
            DeleteDir(StagingDir);
        }
    }

    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".dll", ".pdb", ".mdb", ".so", ".dylib",
    };

    /// <summary>
    /// Copies files from the previous install that the new package doesn't contain, so updates
    /// don't wipe user content. Old code files are dropped to avoid loading stale assemblies.
    /// </summary>
    internal static void CarryOverUserFiles(string previous, string staging)
    {
        foreach (var file in Directory.EnumerateFiles(previous, "*", SearchOption.AllDirectories))
        {
            if (CodeExtensions.Contains(Path.GetExtension(file))) continue;
            var relative = Path.GetRelativePath(previous, file);
            var dest = Path.Combine(staging, relative);
            if (File.Exists(dest)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
    }

    /// <summary>True when the mod folder has files besides code (e.g. skins or configs).</summary>
    public bool HasUserFiles(string name)
    {
        var folder = SafeName(name);
        return new[] { Path.Combine(ModsDir, folder), Path.Combine(DisabledDir, folder) }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
            .Any(f => !CodeExtensions.Contains(Path.GetExtension(f)) && !f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
    }

    private static string FileNameFromUrl(string url, string modName)
    {
        string? name = null;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            name = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
        if (string.IsNullOrWhiteSpace(name))
            name = modName;
        name = SafeName(name);
        return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? name
            : name + ".dll";
    }

    private static bool IsZip(string path)
    {
        Span<byte> header = stackalloc byte[4];
        using var fs = File.OpenRead(path);
        return fs.Read(header) == 4 && header[0] == 'P' && header[1] == 'K' && header[2] == 3 && header[3] == 4;
    }

    /// <summary>Extracts a zip, refusing entries that would escape the destination ("zip slip").</summary>
    internal static void ExtractZip(string zipPath, string destination)
    {
        var root = Path.GetFullPath(destination);
        var rootWithSep = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;

        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            var full = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!full.StartsWith(rootWithSep, StringComparison.Ordinal))
                throw new InvalidDataException($"Unsafe path in archive: {entry.FullName}");

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(full);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            entry.ExtractToFile(full, overwrite: true);
        }
    }

    private async Task<string> DownloadAsync(string url, IProgress<double>? progress, CancellationToken ct)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "firefly-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength;

            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(tmp);
            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                progress?.Report(total > 0 ? (double)read / total.Value : -1);
            }
            progress?.Report(1);
            return tmp;
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
    }

    private static void VerifyHash(string file, string expected, string name)
    {
        if (string.IsNullOrWhiteSpace(expected)) return;
        using var fs = File.OpenRead(file);
        var actual = Convert.ToHexString(SHA256.HashData(fs));
        if (!actual.Equals(expected.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new HashMismatchException(name, expected, actual);
    }

    private void SaveState()
    {
        Directory.CreateDirectory(ModsDir);
        JsonStore.Save(StatePath, State);
    }

    private static void DeleteDir(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* temp file, ignore */ }
    }
}
