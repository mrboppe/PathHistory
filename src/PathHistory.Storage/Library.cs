using Microsoft.Data.Sqlite;
using PathHistory.Core;

namespace PathHistory.Storage;

public sealed partial class HistoryStore
{
    public void SetAvailability(string value, LocationKind kind, Availability status, DateTimeOffset checkedAt)
    {
        if (!WindowsPath.TryParse(value, out var path)) return;
        using var connection = Open();
        Execute(connection, null, """
            INSERT INTO location_checks(location_id,status,checked_at)
            SELECT id,$status,$at FROM locations WHERE path_key=$key AND kind=$kind
            ON CONFLICT(location_id) DO UPDATE SET status=excluded.status,checked_at=excluded.checked_at
            WHERE excluded.checked_at>=location_checks.checked_at
            """, ("$status", (int)status), ("$at", checkedAt.ToUnixTimeMilliseconds()), ("$key", path.Key), ("$kind", (int)kind));
        ReleaseSearchCache();
    }

    public void SetFlag(long id, bool favorite, bool value)
    {
        using var connection = Open();
        Execute(connection, null, favorite ? "UPDATE locations SET favorite=$value WHERE id=$id"
            : "UPDATE locations SET pinned=$value WHERE id=$id", ("$value", value), ("$id", id));
        ReleaseSearchCache();
    }

