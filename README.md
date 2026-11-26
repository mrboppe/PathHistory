# PathHistory

PathHistory records filesystem locations selected in supported Windows file dialogs, whether you click the button or press Enter. Search them from the main window or press **Ctrl+Alt+P**. When the launcher is opened over a supported dialog, Enter navigates to the chosen folder. The file dialog stays open for you to finish the operation.

Press **Shift+Win+V** for the recent files and folders, as Win+V does for the clipboard. The list opens at the text cursor, newest first, with the time each path was last used. Enter pastes the path into the window you came from, or navigates when that window is a file dialog. Windows reserves this combination, so PathHistory takes it over with a narrow keyboard hook while it runs. Change or turn off the shortcut in Settings.

**Timeline** lists every use with its date and time. **Popular & trending** ranks the folders you use most and the folders you use more than usual, over 30 minutes, 4 hours, 24 hours, 7, 30 or 90 days, or 12 months.

## Run

- Run the x64 setup executable in [artifacts](artifacts), or extract the portable ZIP and launch **PathHistory.exe**.
- The installer is per-user and installs Microsoft Edge WebView2 Evergreen if it is missing. The portable build includes .NET 10 and uses the installed WebView2 Runtime.
- Use the system tray menu to open the launcher, pause monitoring, change settings, or exit.
- History is stored in **%LocalAppData%\PathHistory\history.db**. Settings include retention, exclusions and export. JSON and SQLite backups contain the paths in your history. The Diagnostics export omits paths, executable paths and window titles.

## Build and test

Install a stable .NET 10 or newer SDK, the .NET 10 Windows Desktop Runtime, Node.js 24 or newer, and WebView2 Evergreen. Development commands run in PowerShell from the repository root.

    .\scripts\Build.ps1 -RunTests
    .\scripts\DialogSmoke.ps1
    .\scripts\Publish.ps1

The interactive smoke test opens dedicated fixture dialogs. Use an unlocked Windows desktop. Run this separately from other UI automation. The inspector can also run on its own.

    dotnet run --project tools/DialogInspector -- --inspect
    dotnet run --project tools/DialogInspector -- --show-paths --navigate "C:\Users\Public\Documents"
    dotnet run --project tools/DialogFixture

**--show-paths** outputs live diagnostic paths and captions. Use it with test data. Release packaging accepts **-MakeNsis** and **-Bootstrapper** for NSIS 3.13 and the signed [Microsoft Evergreen WebView2 Bootstrapper](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section). The portable build needs neither tool at packaging time.

See the [compatibility matrix](docs/COMPATIBILITY_MATRIX.md), [known limitations](docs/KNOWN_LIMITATIONS.md), and [architecture](docs/ARCHITECTURE.md) for tested coverage and current constraints.
