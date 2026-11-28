namespace Firefly.Models;

public enum Platform
{
    Windows,
    Mac,
    Linux
}

/// <summary>A download link plus its expected SHA-256 hash (may be empty).</summary>
public sealed record ModLink(string Url, string Sha256);

/// <summary>One mod entry from ModLinks.xml.</summary>
public sealed class ModManifest
{
    public required string Name { get; init; }
    public string? RawDisplayName { get; init; }
    public string DisplayName => string.IsNullOrWhiteSpace(RawDisplayName) ? Name : RawDisplayName!;
    public string Description { get; init; } = "";
    public Version Version { get; init; } = new(0, 0);
    public ModLink? Link { get; init; }
    public IReadOnlyDictionary<Platform, ModLink> PlatformLinks { get; init; } = new Dictionary<Platform, ModLink>();
    public IReadOnlyList<string> Dependencies { get; init; } = [];
    public IReadOnlyList<string> Integrations { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<string> Authors { get; init; } = [];
    public string Repository { get; init; } = "";
    public string Issues { get; init; } = "";
    public string ReadMe { get; init; } = "";

    public ModLink? GetLink(Platform platform) =>
        PlatformLinks.TryGetValue(platform, out var link) ? link : Link;
}

/// <summary>The Modding API entry from ApiLinks.xml.</summary>
public sealed class ApiManifest
{
    public int Version { get; init; }
    public IReadOnlyDictionary<Platform, ModLink> Links { get; init; } = new Dictionary<Platform, ModLink>();
    public IReadOnlyList<string> Files { get; init; } = [];
}
