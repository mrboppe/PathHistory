# Roadmap

## Implemented

- Standalone DialogInspector and native WPF/WinForms fixture.
- Out-of-process detection, confidence scoring, history, SQLite migrations and backups.
- WPF tray host, global hotkey registration, WebView2 bridge, main views and quick launcher.
- Guarded Shell address navigation, filename insertion, Explorer, clipboard and sanitized diagnostics.
- Windows build and distribution scripts with a per-user NSIS installer.

## Validation and expansion

- Run the full installer lifecycle in a disposable Windows profile and confirm hotkey-to-launcher activation in the signed release candidate.
- Verify the MicroStation-to-Excel workflow. Expand to the app and dialog matrix using actual Windows interactions.
- Profile tray-only footprint, busy/unresponsive providers, search at retention limits and multi-monitor settings. Consider a restartable UIA worker if provider hangs are frequent.
- Test locale-independent operation identification, multi-selection, default extensions, legacy navigation and optional supplementary Shell evidence.
- Code-sign the release and build a native ARM64 package after x64 acceptance.
