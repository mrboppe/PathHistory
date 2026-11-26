# Architecture

| Project | Responsibility |
| --- | --- |
| Core | Immutable settings, history records, Windows path identity, ranking and filters |
| Windows | WinEvent hook, scoped UIA, dialog-session evidence, Shell/Explorer and filesystem adapters |
| Storage | SQLite migrations, transactional event and location writes, history queries, retention and interchange |
| Application | Bounded capture pipeline, privacy decisions, local availability checks, sanitized diagnostic buffer |
| Contracts | Versioned envelopes, typed command payloads and view status |
| Desktop | WPF lifetime, tray, shortcut, browser content, Windows commands and native file pickers |
| UI | Strict TypeScript, React, Vite, Tailwind and Lucide with a shadcn/ui button primitive |

Window events from the Windows message loop enqueue bounded work. The UIA MTA detects the dialog and attaches observers to the identified control subtree. At dialog close, an accept signal is correlated with its nearby candidate snapshot. A recent popup owned by the dialog invalidates this inference. Unless Cancel was invoked, a thread-pool task then checks the Windows file-dialog recent-items record, with a timeout and one retry. If the record changed during the session and matches a candidate, that confirms Enter, double-click and slowly validated acceptances, and it supplies the final filename. The application channel applies privacy rules before writing to SQLite on a background thread.

Two global shortcuts open the same launcher window. The launcher shortcut (Ctrl+Alt+P) centers a ranked search. The history popup shortcut (Shift+Win+V) places a compact, recent-first list at the text caret or pointer, and Enter pastes into the remembered window, as Win+V does. Each shortcut tries RegisterHotKey first. A Win combination that Windows reserves falls back to a dedicated low-level hook thread that matches only that chord.

The Timeline view reads usage events newest first. The Popular & trending view aggregates folder use per horizon from 30 minutes to 12 months: folder selections plus files used inside each folder. It compares the window with the three windows before it. Both are read-only queries over the events table, with no schema change.

The launcher stores the foreground HWND, PID and thread before opening. Navigation revalidates the window and adapter, restores focus, switches to the Shell address editor, checks its control identity, sets its value through UIA and verifies the breadcrumb after commit. Filenames can be inserted separately through UIA without submitting them.

The UI is hosted from bundled assets at https://pathhistory.local/index.html. Each window communicates through WebView2 messages only. No cloud, localhost service or third-party process plugin is required.
