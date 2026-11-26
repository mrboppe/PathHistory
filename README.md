# PathHistory

PathHistory helps you get back to files and folders you recently used in Windows. It remembers paths from supported **Open**, **Save As**, and **Select Folder** dialogs. Save a file in a project folder, then jump back to that folder the next time you open a file from another app.

| Shortcut | Default action |
| --- | --- |
| **Ctrl+Alt+P** | Search your file and folder history. In a supported file dialog, select a result and press **Enter** to jump to its folder. The dialog stays open for you to finish. |
| **Shift+Win+V** | Show recent paths, newest first. Press **Enter** to paste the selected path into the previous window or navigate to its folder in a supported file dialog. |

Both shortcuts are configurable. While PathHistory runs, the default **Shift+Win+V** shortcut takes over the Windows action normally assigned to that combination.

## Get started

Use Windows 11 x64 with a stable .NET SDK 10 or newer, the .NET 10 Windows Desktop Runtime, Node.js 24 or newer, and Microsoft Edge WebView2 Evergreen Runtime.

Clone the repository, then build and launch from PowerShell.

~~~powershell
git clone https://github.com/mrboppe/PathHistory.git
cd PathHistory
.\scripts\Build.ps1
.\src\PathHistory.Desktop\bin\Debug\net10.0-windows\PathHistory.exe
~~~

1. Open or save a file in a supported Windows dialog while PathHistory is running.
2. Open a file dialog in another app and press **Ctrl+Alt+P**.
3. Search for part of the filename or folder name, choose a result, and press **Enter**.

Use the system tray menu to open PathHistory, pause monitoring, or quit. In the main window, **Timeline** shows when each path was used. **Popular & trending** shows the folders you use frequently or more often than usual, across time ranges from 30 minutes to 12 months.

## Compatibility and privacy

Tests on Windows 11 x64 cover standard file dialogs, including keyboard confirmation and cancellation. Support varies by app, particularly for custom dialogs. Keyboard confirmation depends on Windows making a matching recent-item entry available. Windows 10 and Windows on Arm still need validation. [Compatibility matrix](docs/COMPATIBILITY_MATRIX.md) · [Known limitations](docs/KNOWN_LIMITATIONS.md)

By default, history is stored locally in `%LOCALAPPDATA%\PathHistory\history.db`. PathHistory sends no telemetry and does no cloud syncing. Settings let you exclude apps or folders, change retention, or enable private mode. History exports and backups include recorded paths. Diagnostics exports omit paths and window titles. [Security and privacy](docs/SECURITY.md)

## Test and package

Run the .NET and frontend tests from the repository root.

~~~powershell
.\scripts\Build.ps1 -RunTests
~~~

Run the interactive dialog smoke tests separately on an unlocked Windows desktop. The test driver opens its own fixture dialogs. [Test plan](docs/TEST_PLAN.md)

~~~powershell
.\scripts\DialogSmoke.ps1
~~~

<details>
<summary>Inspect a dialog manually</summary>

~~~powershell
dotnet run --project tools/DialogInspector -- --inspect
dotnet run --project tools/DialogInspector -- --show-paths --navigate "C:\Users\Public\Documents"
dotnet run --project tools/DialogFixture
~~~

Use `--show-paths` with test data because it prints live paths and window captions.

</details>

Build a portable Windows x64 ZIP.

~~~powershell
.\scripts\Publish.ps1
~~~

The ZIP is written to the local `artifacts/` directory. Extract it and run `PathHistory.exe`. The package includes the .NET runtime and uses the installed WebView2 Runtime.

To also build a per-user installer, supply NSIS 3.13 with `-MakeNsis` and the signed WebView2 bootstrapper with `-Bootstrapper`. If `makensis.exe` is on `PATH`, the script detects it and requires the bootstrapper. The installer installs WebView2 if needed. [Microsoft's WebView2 download page](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section)

## Project documentation

- [Architecture](docs/ARCHITECTURE.md)
- [Roadmap](docs/ROADMAP.md)
