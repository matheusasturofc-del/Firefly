using System.Text.Json;
using Firefly.Models;

namespace Firefly.Services;

public static class AppPaths
{
    /// <summary>Overridable for tests.</summary>
    public static string ConfigDir { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Firefly");

    public static string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public static string ProfilesFile => Path.Combine(ConfigDir, "profiles.json");
    public static string CacheDir => Path.Combine(ConfigDir, "cache");

    public static Platform CurrentPlatform =>
        OperatingSystem.IsWindows() ? Platform.Windows
        : OperatingSystem.IsMacOS() ? Platform.Mac
        : Platform.Linux;
}

/// <summary>Tiny JSON load/save helper with atomic writes.</summary>
public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static T Load<T>(string path) where T : new()
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            // Corrupt file: keep a copy and start fresh instead of crashing.
            try { File.Copy(path, path + ".bak", overwrite: true); } catch { /* ignore */ }
        }
        return new T();
    }

    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }
}

public sealed class SettingsService
{
    public Settings Current { get; }

    public SettingsService()
    {
        Current = JsonStore.Load<Settings>(AppPaths.SettingsFile);
    }

    public void Save() => JsonStore.Save(AppPaths.SettingsFile, Current);
}
