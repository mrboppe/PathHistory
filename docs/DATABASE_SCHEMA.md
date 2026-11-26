# Database schema

The local storage engine uses SQLite with foreign keys, WAL mode and a bounded busy timeout. Initialization creates schema version 1 and applies version 2 inside a transaction. Schema versions are recorded in both schema_versions and PRAGMA user_version.

| Table | Purpose |
| --- | --- |
| applications | Process names and optional executable paths |
| locations | Canonical path key, display path, parent text, name, extension, type, pin and favorite |
| events | Event UUID, location and parent links, observed application/process, operation, time, method, confidence, capture availability, network and write evidence |
| collections | Named user groups |
| collection_locations | Many-to-many saved membership |
| settings | JSON-encoded preferences and exclusions |
| location_checks | Last filesystem check status and time per location |

Unique constraints cover normalized path plus kind, event UUID, app key and memberships. Event indexes cover location, parent, application and timestamp. The same file event updates the directory's aggregated counts through the parent link. Retention removes old or excess events and prunes unreferenced locations, keeping pinned, favorite and collection locations.

SQLite backups are generated with the SQLite backup API. Backup imports open the selected database read-only, check its version and integrity, and merge history. JSON archives preserve usage IDs and saved locations. Exclusions and confidence limits apply to imported events. CSV supports interchange and escapes formula-like values.
