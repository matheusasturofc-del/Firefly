using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

namespace Firefly.Services;

/// <summary>Reads the installed game version and knows where the saves live.</summary>
public static partial class GameInfo
{
    /// <summary>
    /// Version of the installed game, read from <c>Constants.GAME_VERSION</c> in Assembly-CSharp
    /// (the vanilla backup is preferred when the Modding API is installed).
    /// </summary>
    public static string? ReadGameVersion(string managed)
    {
        foreach (var name in new[] { "Assembly-CSharp.dll.v", "Assembly-CSharp.dll", "Assembly-CSharp.dll.m" })
        {
            var path = Path.Combine(managed, name);
            if (!File.Exists(path)) continue;
            try
            {
                if (ReadVersionConstant(path) is { } v) return v;
            }
            catch (Exception e) when (e is BadImageFormatException or IOException or InvalidOperationException) { }
        }
        return null;
    }

    /// <summary>Finds the string constant <c>GAME_VERSION</c> on a type named <c>Constants</c>.</summary>
    public static string? ReadVersionConstant(string assemblyPath)
    {
        using var fs = File.OpenRead(assemblyPath);
        using var pe = new PEReader(fs);
        var md = pe.GetMetadataReader();

        foreach (var typeHandle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(typeHandle);
            if (md.GetString(type.Name) != "Constants") continue;

            foreach (var fieldHandle in type.GetFields())
            {
                var field = md.GetFieldDefinition(fieldHandle);
                if (md.GetString(field.Name) != "GAME_VERSION") continue;

                var constHandle = field.GetDefaultValue();
                if (constHandle.IsNil) continue;
                var constant = md.GetConstant(constHandle);
                if (constant.TypeCode != ConstantTypeCode.String) continue;

                var blob = md.GetBlobBytes(constant.Value);
                return Encoding.Unicode.GetString(blob);
            }
        }
        return null;
    }

    /// <summary>The game version a Modding API build targets, taken from its download URL (e.g. ".../1.5.78.11833-77/...").</summary>
    public static string? ApiGameVersion(string? apiUrl)
    {
        if (apiUrl is null) return null;
        var m = ApiVersionRegex().Match(apiUrl);
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex(@"/(\d+\.\d+\.\d+\.\d+)-\d+/")]
    private static partial Regex ApiVersionRegex();

    /// <summary>Where Unity stores Hollow Knight saves on this OS.</summary>
    public static string SavesFolder
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsWindows())
                return Path.Combine(home, "AppData", "LocalLow", "Team Cherry", "Hollow Knight");
            if (OperatingSystem.IsMacOS())
                return Path.Combine(home, "Library", "Application Support", "unity.Team Cherry.Hollow Knight");
            return Path.Combine(home, ".config", "unity3d", "Team Cherry", "Hollow Knight");
        }
    }
}
