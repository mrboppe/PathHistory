# Decisions

| Decision | Rationale |
| --- | --- |
| Out-of-context WinEvent plus managed Windows UIA | No injection or external packages for the first working adapter. The measured control IDs came from a real native fixture. |
| Scope candidate HWNDs and UIA event subscriptions | The application observes file dialog controls and avoids desktop-wide tree scans. Capture uses no keyboard hook. |
| Evidence score 0.8 for accept invocation plus close | External observers cannot see the caller's COM result. Ambiguous event sequences stay diagnostic-only. |
| Windows recent-items record as second evidence, score 0.9 | Enter, double-click, slow OnFileOk validation and answered overwrite prompts leave no button evidence. A MicroStation New file saved with Enter on a network share was lost this way. The common dialog writes the accepted item to OpenSavePidlMRU for both mouse and keyboard. A match requires a list change during the session and the dialog's own candidate. The recorded path also corrects an extension the application appended. |
| Narrow low-level keyboard hook only for Windows-reserved Win shortcuts | The requested Win+V style shortcut (Shift+Win+V) is registered by Windows, so RegisterHotKey fails with error 1409. RegisterHotKey is tried first. The hook runs on its own thread, matches only the configured chord and holds no key data. |
| Popup pastes with clipboard plus Ctrl+V into the remembered window | This mirrors Win+V. Focus and released modifiers are verified first, and a failure leaves the path on the clipboard with a tray notice. |
| Trends compare a window with the three windows before it | Expected use is scaled from the available earlier history. The score (uses − expected) / √(expected + 1) favours real increases over single uses. With less than half a window of earlier history, the report says so instead of showing false spikes. |
| Use Shell toolbar and address-editor IDs | The localized toolbar prefix is stripped and the remainder has to parse as a filesystem path. The edit control must be in the Shell address band. |
| Guard the address action by target identity and focus | A navigation shortcut cannot send Enter to a verified filename field or overwrite prompt. Failed verification leaves manual copy actions available. |
| Maintain original mapped-drive form by default | Lexical normalization and UNC selection are separate. Optional mapping resolution runs away from UI and storage queries. |
| Store events separately from locations | Each file event relates its parent through a foreign key. Aggregates derive from retained events. |
| Use NSIS for the installer | The portable compiler supports per-user deployment. The WebView2 Bootstrapper is shipped as a signed prerequisite. [NSIS license](https://nsis.sourceforge.io/License) |
