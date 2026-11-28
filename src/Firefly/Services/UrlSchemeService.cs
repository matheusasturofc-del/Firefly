namespace Firefly.Services;

/// <summary>
/// Handles one-click install links: <c>firefly://download/ModA/ModB</c> (also <c>firefly://ModA</c>).
/// The community <c>scarab://</c> links used by mod pages are accepted too.
/// </summary>
public static class UrlSchemeService
{
    public const string Scheme = "firefly";
    public const string LegacyScheme = "scarab";
    public static readonly string[] Schemes = [Scheme, LegacyScheme];

    public static bool IsLink(string? arg) =>
        arg is not null && Schemes.Any(s => arg.StartsWith(s + "://", StringComparison.OrdinalIgnoreCase));

    public static List<string> ParseDownloadLink(string? link)
    {
        if (!IsLink(link))
            return [];

        var body = link![(link!.IndexOf("://", StringComparison.Ordinal) + 3)..];
        var parts = body.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Uri.UnescapeDataString)
            .ToList();

        if (parts.Count > 0 && parts[0].Equals("download", StringComparison.OrdinalIgnoreCase))
            parts.RemoveAt(0);

        return parts.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Registers firefly:// for the current user. Windows: registry; Linux: .desktop file.</summary>
    public static bool TryRegister()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return false;

            if (OperatingSystem.IsWindows())
            {
                foreach (var scheme in Schemes)
                {
                    using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + scheme);
                    key.SetValue("", "URL:Firefly Protocol");
                    key.SetValue("URL Protocol", "");
                    using var cmd = key.CreateSubKey(@"shell\open\command");
                    cmd.SetValue("", $"\"{exe}\" \"%1\"");
                }
                return true;
            }

            if (OperatingSystem.IsLinux())
            {
                var apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "applications");
                Directory.CreateDirectory(apps);
                File.WriteAllText(Path.Combine(apps, "firefly.desktop"),
                    $"""
                    [Desktop Entry]
                    Type=Application
                    Name=Firefly
                    Comment=Hollow Knight mod manager
                    Exec="{exe}" %u
                    Terminal=false
                    Categories=Game;Utility;
                    MimeType=x-scheme-handler/{Scheme};x-scheme-handler/{LegacyScheme};
                    """);
                foreach (var scheme in Schemes)
                {
                    var psi = new System.Diagnostics.ProcessStartInfo("xdg-mime") { UseShellExecute = false };
                    psi.ArgumentList.Add("default");
                    psi.ArgumentList.Add("firefly.desktop");
                    psi.ArgumentList.Add("x-scheme-handler/" + scheme);
                    System.Diagnostics.Process.Start(psi)?.WaitForExit(5000);
                }
                return true;
            }
        }
        catch
        {
            // Non-fatal: one-click links just won't open Firefly.
        }
        return false;
    }
}
