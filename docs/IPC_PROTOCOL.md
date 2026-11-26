# WebView2 protocol, version 1

The only trusted document is https://pathhistory.local/index.html. Requests are JSON objects with **version**, **id**, **command** and object **payload**. IDs contain only ASCII letters, digits and hyphens. Replies repeat the version and ID and return **ok**, **result** or **error**. Events carry **version**, **event** and **value**. The frontend drops stale IDs and mismatched versions.

| Command | Payload and effect |
| --- | --- |
| ready, status | Empty object. Returns host state, monitoring and the registration status of both shortcuts (hotkey, popupHotkey). |
| query | Search, kind, app, operation, collection, favorites, sort direction and limit. Returns locations. |
| timeline | Search, kind, app and limit (1–2000). Returns usage events newest first with location ID and time. |
| trends | Horizon: thirtyMinutes, fourHours, day, week, month, quarter or year. Returns popular and trending folders, the comparison span and whether there is enough history to compare. |
| stats, collections | Empty object. Returns totals or collection identities. |
| pin, favorite | Location ID and desired boolean. |
| delete, clear | Bounded list of IDs or explicit confirmation. Main window. |
| createCollection, deleteCollection, membership | Group name or IDs and membership boolean. Main window. |
| action | Existing location ID and allowlisted action. Navigation and paste require the retained launcher context. Paste copies the path and sends Ctrl+V to the remembered window. |
| settings | Validated preferences. Main window. |
| diagnostics, integrity | Empty object. Main window. |
| import, export | Explicit format. Native file pickers. Main window. |
| closeLauncher | Empty object. Launcher. |

Events are **view**, **settings**, **changed** and **notice**. A view's **popup** flag marks the Win+V style history popup. The bridge limits message size, nesting, pending requests per window and frontend reply time. Native file-picker prompts use a longer timeout. Applications never supply executable arguments, native handles or command strings through this protocol.
