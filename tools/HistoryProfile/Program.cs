using System.Diagnostics;
using Microsoft.Data.Sqlite;
using PathHistory.Core;
using PathHistory.Storage;

var root = Path.Combine(Path.GetTempPath(), "PathHistory-Profile-" + Guid.NewGuid());
try
{
    var store = new HistoryStore(Path.Combine(root, "sample.db"));
    store.Initialize();
    var now = DateTimeOffset.UtcNow;
    var settings = new Preferences().Validate();
    var events = Enumerable.Range(0, settings.MaxEvents).Select(i => new Usage(Guid.NewGuid(),
        $@"D:\Engineering\Project {i % 100:D3}\Segment {i % 7}\Sheet {i:D5}.dgn", LocationKind.File,
        i % 2 == 0 ? "DesignApp" : "ReviewApp", null, null, null, "Open", now.AddMinutes(-i),
        "Synthetic performance sample", .8));
    var prepare = Stopwatch.StartNew();
    store.Record(events, settings, now);
    Console.WriteLine($"{store.Statistics().Events:N0} events written in {prepare.Elapsed.TotalMilliseconds:N1} ms");
    var weights = settings.Ranking ?? new RankingWeights();
    Profile("Warm suggested history", new(Limit: 40));
    Profile("Warm partial path search", new("Project 042", Limit: 40));
    Profile("Warm application file search", new("Sheet", LocationKind.File, "DesignApp", Limit: 40));

    void Profile(string name, HistoryQuery query)
    {
        store.Query(query, weights, now);
        var timings = new double[20];
        for (var i = 0; i < timings.Length; i++)
        {
            var started = Stopwatch.GetTimestamp();
            store.Query(query, weights, now);
            timings[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        Array.Sort(timings);
        Console.WriteLine($"{name}: p50={timings[9]:F1} ms; p95={timings[18]:F1} ms");
    }
}
finally
{
    SqliteConnection.ClearAllPools();
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
