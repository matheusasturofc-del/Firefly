using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Firefly.Services;

/// <summary>Finds a Hollow Knight install and its Managed folder on Windows, macOS and Linux.</summary>
public static partial class GamePathFinder
{
    private const string SteamFolderName = "Hollow Knight";
    public const string SteamAppId = "367520";

    /// <summary>True when the folder looks like Unity's Managed folder of Hollow Knight.</summary>
    public static bool IsValidManaged(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && Directory.Exists(path)
        && (File.Exists(Path.Combine(path, "Assembly-CSharp.dll"))
            || File.Exists(Path.Combine(path, "Assembly-CSharp.dll.v")))
        && (File.Exists(Path.Combine(path, "UnityEngine.dll"))
            || File.Exists(Path.Combine(path, "UnityEngine.CoreModule.dll")));

    /// <summary>
    /// Accepts whatever folder the user picked (game root, *_Data, the .app bundle, or Managed itself)
    /// and returns the Managed folder, or null.
    /// </summary>
    public static string? ResolveManaged(string? picked)
    {
        if (string.IsNullOrWhiteSpace(picked) || !Directory.Exists(picked))
            return null;

        picked = Path.GetFullPath(picked);
        var candidates = new List<string>
        {
            picked,
            Path.Combine(picked, "Managed"),
            Path.Combine(picked, "Contents", "Resources", "Data", "Managed"),
            Path.Combine(picked, "hollow_knight.app", "Contents", "Resources", "Data", "Managed"),
            Path.Combine(picked, "Hollow Knight.app", "Contents", "Resources", "Data", "Managed"),
        };

        try
        {
            foreach (var data in Directory.EnumerateDirectories(picked, "*_Data"))
                candidates.Add(Path.Combine(data, "Managed"));
            // Xbox / Game Pass layout: <root>/Content/Hollow Knight_Data
            var content = Path.Combine(picked, "Content");
            if (Directory.Exists(content))
                foreach (var data in Directory.EnumerateDirectories(content, "*_Data"))
                    candidates.Add(Path.Combine(data, "Managed"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        return candidates.FirstOrDefault(IsValidManaged);
    }

    public static string? AutoDetect() =>
        CandidateGameDirs().Distinct(StringComparer.OrdinalIgnoreCase).Select(ResolveManaged).FirstOrDefault(m => m is not null);

    public static IEnumerable<string> CandidateGameDirs()
    {
        foreach (var lib in SteamLibraries())
            yield return Path.Combine(lib, "steamapps", "common", SteamFolderName);

        if (OperatingSystem.IsWindows())
        {
            foreach (var drive in SafeDrives())
            {
                yield return Path.Combine(drive, "GOG Games", "Hollow Knight");
                yield return Path.Combine(drive, "GOG Galaxy", "Games", "Hollow Knight");
                yield return Path.Combine(drive, "Program Files (x86)", "GOG Galaxy", "Games", "Hollow Knight");
                yield return Path.Combine(drive, "Program Files", "GOG Galaxy", "Games", "Hollow Knight");
                yield return Path.Combine(drive, "XboxGames", "Hollow Knight");
                yield return Path.Combine(drive, "Games", "Hollow Knight");
                yield return Path.Combine(drive, "SteamLibrary", "steamapps", "common", SteamFolderName);
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications";
            yield return Path.Combine(Home, "Applications");
            yield return Path.Combine(Home, "Library", "Application Support", "GOG.com", "Galaxy", "Applications", "Hollow Knight");
        }
        else
        {
            yield return Path.Combine(Home, "GOG Games", "Hollow Knight", "game");
            yield return Path.Combine(Home, "Games", "hollow-knight", "drive_c", "GOG Games", "Hollow Knight");
            yield return Path.Combine(Home, "Games", "Hollow Knight");
        }
    }

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static IEnumerable<string> SafeDrives()
    {
        try
        {
            return DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable)
                .Select(d => d.RootDirectory.FullName).ToList();
        }
        catch
        {
            return ["C:\\"];
        }
    }

    /// <summary>Steam root folders plus every extra library listed in libraryfolders.vdf.</summary>
    public static IEnumerable<string> SteamLibraries()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));
        }
        else if (OperatingSystem.IsMacOS())
        {
            roots.Add(Path.Combine(Home, "Library", "Application Support", "Steam"));
        }
        else
        {
            roots.Add(Path.Combine(Home, ".local", "share", "Steam"));
            roots.Add(Path.Combine(Home, ".steam", "steam"));
            roots.Add(Path.Combine(Home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));
            roots.Add(Path.Combine(Home, "snap", "steam", "common", ".local", "share", "Steam"));
        }

        var result = new List<string>();
        foreach (var root in roots.Where(Directory.Exists))
        {
            result.Add(root);
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            try
            {
                result.AddRange(ParseLibraryFolders(File.ReadAllText(vdf)));
            }
            catch (IOException) { }
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public static IEnumerable<string> ParseLibraryFolders(string vdf) =>
        LibraryPathRegex().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\"));

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPathRegex();

    /// <summary>Game root folder (the one containing the executable) for a Managed folder.</summary>
    public static string GameRoot(string managed)
    {
        var dir = new DirectoryInfo(managed);
        // mac: <root>/hollow_knight.app/Contents/Resources/Data/Managed
        if (dir.Parent?.Name == "Data" && dir.Parent.Parent?.Name == "Resources")
            return dir.Parent.Parent.Parent!.Parent!.Parent!.FullName;
        // win/linux: <root>/hollow_knight_Data/Managed
        return dir.Parent?.Parent?.FullName ?? managed;
    }

    /// <summary>Starts the game. Prefers Steam when the install lives inside a Steam library.</summary>
    public static void Launch(string managed)
    {
        var root = GameRoot(managed);
        if (root.Contains(Path.Combine("steamapps", "common"), StringComparison.OrdinalIgnoreCase))
        {
            OpenUri($"steam://rungameid/{SteamAppId}");
            return;
        }

        string[] executables = OperatingSystem.IsWindows()
            ? ["hollow_knight.exe", "Hollow Knight.exe"]
            : OperatingSystem.IsMacOS()
                ? ["hollow_knight.app", "Hollow Knight.app"]
                : ["hollow_knight.x86_64", "Hollow Knight.x86_64", "hollow_knight"];

        foreach (var exe in executables)
        {
            var full = Path.Combine(root, exe);
            if (!File.Exists(full) && !Directory.Exists(full)) continue;

            if (OperatingSystem.IsMacOS())
                Run("open", full);
            else
                Process.Start(new ProcessStartInfo(full) { WorkingDirectory = root, UseShellExecute = true });
            return;
        }

        throw new FileNotFoundException("Game executable not found", root);
    }

    public static void OpenUri(string uri)
    {
        if (OperatingSystem.IsWindows())
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        else if (OperatingSystem.IsMacOS())
            Run("open", uri);
        else
            Run("xdg-open", uri);
    }

    private static void Run(string file, string arg)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        psi.ArgumentList.Add(arg);
        Process.Start(psi);
    }
}
