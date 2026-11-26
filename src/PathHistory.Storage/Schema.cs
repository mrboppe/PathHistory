namespace PathHistory.Storage;

internal static class Schema
{
    internal const int Version = 2;
    internal const string Availability = """
        CREATE TABLE location_checks (
          location_id INTEGER PRIMARY KEY REFERENCES locations ON DELETE CASCADE,
          status INTEGER NOT NULL, checked_at INTEGER NOT NULL
        );
        INSERT INTO schema_versions VALUES(2);
        PRAGMA user_version=2;
        """;

    internal const string Initial = """
        CREATE TABLE applications (
          id INTEGER PRIMARY KEY, name TEXT NOT NULL, executable TEXT, app_key TEXT NOT NULL UNIQUE
        );
        CREATE TABLE locations (
          id INTEGER PRIMARY KEY AUTOINCREMENT, path TEXT NOT NULL, path_key TEXT NOT NULL, parent TEXT,
          name TEXT NOT NULL, extension TEXT NOT NULL, kind INTEGER NOT NULL, pinned INTEGER NOT NULL DEFAULT 0,
          favorite INTEGER NOT NULL DEFAULT 0, UNIQUE(path_key,kind)
        );
        CREATE TABLE events (
          id TEXT PRIMARY KEY, location_id INTEGER NOT NULL REFERENCES locations ON DELETE CASCADE,
          parent_id INTEGER REFERENCES locations ON DELETE SET NULL,
          app_id INTEGER REFERENCES applications ON DELETE SET NULL, pid INTEGER, title TEXT,
          operation TEXT NOT NULL, at INTEGER NOT NULL, method TEXT NOT NULL, confidence REAL NOT NULL,
          availability INTEGER NOT NULL, network INTEGER, written INTEGER
        );
        CREATE INDEX events_location ON events(location_id,at DESC);
        CREATE INDEX events_parent ON events(parent_id,at DESC);
        CREATE INDEX events_application ON events(app_id,at DESC);
        CREATE INDEX events_time ON events(at DESC);
        CREATE TABLE collections (id INTEGER PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE UNIQUE);
        CREATE TABLE collection_locations (
          collection_id INTEGER NOT NULL REFERENCES collections ON DELETE CASCADE,
          location_id INTEGER NOT NULL REFERENCES locations ON DELETE CASCADE,
          PRIMARY KEY(collection_id,location_id)
        );
        CREATE INDEX collection_membership ON collection_locations(location_id);
        CREATE TABLE settings (id INTEGER PRIMARY KEY CHECK(id=1), json TEXT NOT NULL);
        CREATE TABLE schema_versions (version INTEGER PRIMARY KEY);
        INSERT INTO schema_versions VALUES (1);
        PRAGMA user_version=1;
        """;
}
