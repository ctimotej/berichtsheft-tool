using System.Diagnostics;
using Berichtsheft.Core.Config;
using Microsoft.Win32;

namespace Berichtsheft.Desktop;

/// <summary>Keeps the program in one place: started from anywhere else (Downloads, a USB stick, an old folder), the
/// .exe copies itself to C:\BerichtsheftGenerator, creates the shortcuts and starts from there. A newer .exe started
/// this way updates the installed one. Old data folders are moved by <see cref="MigrateData"/> on the next start.</summary>
internal static class Installer
{
    private const string ShortcutName = "Berichtsheft Generator.lnk";
    /// <summary>Old data folder still to be taken over; a file, so it survives a start that is handed to a running instance.</summary>
    private static string PendingFile => Path.Combine(InstallLocation.Root, "data-uebernehmen-von.txt");

    /// <summary>Returns an exit code when the installed program took over (this process ends), null to run here.</summary>
    public static int? Run(string[] args)
    {
        if (!OperatingSystem.IsWindows() || args.Contains("--no-install")) return null;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BH_DATA_DIR"))) return null; // custom setup
#pragma warning disable IL3000 // intended: Location is empty exactly in the single-file .exe
        if (!string.IsNullOrEmpty(typeof(Installer).Assembly.Location)) return null;               // development build, not the single .exe
#pragma warning restore IL3000
        if (Environment.ProcessPath is not { } self) return null;
        var target = InstallLocation.ExePath;
        if (string.Equals(Path.GetFullPath(self), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return null;

        var installed = File.Exists(target);
        var update = !installed || IsNewer(self, target);
        if (update)
        {
            var text = installed
                ? $"Der Berichtsheft Generator wird auf Version {Program.Version} aktualisiert:\n{target}\n\nDeine Daten bleiben erhalten."
                : $"Der Berichtsheft Generator wird hier eingerichtet:\n{InstallLocation.Root}\n\nDort liegen ab jetzt Programm und Daten. " +
                  "Auf dem Desktop und im Startmenü gibt es danach die Verknüpfung „Berichtsheft Generator“. Diese Datei hier wird nicht mehr gebraucht.";
            if (MessageBox.Show(text, Ui.Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return 0;
            try
            {
                Directory.CreateDirectory(InstallLocation.Root);
                File.Copy(self, target, overwrite: true);
            }
            catch (IOException) when (installed)
            {
                MessageBox.Show("Der Berichtsheft Generator läuft noch und kann nicht aktualisiert werden.\n\n" +
                                "Bitte ihn zuerst beenden (Symbol im Infobereich: Rechtsklick > Beenden) und diese Datei dann noch einmal starten.",
                    Ui.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 0;
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show($"{InstallLocation.Root} konnte nicht angelegt werden:\n{exc.Message}\n\nDas Programm läuft deshalb von hier aus.",
                    Ui.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            CreateShortcuts(target);
            RepointAutostart(target);
        }

        // hand over: the old data folder next to this .exe is taken over by the installed program
        var oldData = Path.Combine(Path.GetDirectoryName(self)!, "data");
        if (DataMigration.HasDatabase(oldData) && !DataMigration.HasDatabase(InstallLocation.DataDir))
        {
            try { File.WriteAllText(PendingFile, oldData); } catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { }
        }
        var psi = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = InstallLocation.Root };
        foreach (var a in args.Where(a => a != "--no-install")) psi.ArgumentList.Add(a);
        Process.Start(psi);
        return 0;
    }

    /// <summary>Moves an old data folder to C:\BerichtsheftGenerator\data when there is no database there yet.
    /// Runs while this process holds the single-instance lock, so no other instance has the database open.</summary>
    public static void MigrateData(AppConfig cfg)
    {
        if (!cfg.DefaultDataDir) return;
        string? pending = null;
        try { if (File.Exists(PendingFile)) pending = File.ReadAllText(PendingFile).Trim(); } catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { }
        if (DataMigration.HasDatabase(cfg.DataDir)) { DeletePending(); return; }
        var candidates = new List<string?>
        {
            pending,
            Path.Combine(AppContext.BaseDirectory, "data"),
            InstallLocation.LegacyAppDataDir,
        };
        if (DataMigration.FindOldData(cfg.DataDir, candidates) is not { } old) return;
        try
        {
            var kept = DataMigration.Move(old, cfg.DataDir);
            DeletePending();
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

    private static void DeletePending()
    {
        try { File.Delete(PendingFile); } catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { }
    }

    private static bool IsNewer(string self, string installed)
    {
        var mine = ParseVersion(Program.Version);
        var theirs = ParseVersion(FileVersionInfo.GetVersionInfo(installed).ProductVersion);
        if (theirs == null || mine > theirs) return true;
        if (mine < theirs) return false;
        // same version number: a rebuilt .exe replaces an older build of it
        return File.GetLastWriteTimeUtc(self) > File.GetLastWriteTimeUtc(installed) && new FileInfo(self).Length != new FileInfo(installed).Length;
    }

    private static Version? ParseVersion(string? v) => Version.TryParse((v ?? "").Split('+', '-')[0], out var parsed) ? parsed : null;

    /// <summary>Desktop and start menu shortcut to the installed .exe (best effort: no shortcut is no reason to fail).</summary>
    private static void CreateShortcuts(string exe)
    {
        foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
        {
            try
            {
                var dir = Environment.GetFolderPath(folder);
                if (dir.Length == 0) continue;
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return;
                dynamic shell = Activator.CreateInstance(type)!;
                dynamic link = shell.CreateShortcut(Path.Combine(dir, ShortcutName));
                link.TargetPath = exe;
                link.WorkingDirectory = Path.GetDirectoryName(exe);
                link.IconLocation = exe + ",0";
                link.Description = Ui.Title;
                link.Save();
            }
            catch (Exception) { }
        }
    }

    /// <summary>"Mit Windows starten" pointed at the old .exe: let it start the installed one.</summary>
    private static void RepointAutostart(string exe)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Autostart.RunKey, true);
            if (key?.GetValue(Autostart.ValueName) != null) key.SetValue(Autostart.ValueName, $"\"{exe}\" --hidden");
        }
        catch (Exception) { }
    }
}
