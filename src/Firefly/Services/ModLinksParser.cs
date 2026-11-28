using System.Globalization;
using System.Xml.Linq;
using Firefly.Models;

namespace Firefly.Services;

/// <summary>
/// Parses the community ModLinks.xml / ApiLinks.xml files
/// (https://github.com/hk-modding/modlinks). Namespace-agnostic on purpose.
/// </summary>
public static class ModLinksParser
{
    public static List<ModManifest> ParseModLinks(string xml)
    {
        var doc = XDocument.Parse(xml);
        return Children(doc.Root!, "Manifest")
            .Select(ParseManifest)
            .Where(m => m is not null)
            .Select(m => m!)
            .ToList();
    }

    public static ApiManifest ParseApiLinks(string xml)
    {
        var doc = XDocument.Parse(xml);
        var manifest = Child(doc.Root!, "Manifest") ?? throw new FormatException("ApiLinks.xml has no Manifest");
        var versionText = Text(Child(manifest, "Version"));
        return new ApiManifest
        {
            Version = int.TryParse(versionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0,
            Links = Child(manifest, "Links") is { } links ? ParsePlatformLinks(links) : new Dictionary<Platform, ModLink>(),
            Files = List(manifest, "Files", "File")
        };
    }

    private static ModManifest? ParseManifest(XElement e)
    {
        var name = Text(Child(e, "Name"));
        if (name.Length == 0)
            return null;

        return new ModManifest
        {
            Name = name,
            RawDisplayName = Text(Child(e, "DisplayName")),
            Description = Text(Child(e, "Description")),
            Version = ParseVersion(Text(Child(e, "Version"))),
            Link = Child(e, "Link") is { } link ? ParseLink(link) : null,
            PlatformLinks = Child(e, "Links") is { } links ? ParsePlatformLinks(links) : new Dictionary<Platform, ModLink>(),
            Dependencies = List(e, "Dependencies", "Dependency"),
            Integrations = List(e, "Integrations", "Integration"),
            Tags = List(e, "Tags", "Tag"),
            Authors = List(e, "Authors", "Author"),
            Repository = Text(Child(e, "Repository")),
            Issues = Text(Child(e, "Issues")),
            ReadMe = Text(Child(e, "ReadMe")),
        };
    }

    public static Version ParseVersion(string text)
    {
        text = text.Trim().TrimStart('v', 'V');
        return Version.TryParse(text, out var v) ? v : new Version(0, 0);
    }

    private static Dictionary<Platform, ModLink> ParsePlatformLinks(XElement links)
    {
        var result = new Dictionary<Platform, ModLink>();
        foreach (var platform in Enum.GetValues<Platform>())
        {
            if (Child(links, platform.ToString()) is { } el)
                result[platform] = ParseLink(el);
        }
        return result;
    }

    private static ModLink ParseLink(XElement e) =>
        new(Text(e), ((string?)e.Attribute("SHA256") ?? "").Trim());

    private static string Text(XElement? e) => e?.Value.Trim() ?? "";

    private static XElement? Child(XElement e, string name) =>
        e.Elements().FirstOrDefault(x => x.Name.LocalName == name);

    private static IEnumerable<XElement> Children(XElement e, string name) =>
        e.Elements().Where(x => x.Name.LocalName == name);

    private static List<string> List(XElement e, string container, string item) =>
        Child(e, container) is { } c
            ? Children(c, item).Select(Text).Where(s => s.Length > 0).ToList()
            : [];
}
