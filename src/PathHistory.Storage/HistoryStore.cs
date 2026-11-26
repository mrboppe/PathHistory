using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PathHistory.Core;

namespace PathHistory.Storage;

public sealed partial class HistoryStore(string database, bool readOnly = false)
{
    private readonly string connectionString = new SqliteConnectionStringBuilder
        { DataSource = database, ForeignKeys = true, DefaultTimeout = 5, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate, Pooling = !readOnly }.ToString();
    private readonly object cacheGate = new();
    private long revision;
    private QueryCache? commonCache;
    private QueryCache? filteredCache;
    private sealed record QueryCache(HistoryQuery Filter, long Revision, HistoryEntry[] Entries);

    public void ReleaseSearchCache()
    {
        Interlocked.Increment(ref revision);
        Volatile.Write(ref commonCache, null);
        Volatile.Write(ref filteredCache, null);
    }

    private static readonly JsonSerializerOptions settingsJson = new(JsonSerializerDefaults.Web);

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        try { connection.Open(); Execute(connection, null, "PRAGMA trusted_schema=OFF"); return connection; }
        catch { connection.Dispose(); throw; }
    }

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(database))!);
        using var connection = Open();
        Scalar(connection, null, "PRAGMA journal_mode=WAL;");
        using var transaction = connection.BeginTransaction();
        var version = Convert.ToInt32(Scalar(connection, transaction, "PRAGMA user_version;"), CultureInfo.InvariantCulture);
        if (version > Schema.Version) throw new InvalidOperationException("This database needs a newer PathHistory version.");
        if (version == 0) Execute(connection, transaction, Schema.Initial);
        if (version < 2) Execute(connection, transaction, Schema.Availability);
        transaction.Commit();
    }

    public Preferences ReadSettings()
    {
        using var connection = Open();
        return Scalar(connection, null, "SELECT json FROM settings WHERE id=1") is string json
            ? (JsonSerializer.Deserialize<Preferences>(json, settingsJson) ?? new()).Validate()
            : new Preferences().Validate();
    }

    public Preferences SaveSettings(Preferences settings)
    {
        settings = settings.Validate();
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "INSERT INTO settings VALUES(1,$json) ON CONFLICT(id) DO UPDATE SET json=excluded.json",
            ("$json", JsonSerializer.Serialize(settings, settingsJson)));
        Cleanup(connection, transaction, settings, DateTimeOffset.UtcNow);
        transaction.Commit();
        ReleaseSearchCache();
        return settings;
    }

    public int Record(IEnumerable<Usage> events, Preferences settings, DateTimeOffset now)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var count = events.Count(usage => AddEvent(connection, transaction, usage, settings));
        Cleanup(connection, transaction, settings, now);
        transaction.Commit();
        ReleaseSearchCache();
        return count;
    }

    private static bool AddEvent(SqliteConnection connection, SqliteTransaction transaction, Usage usage, Preferences settings)
    {
        if (usage.EventId == Guid.Empty || !Enum.IsDefined(usage.Kind) || !Enum.IsDefined(usage.Availability)
            || !double.IsFinite(usage.Confidence) || usage.Confidence < settings.MinimumConfidence || usage.Confidence > 1
            || !WindowsPath.TryParse(usage.Path, out var path) || !settings.AllowsPath(path)
            || (!settings.IncludeNetwork && usage.Network == true)
            || !settings.AllowsApplication(usage.Application ?? "", usage.Executable)
            || string.IsNullOrWhiteSpace(usage.Operation) || string.IsNullOrWhiteSpace(usage.Method)
            || usage.Operation.Length > 80 || usage.Method.Length > 160 || usage.Title?.Length > 512
            || usage.Application?.Length > 256 || usage.Executable?.Length > 32767) return false;
        if (Scalar(connection, transaction, "SELECT id FROM events WHERE id=$id", ("$id", usage.EventId.ToString())) is string) return false;
        var location = LocationId(connection, transaction, path, usage.Kind);
        long? parent = usage.Kind == LocationKind.File && WindowsPath.TryParse(path.Parent, out var directory)
            && settings.AllowsPath(directory) ? LocationId(connection, transaction, directory, LocationKind.Directory) : null;
        object? application = null;
        if (!string.IsNullOrWhiteSpace(usage.Application))
            application = Scalar(connection, transaction, """
                INSERT INTO applications(name,executable,app_key) VALUES($name,$exe,$key)
                ON CONFLICT(app_key) DO UPDATE SET name=excluded.name RETURNING id
                """, ("$name", usage.Application), ("$exe", usage.Executable), ("$key", (usage.Executable ?? usage.Application).ToUpperInvariant()));
        Execute(connection, transaction, """
            INSERT INTO events VALUES($id,$location,$parent,$app,$pid,$title,$operation,$at,$method,$confidence,$availability,$network,$written)
            """, ("$id", usage.EventId.ToString()), ("$location", location), ("$parent", parent), ("$app", application),
            ("$pid", usage.ProcessId), ("$title", usage.Title), ("$operation", usage.Operation), ("$at", usage.At.ToUnixTimeMilliseconds()),
            ("$method", usage.Method), ("$confidence", usage.Confidence), ("$availability", (int)usage.Availability),
            ("$network", usage.Network), ("$written", usage.Written));
        return true;
    }

    private static long LocationId(SqliteConnection connection, SqliteTransaction transaction, WindowsPath path, LocationKind kind) =>
        (long)Scalar(connection, transaction, """
            INSERT INTO locations(path,path_key,parent,name,extension,kind) VALUES($path,$key,$parent,$name,$ext,$kind)
            ON CONFLICT(path_key,kind) DO UPDATE SET path=excluded.path,parent=excluded.parent,name=excluded.name RETURNING id
            """, ("$path", path.Display), ("$key", path.Key), ("$parent", path.Parent), ("$name", path.Name),
            ("$ext", kind == LocationKind.File ? path.Extension : ""), ("$kind", (int)kind))!;

    public void Purge(Preferences settings, DateTimeOffset now)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Cleanup(connection, transaction, settings, now);
        transaction.Commit();
        ReleaseSearchCache();
    }

    private static void Cleanup(SqliteConnection connection, SqliteTransaction transaction, Preferences settings, DateTimeOffset now)
    {
        Execute(connection, transaction, """
            DELETE FROM events WHERE at < $cutoff;
            DELETE FROM events WHERE id IN(SELECT id FROM events ORDER BY at DESC,id LIMIT -1 OFFSET $maximum);
            DELETE FROM locations WHERE pinned=0 AND favorite=0
              AND NOT EXISTS(SELECT 1 FROM events WHERE location_id=locations.id)
              AND NOT EXISTS(SELECT 1 FROM events WHERE parent_id=locations.id)
              AND NOT EXISTS(SELECT 1 FROM collection_locations WHERE location_id=locations.id);
            DELETE FROM applications WHERE NOT EXISTS(SELECT 1 FROM events WHERE app_id=applications.id);
            """, ("$cutoff", now.AddDays(-settings.RetentionDays).ToUnixTimeMilliseconds()), ("$maximum", settings.MaxEvents));
    }

    public HistoryEntry[] Query(HistoryQuery query, RankingWeights weights, DateTimeOffset now, int cacheRows = 25000)
    {
        if (query.Search is null || query.Search.Length > 512 || query.Limit is < 1 or > 1000
            || !Enum.IsDefined(query.Order) || (query.Kind is { } kind && !Enum.IsDefined(kind)))
            throw new ArgumentException("Invalid history filters.");
        var filter = new HistoryQuery(Application: query.Application, Operation: query.Operation, Collection: query.Collection);
        var search = query.Search.Trim();
        var entries = ReadCached(filter, cacheRows).Where(entry =>
            (!query.Kind.HasValue || entry.Kind == query.Kind.Value)
            && (!query.Favorites || entry.Favorite || entry.Pinned)
            && (search.Length == 0 || entry.Path.Contains(search, StringComparison.OrdinalIgnoreCase)
                || entry.Application?.Contains(search, StringComparison.OrdinalIgnoreCase) == true));
        Func<HistoryEntry, IComparable?> sort = query.Order switch
        {
            HistoryOrder.Name => entry => entry.Name.ToUpperInvariant(),
            HistoryOrder.Recent => entry => entry.LastAccess,
            HistoryOrder.Frequency => entry => entry.Uses,
            HistoryOrder.Application => entry => entry.Application?.ToUpperInvariant(),
            HistoryOrder.Operation => entry => entry.Operation.ToUpperInvariant(),
            HistoryOrder.Availability => entry => entry.Availability,
            HistoryOrder.Confidence => entry => entry.Confidence,
            _ => entry => Ranking.Score(entry, query, weights, now)
        };
        return (query.Ascending ? entries.OrderBy(sort) : entries.OrderByDescending(sort))
            .ThenByDescending(entry => entry.LastAccess).ThenBy(entry => entry.Id).Take(query.Limit).ToArray();
    }

    private HistoryEntry[] ReadCached(HistoryQuery filter, int cacheRows)
    {
        if (cacheRows <= 0) return ReadQuery(filter);
        var common = filter.Application is null && filter.Operation is null && filter.Collection is null;
        lock (cacheGate)
        {
            var watermark = Volatile.Read(ref revision);
            var cached = common ? Volatile.Read(ref commonCache) : Volatile.Read(ref filteredCache);
            if (cached is not null && cached.Revision == watermark && cached.Filter == filter && cached.Entries.Length <= cacheRows)
                return cached.Entries;
            var entries = ReadQuery(filter);
            if (entries.Length <= cacheRows && watermark == Volatile.Read(ref revision))
            {
                var snapshot = new QueryCache(filter, watermark, entries);
                if (common) Volatile.Write(ref commonCache, snapshot);
                else Volatile.Write(ref filteredCache, snapshot);
            }
            return entries;
        }
    }

    private HistoryEntry[] ReadQuery(HistoryQuery filter)
    {
        using var connection = Open();
        using var command = Command(connection, null, """
            WITH matching_app AS (SELECT id FROM applications WHERE name=$app COLLATE NOCASE)
            SELECT l.id,l.path,l.parent,l.name,l.extension,l.kind,a.name,COALESCE(e.operation,''),e.at,
                (SELECT COUNT(*) FROM events f WHERE f.location_id=l.id
                    AND ($app IS NULL OR f.app_id IN matching_app) AND ($operation IS NULL OR f.operation=$operation COLLATE NOCASE))
                + (SELECT COUNT(*) FROM events f WHERE f.parent_id=l.id
                    AND ($app IS NULL OR f.app_id IN matching_app) AND ($operation IS NULL OR f.operation=$operation COLLATE NOCASE)),
                l.pinned,l.favorite,COALESCE(CASE WHEN e.at IS NULL OR v.checked_at>=e.at THEN v.status END,
                    CASE WHEN e.location_id=l.id THEN e.availability END,0),e.confidence,e.network
            FROM locations l
            LEFT JOIN events e ON e.rowid=(
                SELECT f.rowid FROM events f WHERE (f.location_id=l.id OR f.parent_id=l.id)
                    AND ($app IS NULL OR f.app_id IN matching_app) AND ($operation IS NULL OR f.operation=$operation COLLATE NOCASE)
                ORDER BY f.at DESC,f.id DESC LIMIT 1
            )
            LEFT JOIN applications a ON a.id=e.app_id
            LEFT JOIN location_checks v ON v.location_id=l.id
            WHERE ($app IS NULL AND $operation IS NULL OR e.id IS NOT NULL)
              AND ($collection IS NULL OR EXISTS(SELECT 1 FROM collection_locations WHERE collection_id=$collection AND location_id=l.id));
            """, ("$app", filter.Application), ("$operation", filter.Operation), ("$collection", filter.Collection));
        using var reader = command.ExecuteReader();
        var entries = new List<HistoryEntry>();
        while (reader.Read()) entries.Add(ReadLocation(reader));
        return entries.ToArray();
    }

    public HistoryEntry? Find(long id)
    {
        using var connection = Open();
        using var command = Command(connection, null, """
            SELECT l.id,l.path,l.parent,l.name,l.extension,l.kind,NULL,'',NULL,0,l.pinned,l.favorite,0,NULL,NULL
            FROM locations l WHERE id=$id
            """, ("$id", id));
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadLocation(reader) : null;
    }

    private static HistoryEntry ReadLocation(SqliteDataReader reader) => new(reader.GetInt64(0), reader.GetString(1),
        String(reader, 2), reader.GetString(3), reader.GetString(4), (LocationKind)reader.GetInt32(5), String(reader, 6),
        reader.GetString(7), reader.IsDBNull(8) ? null : DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(8)), reader.GetInt64(9),
        reader.GetBoolean(10), reader.GetBoolean(11), (Availability)reader.GetInt32(12),
        reader.IsDBNull(13) ? null : reader.GetDouble(13), Bool(reader, 14));

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Key, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (key, value) in parameters) command.Parameters.AddWithValue(key, value ?? DBNull.Value);
        return command;
    }

    private static int Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string, object?)[] parameters)
    {
        using var command = Command(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string, object?)[] parameters)
    {
        using var command = Command(connection, transaction, sql, parameters);
        return command.ExecuteScalar();
    }

    private static string? String(SqliteDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
    private static bool? Bool(SqliteDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetBoolean(index);
}
