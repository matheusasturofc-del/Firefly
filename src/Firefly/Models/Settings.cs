namespace Firefly.Models;

public sealed class Settings
{
    /// <summary>Path to the game's Managed folder (where Assembly-CSharp.dll lives).</summary>
    public string? ManagedPath { get; set; }

    /// <summary>"pt" or "en".</summary>
    public string Language { get; set; } = "";

    /// <summary>Visual theme key, see <see cref="Services.ThemeService"/>.</summary>
    public string Theme { get; set; } = "soul";

    /// <summary>Optional custom ModLinks.xml URL (e.g. a mirror).</summary>
    public string? CustomModLinksUrl { get; set; }

    /// <summary>Optional custom ApiLinks.xml URL.</summary>
    public string? CustomApiLinksUrl { get; set; }

    public bool Animations { get; set; } = true;

    /// <summary>Install missing dependencies automatically.</summary>
    public bool AutoInstallDependencies { get; set; } = true;
}

public sealed class Profile
{
    public string Name { get; set; } = "";
    public List<string> Mods { get; set; } = [];
}

public sealed class InstalledMod
{
    /// <summary>Installed version, or "local"/"?" for files installed outside ModLinks.</summary>
    public string Version { get; set; } = "?";
    public bool Enabled { get; set; } = true;
}

public sealed class InstalledState
{
    public int? ApiVersion { get; set; }
    public Dictionary<string, InstalledMod> Mods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
