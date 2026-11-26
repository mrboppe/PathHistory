using PathHistory.Core;

namespace PathHistory.Storage;

public sealed partial class HistoryStore
{
    public UsageEvent[] Timeline(TimelineQuery query)
    {
        if (query.Search is null || query.Search.Length > 512 || query.Limit is < 1 or > 2000
            || (query.Kind is { } kind && !Enum.IsDefined(kind)) || query.Application?.Length > 256)
            throw new ArgumentException("Invalid timeline filters.");
        var search = query.Search.Trim();
        using var connection = Open();
        using var command = Command(connection, null, """
            SELECT e.id,l.id,l.path,l.name,l.kind,a.name,e.operation,e.at,l.pinned,l.favorite
            FROM events e JOIN locations l ON l.id=e.location_id LEFT JOIN applications a ON a.id=e.app_id
            WHERE ($kind IS NULL OR l.kind=$kind) AND ($app IS NULL OR a.name=$app COLLATE NOCASE)
            ORDER BY e.at DESC,e.id DESC
            """, ("$kind", query.Kind is { } filter ? (int)filter : (object?)null), ("$app", query.Application));
        using var reader = command.ExecuteReader();
        var events = new List<UsageEvent>();
        // Unicode-insensitive matching runs here because SQLite only folds ASCII case.
        while (events.Count < query.Limit && reader.Read())
        {
            var path = reader.GetString(2);
            var application = String(reader, 5);
            if (search.Length > 0 && !path.Contains(search, StringComparison.OrdinalIgnoreCase)
                && application?.Contains(search, StringComparison.OrdinalIgnoreCase) != true) continue;
            events.Add(new(reader.GetString(0), reader.GetInt64(1), path, reader.GetString(3), (LocationKind)reader.GetInt32(4),
                application, reader.GetString(6), DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(7)),
                reader.GetBoolean(8), reader.GetBoolean(9)));
        }
        return events.ToArray();
    }

    public static TimeSpan Length(TrendHorizon horizon) => horizon switch
    {
        TrendHorizon.ThirtyMinutes => TimeSpan.FromMinutes(30),
        TrendHorizon.FourHours => TimeSpan.FromHours(4),
        TrendHorizon.Day => TimeSpan.FromDays(1),
        TrendHorizon.Week => TimeSpan.FromDays(7),
        TrendHorizon.Month => TimeSpan.FromDays(30),
        TrendHorizon.Quarter => TimeSpan.FromDays(90),
        TrendHorizon.Year => TimeSpan.FromDays(365),
        _ => throw new ArgumentException("Unsupported time horizon.")
    };

    // Popular folders are ranked by use inside the window. Trending folders compare that use with the folder's
    // average for a window of the same length during the three windows before it.
    public TrendReport Trends(TrendHorizon horizon, DateTimeOffset now, int limit = 20)
    {
        var span = Length(horizon);
        var from = now - span;
        var baselineStart = now - 4 * span;
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var earliest = Scalar(connection, transaction, "SELECT MIN(at) FROM events") is long first
            ? DateTimeOffset.FromUnixTimeMilliseconds(first) : (DateTimeOffset?)null;
        var events = (long)Scalar(connection, transaction, "SELECT COUNT(*) FROM events WHERE at>=$from AND at<=$now",
            ("$from", from.ToUnixTimeMilliseconds()), ("$now", now.ToUnixTimeMilliseconds()))!;
        var baselineDays = earliest is { } start && start < from
            ? (from - (start > baselineStart ? start : baselineStart)).TotalDays : 0;
        // Less than half a window of earlier history would turn every folder into a false spike.
        var comparable = baselineDays >= span.TotalDays / 2;
        using var command = Command(connection, transaction, """
            WITH uses AS (
              SELECT CASE WHEN l.kind=0 THEN e.location_id ELSE e.parent_id END AS folder, e.at, e.app_id
              FROM events e JOIN locations l ON l.id=e.location_id
              WHERE e.at>=$baseline AND e.at<=$now
            )
            SELECT f.id,f.path,f.name,
              SUM(CASE WHEN u.at>=$from THEN 1 ELSE 0 END),
              SUM(CASE WHEN u.at<$from THEN 1 ELSE 0 END),
              MAX(u.at),
              COUNT(DISTINCT CASE WHEN u.at>=$from THEN u.app_id END),
              f.pinned,f.favorite
            FROM uses u JOIN locations f ON f.id=u.folder AND f.kind=0
            GROUP BY f.id
            """, ("$baseline", baselineStart.ToUnixTimeMilliseconds()), ("$from", from.ToUnixTimeMilliseconds()),
            ("$now", now.ToUnixTimeMilliseconds()));
        using var reader = command.ExecuteReader();
        var folders = new List<FolderTrend>();
        while (reader.Read())
        {
            var uses = reader.GetInt64(3);
            var previous = reader.GetInt64(4);
            double? expected = comparable ? previous * span.TotalDays / baselineDays : null;
            var score = expected is { } average ? (uses - average) / Math.Sqrt(average + 1) : 0;
            folders.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), uses, previous, expected, score,
                reader.IsDBNull(5) ? null : DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(5)),
                reader.GetInt64(6), reader.GetBoolean(7), reader.GetBoolean(8)));
        }
        var popular = folders.Where(folder => folder.Uses > 0).OrderByDescending(folder => folder.Uses)
            .ThenByDescending(folder => folder.LastAccess).ThenBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase).Take(limit).ToArray();
        var trending = comparable ? folders.Where(folder => folder.Uses >= 2 && folder.Score >= 1)
            .OrderByDescending(folder => folder.Score).ThenByDescending(folder => folder.Uses)
            .ThenByDescending(folder => folder.LastAccess).Take(limit).ToArray() : [];
        return new(horizon, from, now, Math.Round(baselineDays, 2), comparable, events, popular, trending);
    }
}
