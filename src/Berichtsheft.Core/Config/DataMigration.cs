namespace Berichtsheft.Core.Config;

/// <summary>The fixed place of the program and its data on Windows: <c>C:\BerichtsheftGenerator</c> (on the system
/// drive) with the data in its <c>data</c> subfolder. Older versions kept the data next to the .exe or in
/// %LOCALAPPDATA%\Berichtsheft\data; <see cref="DataMigration"/> moves it from there once.</summary>
public static class InstallLocation
{
    public const string FolderName = "BerichtsheftGenerator";
    public const string ExeName = "Berichtsheft.exe";

    public static string Root => Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } drive ? drive : @"C:\", FolderName);
    public static string DataDir => Path.Combine(Root, "data");
    public static string ExePath => Path.Combine(Root, ExeName);
    /// <summary>Fallback of older versions when the folder next to the .exe was not writable.</summary>
    public static string LegacyAppDataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Berichtsheft", "data");
}

public static class DataMigration
{
    public const string DbFile = "berichtsheft.db";
    public const string NoticeFile = "HINWEIS.txt";

    public static bool HasDatabase(string dir) => File.Exists(Path.Combine(dir, DbFile));

    /// <summary>The old data folder to take over into <paramref name="target"/>: the one with the most recently
    /// changed database. Null when the target has data already or there is nothing to take over.</summary>
    public static string? FindOldData(string target, IEnumerable<string?> candidates)
    {
        if (HasDatabase(target)) return null;
        var full = Norm(target);
        return candidates.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => Norm(c!)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(c => !c.Equals(full, StringComparison.OrdinalIgnoreCase) && HasDatabase(c))
            .OrderByDescending(c => File.GetLastWriteTimeUtc(Path.Combine(c, DbFile)))
            .FirstOrDefault();
    }

    /// <summary>Copies the data folder to <paramref name="target"/>, checks the copy and renames the old folder to
    /// "&lt;name&gt;-verschoben" with a note where the data is now, so the old place is not used by mistake.
    /// Returns where the old folder is kept. The program must not have the old database open.</summary>
    public static string Move(string source, string target)
    {
        source = Norm(source);
        target = Norm(target);
        if (HasDatabase(target)) throw new InvalidOperationException($"In {target} gibt es schon eine Datenbank.");
        CopyDir(source, target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(source, file));
            if (!File.Exists(copy) || new FileInfo(copy).Length != new FileInfo(file).Length)
                throw new IOException($"Die Daten konnten nicht vollständig nach {target} kopiert werden ({Path.GetFileName(file)}).");
        }

        var kept = source;
        try
        {
            kept = Unique(source + "-verschoben");
            Directory.Move(source, kept);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { kept = source; } // still readable, the note says where the data is
        try
        {
            File.WriteAllText(Path.Combine(kept, NoticeFile),
                $"Die Daten des Berichtsheft Generators liegen seit {DateTime.Now:dd.MM.yyyy HH:mm} hier:\r\n{target}\r\n\r\n" +
                "Dieser Ordner ist nur noch eine alte Kopie und kann gelöscht werden, sobald dort alles da ist.\r\n");
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { }
        return kept;
    }

    private static void CopyDir(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)), overwrite: true);
    }

    private static string Unique(string path)
    {
        var p = path;
        for (var i = 2; Directory.Exists(p) || File.Exists(p); i++) p = $"{path}-{i}";
        return p;
    }

    private static string Norm(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
}
