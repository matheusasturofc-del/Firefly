using System.Globalization;

namespace Firefly.Services;

public sealed record SaveBackup(string Path, DateTime Created, int Files);

/// <summary>Copies the game's save folder into timestamped backups and restores them.</summary>
public sealed class SaveBackupService(string savesFolder, string backupsFolder)
{
    private const string Format = "yyyy-MM-dd_HH-mm-ss";

    public string SavesFolder { get; } = savesFolder;
    public string BackupsFolder { get; } = backupsFolder;

    public bool HasSaves => Directory.Exists(SavesFolder) && Directory.EnumerateFileSystemEntries(SavesFolder).Any();

    public SaveBackup Create()
    {
        if (!Directory.Exists(SavesFolder))
            throw new DirectoryNotFoundException(SavesFolder);

        var name = DateTime.Now.ToString(Format, CultureInfo.InvariantCulture);
        var target = Path.Combine(BackupsFolder, name);
        for (var i = 2; Directory.Exists(target); i++)
            target = Path.Combine(BackupsFolder, $"{name}_{i}");

        var files = CopyTree(SavesFolder, target);
        return new SaveBackup(target, DateTime.Now, files);
    }

    public IReadOnlyList<SaveBackup> List()
    {
        if (!Directory.Exists(BackupsFolder)) return [];
        return Directory.EnumerateDirectories(BackupsFolder)
            .Select(d => new SaveBackup(d, ParseDate(d), Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Count()))
            .OrderByDescending(b => b.Created)
            .ToList();
    }

    /// <summary>Replaces the current saves with a backup. The current saves are backed up first.</summary>
    public void Restore(SaveBackup backup)
    {
        if (HasSaves) Create();
        if (Directory.Exists(SavesFolder))
            Directory.Delete(SavesFolder, recursive: true);
        CopyTree(backup.Path, SavesFolder);
    }

    private static DateTime ParseDate(string dir)
    {
        var name = Path.GetFileName(dir);
        if (name.Length >= Format.Length &&
            DateTime.TryParseExact(name[..Format.Length], Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d;
        return Directory.GetCreationTime(dir);
    }

    private static int CopyTree(string from, string to)
    {
        var count = 0;
        Directory.CreateDirectory(to);
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
            count++;
        }
        return count;
    }
}
