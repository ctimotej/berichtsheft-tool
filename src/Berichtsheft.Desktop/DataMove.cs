using Berichtsheft.Core.Config;
using Microsoft.Win32;

namespace Berichtsheft.Desktop;

/// <summary>Moves the data of an older version to C:\BerichtsheftGenerator\data once. The .exe can stay wherever it is;
/// only the data has a fixed place.</summary>
internal static class DataMove
{
    /// <summary>Runs while this process holds the single-instance lock, so no other instance has the database open.
    /// Only when the data folder was chosen by the program (not BH_DATA_DIR) and has no database yet.</summary>
    public static void Run(AppConfig cfg)
    {
        if (!cfg.DefaultDataDir || DataMigration.HasDatabase(cfg.DataDir)) return;
        var candidates = new List<string?>
        {
            Path.Combine(AppContext.BaseDirectory, "data"),  // an updated .exe in the old folder
            AutostartDataDir(),                              // the .exe registered for "Mit Windows starten"
            DataLocation.LegacyAppDataDir,                   // fallback of older versions
        };
        if (DataMigration.FindOldData(cfg.DataDir, candidates) is not { } old) return;
        try
        {
            var kept = DataMigration.Move(old, cfg.DataDir);
            MessageBox.Show($"Deine Daten wurden übernommen und liegen jetzt hier:\n{cfg.DataDir}\n\n" +
                            $"Die alte Kopie liegt noch unter\n{kept}\nund kann gelöscht werden, wenn alles da ist.",
                Ui.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show($"Die bisherigen Daten aus\n{old}\nkonnten nicht nach {cfg.DataDir} übernommen werden:\n{exc.Message}\n\n" +
                            "Sie sind unverändert. Bitte das Programm beenden und den Ordner von Hand dorthin kopieren.",
                Ui.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>The data folder next to the .exe that "Mit Windows starten" points to (an older copy elsewhere).</summary>
    private static string? AutostartDataDir()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Autostart.RunKey);
            if (key?.GetValue(Autostart.ValueName) is not string cmd) return null;
            var exe = cmd.StartsWith('"') ? cmd[1..].Split('"')[0] : cmd.Split(' ')[0];
            return Path.GetDirectoryName(exe) is { Length: > 0 } dir ? Path.Combine(dir, "data") : null;
        }
        catch (Exception) { return null; }
    }
}
