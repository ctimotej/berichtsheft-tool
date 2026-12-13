using Berichtsheft.Core.Config;

namespace Berichtsheft.Tests.Config;

public sealed class DataMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bh-mig-" + Guid.NewGuid().ToString("N"));

    private string DataFolder(string name, DateTime? dbTime = null)
    {
        var dir = Path.Combine(_root, name, "data");
        Directory.CreateDirectory(Path.Combine(dir, "reports", "2026"));
        File.WriteAllText(Path.Combine(dir, DataMigration.DbFile), "db of " + name);
        File.WriteAllText(Path.Combine(dir, "reports", "2026", "KW40.docx"), "doc");
        if (dbTime is { } t) File.SetLastWriteTimeUtc(Path.Combine(dir, DataMigration.DbFile), t);
        return dir;
    }

    [Fact]
    public void FindOldData_takesTheMostRecentlyUsedDatabase_andNothingWhenTheTargetHasData()
    {
        var older = DataFolder("old", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var newer = DataFolder("appdata", new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        var target = Path.Combine(_root, "BerichtsheftGenerator", "data");
        Assert.Equal(newer, DataMigration.FindOldData(target, new[] { older, null, Path.Combine(_root, "missing"), newer }));

        var existing = DataFolder("BerichtsheftGenerator");
        Assert.Null(DataMigration.FindOldData(existing, new[] { older, newer }));
        Assert.Null(DataMigration.FindOldData(existing, new[] { existing })); // never itself
    }

    [Fact]
    public void Move_copiesEverything_andRenamesTheOldFolderWithANote()
    {
        var old = DataFolder("old");
        var target = Path.Combine(_root, "BerichtsheftGenerator", "data");
        var kept = DataMigration.Move(old, target);

        Assert.Equal("db of old", File.ReadAllText(Path.Combine(target, DataMigration.DbFile)));
        Assert.True(File.Exists(Path.Combine(target, "reports", "2026", "KW40.docx")));
        Assert.False(Directory.Exists(old));                       // not used by mistake any more
        Assert.Equal(old + "-verschoben", kept);
        Assert.Contains(target, File.ReadAllText(Path.Combine(kept, DataMigration.NoticeFile)));
        Assert.Throws<InvalidOperationException>(() => DataMigration.Move(DataFolder("again"), target)); // never overwrites data
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }
}
