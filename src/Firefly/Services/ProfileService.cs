using System.Text.Json;
using Firefly.Models;

namespace Firefly.Services;

/// <summary>Named sets of mods ("modpacks") that can be switched in one click.</summary>
public sealed class ProfileService
{
    public List<Profile> Profiles { get; }

    public ProfileService()
    {
        Profiles = JsonStore.Load<List<Profile>>(AppPaths.ProfilesFile);
    }

    public void Save() => JsonStore.Save(AppPaths.ProfilesFile, Profiles);

    public Profile Upsert(string name, IEnumerable<string> mods)
    {
        var profile = Profiles.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (profile is null)
        {
            profile = new Profile { Name = name };
            Profiles.Add(profile);
        }
        profile.Mods = mods.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
        Save();
        return profile;
    }

    public void Delete(Profile profile)
    {
        Profiles.Remove(profile);
        Save();
    }

    public static void Export(Profile profile, string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(profile, JsonStore.Options));

    public Profile Import(string path)
    {
        var p = JsonSerializer.Deserialize<Profile>(File.ReadAllText(path), JsonStore.Options)
                ?? throw new InvalidDataException("Invalid profile file");
        if (string.IsNullOrWhiteSpace(p.Name))
            p.Name = Path.GetFileNameWithoutExtension(path);
        return Upsert(p.Name, p.Mods);
    }

    /// <summary>The profile's mods plus everything they (transitively) depend on.</summary>
    public static HashSet<string> WithDependencies(Profile profile, IReadOnlyDictionary<string, ModManifest> lookup)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<string>(profile.Mods);
        while (stack.Count > 0)
        {
            var name = stack.Pop();
            if (!result.Add(name)) continue;
            if (lookup.TryGetValue(name, out var m))
                foreach (var d in m.Dependencies) stack.Push(d);
        }
        return result;
    }
}
