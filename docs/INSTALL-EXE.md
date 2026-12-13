# Build `Berichtsheft.exe` and hand it out

`Berichtsheft.exe` is one self-contained file: no installer, no .NET, no Python on the target PC.

## Build

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and internet on the first build.

```bash
tools/build-exe.sh                  # dist/win-x64/Berichtsheft.exe
tools/build-exe.sh win-x64 --zip    # + dist/Berichtsheft-win-x64.zip
tools/build-exe.sh all              # win-x64 and win-arm64
```

On Windows use PowerShell instead:

```powershell
.\tools\build-exe.ps1                # dist\win-x64\Berichtsheft.exe
.\tools\build-exe.ps1 win-x64 -Zip   # + dist\Berichtsheft-win-x64.zip
.\tools\build-exe.ps1 all            # win-x64 and win-arm64
# if scripts are blocked: powershell -ExecutionPolicy Bypass -File .\tools\build-exe.ps1
```

The bash script runs on Linux, macOS and (e.g. in Git Bash / WSL) Windows and produces Windows executables.

## Use

1. Put `Berichtsheft.exe` wherever you like (e.g. a folder in your documents) and double-click it. The program itself
   stays there; **the data always lives in `C:\BerichtsheftGenerator\data`** (database, templates, reports, logs), no
   matter where the `.exe` is. No admin rights are needed.
   Data of an older version is moved there automatically on the first start: a `data` folder next to the `.exe`, next to
   the `.exe` registered for *Mit Windows starten*, or in `%LOCALAPPDATA%\Berichtsheft\data`. The old folder is renamed to
   `data-verschoben` and can be deleted once everything is there. Data elsewhere is not found automatically – copy that
   `data` folder to `C:\BerichtsheftGenerator\data` by hand (with the program closed).
   If `C:\BerichtsheftGenerator` cannot be created (locked-down PC), the data stays next to the `.exe`, as before.
2. If SmartScreen warns ("Der Computer wurde durch Windows geschützt"): *More info* → *Run anyway* (the exe is unsigned).
3. Optional, in the settings: run in the notification area with **Strg+Umschalt+B**, start with Windows, reminders.

**Update:** quit the program (tray icon > *Beenden*) and replace `Berichtsheft.exe` with the new one (or start the new one
from anywhere) – the data in `C:\BerichtsheftGenerator\data` stays (*Mit Windows starten* follows the `.exe` you start). **Uninstall:** untick *Mit Windows starten* in the
settings (removes the autostart entry), then delete the `.exe` and `C:\BerichtsheftGenerator`. **Backup:** *Datei > Datensicherung erstellen*.

PDF export needs Microsoft Word or [LibreOffice](https://www.libreoffice.org) on the PC; without either, reports can only be saved as Word files.

## Technical overrides

There is no config file. If ever needed, `BH_*` environment variables override the defaults, for example
`BH_DATA_DIR` (other data folder instead of `C:\BerichtsheftGenerator\data`), `BH_LIBREOFFICE_PATH`, `BH_LOG_LEVEL`.

## Troubleshooting

| Symptom | Fix |
|---|---|
| The program "does nothing" after closing the window | With the tray enabled, closing only hides it – use the tray icon or Strg+Umschalt+B; *Beenden* quits. |
| Strg+Umschalt+B does not react | Another program uses that key combination; use the tray icon. |
| Logs | `C:\BerichtsheftGenerator\data\logs` |
