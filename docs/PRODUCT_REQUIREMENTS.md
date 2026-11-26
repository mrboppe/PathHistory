# Product requirements

PathHistory helps users reuse folders and files opened or selected in other Windows desktop applications. The key workflow is saving or exporting in one app, opening a second app's file dialog, and selecting the recorded destination with Ctrl+Alt+P.

The first release targets Windows 11 at standard user integrity. Capture must exclude cancellation and preserve unknown outcomes. Accepted destinations and application writes are tracked as separate facts. A file event updates the file and its parent directory. The history and preferences are local and the default shortcut, clipboard policy, privacy exclusions, and retention are configurable.

The desktop UI provides overview, directories, files, a timeline of every use with its date and time, popular and trending folders over horizons from 30 minutes to 12 months, favorites, application history, statistics, settings and diagnostics. The launcher supports search, ranking, keyboard selection, and contextual dialog navigation. Shift+Win+V opens the same history as a Win+V style popup that pastes the chosen path. The tray owns background monitoring and explicit exit. User-level installation must preserve data on upgrades and offer a choice on uninstall.

Acceptance requires a separate-process fixture proving Open, Save, Select Folder, cancellation and navigation. Application-specific compatibility, network failure cases and steady-state performance need their own evidence. The [matrix](COMPATIBILITY_MATRIX.md) records tested scope.
