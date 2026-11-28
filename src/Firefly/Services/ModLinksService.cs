using Firefly.Models;

namespace Firefly.Services;

public sealed record ModLinksResult(List<ModManifest> Mods, ApiManifest Api, bool FromCache);

/// <summary>Downloads ModLinks/ApiLinks with mirror fallbacks and an offline cache.</summary>
public sealed class ModLinksService(HttpClient http)
{
    public static readonly string[] ModLinksUrls =
    [
        "https://raw.githubusercontent.com/hk-modding/modlinks/main/ModLinks.xml",
        "https://github.com/hk-modding/modlinks/raw/main/ModLinks.xml",
        "https://cdn.jsdelivr.net/gh/hk-modding/modlinks@main/ModLinks.xml",
    ];

    public static readonly string[] ApiLinksUrls =
    [
        "https://raw.githubusercontent.com/hk-modding/modlinks/main/ApiLinks.xml",
        "https://github.com/hk-modding/modlinks/raw/main/ApiLinks.xml",
        "https://cdn.jsdelivr.net/gh/hk-modding/modlinks@main/ApiLinks.xml",
    ];

    public async Task<ModLinksResult> FetchAsync(Settings settings, CancellationToken ct = default)
    {
        var (modXml, modCached) = await FetchWithFallback(
            Prepend(settings.CustomModLinksUrl, ModLinksUrls), "ModLinks.xml", ct);
        var (apiXml, apiCached) = await FetchWithFallback(
            Prepend(settings.CustomApiLinksUrl, ApiLinksUrls), "ApiLinks.xml", ct);

        return new ModLinksResult(
            ModLinksParser.ParseModLinks(modXml),
            ModLinksParser.ParseApiLinks(apiXml),
            modCached || apiCached);
    }

    private static IEnumerable<string> Prepend(string? custom, string[] defaults) =>
        string.IsNullOrWhiteSpace(custom) ? defaults : defaults.Prepend(custom.Trim());

    private async Task<(string Xml, bool FromCache)> FetchWithFallback(
        IEnumerable<string> urls, string cacheName, CancellationToken ct)
    {
        var cachePath = Path.Combine(AppPaths.CacheDir, cacheName);
        Exception? last = null;

        foreach (var url in urls)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(20));
                var xml = await http.GetStringAsync(url, cts.Token);

                // Validate before caching, so a broken mirror never poisons the cache.
                _ = System.Xml.Linq.XDocument.Parse(xml);

                Directory.CreateDirectory(AppPaths.CacheDir);
                await File.WriteAllTextAsync(cachePath, xml, ct);
                return (xml, false);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                last = e;
            }
        }

        if (File.Exists(cachePath))
            return (await File.ReadAllTextAsync(cachePath, ct), true);

        throw new HttpRequestException($"Could not download {cacheName}: {last?.Message}", last);
    }
}
