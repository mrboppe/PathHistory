# PathHistory repository guidance

PathHistory is a local-first Windows desktop utility. Core owns data, lexical path normalization and ranking. Windows owns OS hooks, UI Automation and Shell interactions. Storage owns SQLite. Application connects confirmed observations to history. Desktop hosts WPF, WebView2 and native lifecycle. Contracts and UI contain the versioned bridge endpoints.

- Build and frontend tests: **.\scripts\Build.ps1 -RunTests**. This also runs the .NET suite when the local test project is present.
- Interactive Windows tests: **.\scripts\DialogSmoke.ps1** on an unlocked desktop. Run in a dedicated test session when possible.
- Portable ZIP: **.\scripts\Publish.ps1**. Optional NSIS packaging requires the local installer script and the Microsoft WebView2 Bootstrapper.
- Use nullable C#, TypeScript strict checking and checked-in dependency locks. Keep WinEvent callbacks lightweight and all UIA calls away from WPF's dispatcher.
- Prefer positive confirmation plus close. Keep unrelated, cancelled and ambiguous observations out of history. Leave write status unknown where it cannot be measured.
- Preserve the original foreground target. Never invoke an application's accept, overwrite or security prompts to navigate. Never inject DLLs, use elevation or collect general keyboard or clipboard content.
- The only keyboard hook is the fallback for Win shortcuts that Windows reserves (the default history popup is Shift+Win+V). Keep it on its own thread, matching configured chords only and storing nothing. Capture evidence is button invocation or the Windows recent-items record (OpenSavePidlMRU) matched to the dialog's own candidates, never keyboard observation.
- Route IPC through typed, versioned allowlisted commands. Keep WebView2 on the exact local document and avoid network features in frontend assets.
- Keep Windows fixture coverage and third-party verification separate. Update the architecture, compatibility and limitations documents when behavior changes.

Current status: Windows proof of concept, local SQLite history, desktop host, React views, build scripts and release packaging are implemented. Real application and Windows 10 validation are tracked in the compatibility matrix.
