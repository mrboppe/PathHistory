# Compatibility matrix

The separate-process DialogSmoke baseline passed on Windows 11 25H2 x64 (build 26200), en-US UI. The driver invoked the native dialog controls and compared observed paths with the caller's actual dialog return value. Navigation also verified the breadcrumb and then successfully cancelled the still-open dialog.

| Application or dialog | Detection | Capture | Navigation | Status |
| --- | --- | --- | --- | --- |
| WPF OpenFileDialog fixture | Observed | Sample file matched caller | Verified destination change, original dialog remained open | Verified in baseline smoke |
| WPF SaveFileDialog fixture | Observed | Explicit .txt destination matched caller | Uses the same adapter. Separate navigation test pending. | Capture verified |
| WPF OpenFolderDialog fixture | Observed | Current folder matched caller | Separate navigation test pending | Capture verified |
| WPF Open cancel | Observed | Cancel observed. No accepted path reported. | — | Verified in baseline smoke |
| Multiple selection | Fixture available | Generic quoted-name parser | — | Pending Windows validation |
| Legacy WinForms file dialog | Fixture available | Candidate adapter present | Legacy navigation requires manual paste | Pending Windows validation |
| Keyboard (Enter) acceptance of Open, Save and folder dialogs | Observed | Verified against the caller's result through the Windows recent-items record (0.9). Before this, all three were dropped as "Close without confirmation evidence". | — | Verified with fixture (IDOK without button invocation) |
| Escape cancellation | Observed | No history. The recent-items record is unchanged. | — | Verified with fixture |
| Save name typed without extension | Observed | Records the final name with the extension the dialog appended | — | Verified with fixture |
| Invalid filename, overwrite confirmation, Alt+F4, double-click acceptance | Fixtures or reproducible interactions | Only positive evidence can create history | — | Pending Windows validation |
| UNC, mapped/offline shares, OneDrive, synchronized SharePoint, removable drives | Lexical path tests | Live cases pending | Live cases pending | Partial |
| File Explorer, Notepad, Word, Excel, PowerPoint | — | — | — | Untested |
| MicroStation 2026 folder picker | Observed | A custom folder dialog on a DFS share was captured by button invocation | — | Seen in daily use (0.1.1) |
| MicroStation 2026 File > New | Observed | 0.1.1 lost a new DFS .dgn. Windows had recorded the accepted file, but there was no button evidence. 0.2.0 confirms it through the recent-items record. | — | Root cause reproduced with the fixture. Live retest pending. |
| OpenRail Designer, OpenRoads Designer, ProjectWise, AutoCAD, Civil 3D, Revit, QGIS | — | — | — | Untested |
| Brave Save As ZIP in the Windows Downloads folder | Observed | Accepted ZIP and parent saved to SQLite. Cancel left no history rows. | — | Verified with an isolated Brave profile (158.1.100.59) on Windows 11 |
| VS Code, Visual Studio, Adobe Acrobat, Chrome, Edge | — | — | — | Untested |
| Office Backstage, remote/virtual location IDs, elevated processes | Outside generic adapter scope | — | — | Unsupported by current adapter |
| Windows 10, Windows on Arm | — | — | — | Pending platform validation |

The WPF/WebView2 overview rendered on the Windows 11 development desktop. The interactive launcher shortcut check was interrupted. Launcher search, keyboard behavior and IPC have automated frontend coverage. The complete Excel/MicroStation workflow remains an acceptance test.

The x64 portable release initialized its database and stayed running in background mode with lazy WebView2. The installer was compiled. Install, upgrade and uninstall flows remain unverified.
