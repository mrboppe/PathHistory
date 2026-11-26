# Test plan

**.\scripts\Build.ps1 -RunTests** builds checked-in .NET and npm dependencies, type-checks the UI, and runs the xUnit and Vitest suites. They cover Windows path identity, duplicate prevention, event aggregation, retention, Unicode filters, exclusions, confidence, backup/import, availability, settings validation paths, launcher search and keyboard selection, and IPC. They also cover recent-items matching (exact, appended extension, newest-in-folder fallback), shortcut parsing including Win combinations, timeline order and filters, trend horizons from 30 minutes to a year, time formatting and the history popup.

**.\scripts\DialogSmoke.ps1** runs in an unlocked Windows session. The driver starts its own WPF fixture processes and verifies detection, accepted Open/Save/folder paths, cancellation and verified address navigation without confirmation. It uses generated temporary files. **DialogFixture** also exposes legacy, multiselect, invalid name and unreachable network cases for exploratory testing.

For Brave Save As regression testing, pass an installed Brave executable to the same runner. It uses a fresh browser profile and a generated ZIP, verifies the file and parent records in a separate database, and checks that Cancel records nothing.

    dotnet run --project tools/DialogSmoke -- --brave "C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe"

Manual acceptance sequence:

1. Install from a fresh standard user profile. Confirm the Start menu entry, optional desktop icon, tray indicator and optional startup.
2. Capture a folder and an Open/Save path in the fixture. Cancel a different dialog and verify no new history row. Restart and inspect the previous paths.
3. Press the hotkey in a supported dialog. Verify folder navigation and the original application prompt state. Repeat after moving focus or closing the target.
4. Pause, resume and enable private mode. Confirm exclusions and clipboard settings using dedicated test paths.
5. Check unavailable UNC/mapped paths and compare local search latency. Reproduce both keyboard and pointer accept and cancel flows. Enter acceptance must be recorded with the method "Windows recent-items record + dialog close", and Escape must record nothing.
6. Press Shift+Win+V in Notepad. Confirm the popup opens at the caret and the Start menu stays closed. Enter must paste the newest path. Repeat in a file dialog, where Enter navigates instead.
7. Run the MicroStation export and Excel Save As workflow and record each app version, dialog type, result and caveat. Repeat for the other products in the matrix as available.
8. Upgrade, uninstall with retention, reinstall and exercise optional data removal from a test profile. Check Windows 10, ARM64 and mixed DPI separately.