    public void Delete(long[] ids)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        foreach (var id in ids.Distinct())
            Execute(connection, transaction, "DELETE FROM locations WHERE id=$id", ("$id", id));
        transaction.Commit();
        ReleaseSearchCache();
    }

    public void Clear()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "DELETE FROM locations; DELETE FROM applications; DELETE FROM collections;");
        transaction.Commit();
        Execute(connection, null, "PRAGMA wal_checkpoint(TRUNCATE);");
        ReleaseSearchCache();
    }

    public LibraryStats Statistics()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        long Count(string sql) => (long)Scalar(connection, transaction, sql)!;
        var locations = Count("SELECT COUNT(*) FROM locations");
        var files = Count("SELECT COUNT(*) FROM locations WHERE kind=1");
        var events = Count("SELECT COUNT(*) FROM events");
        using var command = Command(connection, transaction, """
            SELECT a.name,COUNT(*) AS uses FROM events e JOIN applications a ON e.app_id=a.id
            GROUP BY a.name COLLATE NOCASE ORDER BY uses DESC,a.name
            """);
        using var reader = command.ExecuteReader();
        var applications = new List<ApplicationCount>();
        while (reader.Read()) applications.Add(new(reader.GetString(0), reader.GetInt64(1)));
        return new(locations, files, locations - files, events, applications.ToArray());
    }

    public Collection[] Collections()
    {
        using var connection = Open();
        using var command = Command(connection, null, "SELECT id,name FROM collections ORDER BY name");
        using var reader = command.ExecuteReader();
        var collections = new List<Collection>();
        while (reader.Read()) collections.Add(new(reader.GetInt64(0), reader.GetString(1)));
        return collections.ToArray();
    }

    public void CreateCollection(string name)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        CollectionId(connection, transaction, name);
        transaction.Commit();
    }

    private static long CollectionId(SqliteConnection connection, SqliteTransaction transaction, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl)) throw new ArgumentException("Enter a collection name up to 80 characters.");
        return (long)Scalar(connection, transaction, """
            INSERT INTO collections(name) VALUES($name) ON CONFLICT(name) DO UPDATE SET name=collections.name RETURNING id
            """, ("$name", name.Trim()))!;
    }

    public void SetMembership(long collection, long location, bool add)
    {
        using var connection = Open();
        Execute(connection, null, add ? "INSERT OR IGNORE INTO collection_locations VALUES($collection,$location)"
            : "DELETE FROM collection_locations WHERE collection_id=$collection AND location_id=$location",
            ("$collection", collection), ("$location", location));
        ReleaseSearchCache();
    }

    public void DeleteCollection(long id)
    {
        using var connection = Open();
        Execute(connection, null, "DELETE FROM collections WHERE id=$id", ("$id", id));
        ReleaseSearchCache();
    }

    public HistoryArchive Export()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var events = new List<Usage>();
        using (var command = Command(connection, transaction, """
            SELECT e.id,l.path,l.kind,a.name,a.executable,e.pid,e.title,e.operation,e.at,e.method,e.confidence,e.availability,e.network,e.written
            FROM events e JOIN locations l ON e.location_id=l.id LEFT JOIN applications a ON e.app_id=a.id ORDER BY e.at,e.id
            """))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                events.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), (LocationKind)reader.GetInt32(2),
                    String(reader, 3), String(reader, 4), reader.IsDBNull(5) ? null : reader.GetInt32(5), String(reader, 6),
                    reader.GetString(7), DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(8)), reader.GetString(9),
                    reader.GetDouble(10), (Availability)reader.GetInt32(11), Bool(reader, 12), Bool(reader, 13)));
        var memberships = new Dictionary<long, List<string>>();
        using (var command = Command(connection, transaction, """
            SELECT cl.location_id,c.name FROM collection_locations cl JOIN collections c ON c.id=cl.collection_id
            """))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                if (!memberships.TryGetValue(reader.GetInt64(0), out var names)) memberships[reader.GetInt64(0)] = names = [];
                names.Add(reader.GetString(1));
            }
        var locations = new List<SavedLocation>();
        using (var command = Command(connection, transaction, "SELECT id,path,kind,pinned,favorite FROM locations"))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                if (reader.GetBoolean(3) || reader.GetBoolean(4) || memberships.ContainsKey(reader.GetInt64(0)))
                    locations.Add(new(reader.GetString(1), (LocationKind)reader.GetInt32(2), reader.GetBoolean(3),
                        reader.GetBoolean(4), memberships.GetValueOrDefault(reader.GetInt64(0))?.ToArray() ?? []));
        using var collectionCommand = Command(connection, transaction, "SELECT name FROM collections ORDER BY name");
        using var collectionReader = collectionCommand.ExecuteReader();
        var collections = new List<string>();
        while (collectionReader.Read()) collections.Add(collectionReader.GetString(0));
        return new(1, events.ToArray(), locations.ToArray(), collections.ToArray());
    }

    public int Import(HistoryArchive archive, Preferences settings)
    {
        if (archive.Version != 1 || archive.Events is null || archive.Locations is null || archive.Collections is null
            || archive.Events.Length > 200000 || archive.Locations.Length > 400000 || archive.Collections.Length > 1000)
            throw new ArgumentException("Unsupported or oversized history archive.");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        foreach (var name in archive.Collections) CollectionId(connection, transaction, name);
        var count = archive.Events.Count(usage => usage is not null && AddEvent(connection, transaction, usage, settings));
        foreach (var saved in archive.Locations)
        {
            if (saved is null || !Enum.IsDefined(saved.Kind) || !WindowsPath.TryParse(saved.Path, out var path) || !settings.AllowsPath(path)) continue;
            var id = LocationId(connection, transaction, path, saved.Kind);
            Execute(connection, transaction, "UPDATE locations SET pinned=max(pinned,$pin),favorite=max(favorite,$fav) WHERE id=$id",
                ("$pin", saved.Pinned), ("$fav", saved.Favorite), ("$id", id));
            foreach (var name in (saved.Collections ?? []).Take(1000))
                Execute(connection, transaction, "INSERT OR IGNORE INTO collection_locations VALUES($collection,$id)",
                    ("$collection", CollectionId(connection, transaction, name)), ("$id", id));
        }
        Cleanup(connection, transaction, settings, DateTimeOffset.UtcNow);
        transaction.Commit();
        ReleaseSearchCache();
        return count;
    }

    public string Integrity()
    {
        using var connection = Open();
        return Scalar(connection, null, "PRAGMA integrity_check") as string ?? "Unknown";
    }

    public static HistoryArchive ReadBackup(string path)
    {
        var source = new HistoryStore(path, readOnly: true);
        using var connection = source.Open();
        if (Scalar(connection, null, "PRAGMA user_version") is not long version || version is < 1 or > Schema.Version || source.Integrity() != "ok")
            throw new ArgumentException("The backup is damaged or uses an unsupported schema.");
        return source.Export();
    }

    public void Backup(string destination)
    {
        using var source = Open();
        using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destination, Pooling = false }.ToString());
        target.Open();
        source.BackupDatabase(target);
    }
}
