using Microsoft.Data.Sqlite;
using PathHistory.Core;
using PathHistory.Storage;
using Xunit;

namespace PathHistory.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "PathHistory-Test-" + Guid.NewGuid());
    private readonly Preferences settings = new Preferences().Validate();
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private readonly HistoryStore store;

    public StoreTests()
    {
        store = new HistoryStore(Path.Combine(directory, "history.db"));
        store.Initialize();
    }

    [Fact]
    public void MigrationsAreRepeatableAndDataPersists()
    {
        var usage = File(@"C:\Designs\road.dgn");
        Assert.Equal(1, store.Record([usage], settings, now));
        Assert.Equal(0, store.Record([usage], settings, now));
        Assert.Equal(1, store.Record([File(@"c:\designs\ROAD.dgn")], settings, now));

        var reopened = new HistoryStore(Path.Combine(directory, "history.db"));
        reopened.Initialize();
        Assert.Equal("ok", reopened.Integrity());
        Assert.Equal(2, reopened.Statistics().Locations);
        Assert.Equal(2, reopened.Statistics().Events);
        Assert.Equal(2, Assert.Single(reopened.Query(new(Kind: LocationKind.Directory), new(), now)).Uses);
        Assert.Equal(2, Assert.Single(reopened.Query(new(Kind: LocationKind.File), new(), now)).Uses);
    }

    [Fact]
    public void FiltersUnicodeByApplicationAndOperation()
    {
        store.Record([File(@"C:\GÖTEBORG\modell.dgn"), File(@"C:\Ordinary\budget.xlsx") with { Application = "Excel", Executable = @"C:\Office\EXCEL.EXE", Operation = "Save" }], settings, now);
        Assert.Single(store.Query(new("göteborg", LocationKind.File, "CAD", "Open"), new(), now));
        Assert.Empty(store.Query(new("göteborg", LocationKind.File, "Excel", "Open"), new(), now));
        Assert.Single(store.Query(new(Kind: LocationKind.Directory, Application: "Excel", Operation: "Save"), new(), now));
    }

    [Fact]
    public void RetentionKeepsBookmarkedDirectoriesAndDropsOldEvents()
    {
        store.Record([File(@"C:\Old\rail.dgn") with { At = now.AddDays(-10) }], settings, now);
        var folder = Assert.Single(store.Query(new(Kind: LocationKind.Directory), new(), now));
        store.SetFlag(folder.Id, favorite: false, value: true);
        store.Purge(settings with { RetentionDays = 3 }, now);
        Assert.Equal(0, store.Statistics().Events);
        var retained = Assert.Single(store.Query(new(Favorites: true), new(), now));
        Assert.True(retained.Pinned);
        Assert.Equal(0, retained.Uses);
    }

    [Fact]
    public void ConfidenceAndExclusionsPreventRecording()
    {
        var privacy = settings with { ExcludedApps = ["CAD"], ExcludedDirectories = [@"C:\Private"], IncludeNetwork = false };
        Assert.Equal(0, store.Record([File(@"C:\Project\layout.dgn"), File(@"C:\Private\budget.xlsx") with { Application = "Excel" },
            File(@"\\host\share\file.dgn") with { Application = "View" },
            File(@"C:\a\unconfirmed.dgn") with { Application = "View", Confidence = .2 }], privacy, now));
        Assert.Equal(0, store.Statistics().Locations);
    }

    [Fact]
    public void JsonArchiveAndBackupRestoreFavoritesAndCollectionsWithoutDuplicates()
    {
        store.Record([File(@"C:\Rail\corridor.dgn")], settings, now);
        var row = Assert.Single(store.Query(new(Kind: LocationKind.File), new(), now));
        store.SetFlag(row.Id, favorite: true, value: true);
        store.CreateCollection("Rail");
        store.CreateCollection("Empty collection");
        var collection = store.Collections().Single(x => x.Name == "Rail");
        store.SetMembership(collection.Id, row.Id, true);
        var backupPath = Path.Combine(directory, "backup.db");
        store.Backup(backupPath);
        var archive = HistoryStore.ReadBackup(backupPath);
        var exported = store.Export();
        Assert.Equal(exported.Events, archive.Events);
        Assert.Equal(exported.Collections, archive.Collections);
        Assert.Equal(0, store.Import(archive, settings));
        store.Clear();
        Assert.Empty(store.Query(new(), new(), now));
        Assert.Equal(1, store.Import(exported, settings));
        var restored = store.Collections().Single(x => x.Name == "Rail");
        Assert.True(Assert.Single(store.Query(new(Collection: restored.Id), new(), now)).Favorite);
        Assert.Contains(store.Collections(), x => x.Name == "Empty collection");
    }

    [Fact]
    public void DeleteAParentPreservesFileEvent()
    {
        store.Record([File(@"C:\Project\map.dgn")], settings, now);
        store.Delete([Assert.Single(store.Query(new(Kind: LocationKind.Directory), new(), now)).Id]);
        Assert.Empty(store.Query(new(Kind: LocationKind.Directory), new(), now));
        Assert.Single(store.Query(new(Kind: LocationKind.File), new(), now));
        Assert.Equal("ok", store.Integrity());
    }

    [Fact]
    public void AvailabilityIsUpdatedOnlyForAnExistingLocation()
    {
        var value = @"C:\Project\index.txt";
        store.SetAvailability(value, LocationKind.File, Availability.Missing, now);
        Assert.Empty(store.Query(new(), new(), now));
        store.Record([File(value)], settings, now);
        store.SetAvailability(value, LocationKind.File, Availability.Exists, now.AddMinutes(1));
        store.SetAvailability(value, LocationKind.File, Availability.Missing, now);
        Assert.Equal(Availability.Exists, Assert.Single(store.Query(new(Kind: LocationKind.File), new(), now)).Availability);
        Assert.Equal(Availability.Unknown, Assert.Single(store.Query(new(Kind: LocationKind.Directory), new(), now)).Availability);
    }

    [Fact]
    public void TimelineListsEveryUseNewestFirstWithFilters()
    {
        store.Record([File(@"C:\GÖTEBORG\modell.dgn") with { At = now.AddHours(-3) }, File(@"C:\GÖTEBORG\modell.dgn") with { At = now.AddHours(-1) },
            Folder(@"C:\Projects\Rail") with { At = now.AddMinutes(-5), Application = "Explorer", Executable = @"C:\Windows\explorer.exe" }], settings, now);
        var all = store.Timeline(new());
        Assert.Equal([now.AddMinutes(-5).ToUnixTimeMilliseconds(), now.AddHours(-1).ToUnixTimeMilliseconds(), now.AddHours(-3).ToUnixTimeMilliseconds()],
            all.Select(row => row.At.ToUnixTimeMilliseconds()));
        Assert.Equal(LocationKind.Directory, all[0].Kind);
        Assert.Equal(2, store.Timeline(new("göteborg")).Length);
        Assert.Equal(2, store.Timeline(new(Kind: LocationKind.File)).Length);
        Assert.Single(store.Timeline(new(Application: "explorer")));
        Assert.Single(store.Timeline(new(Limit: 1)));
        Assert.Throws<ArgumentException>(() => store.Timeline(new(Limit: 0)));
    }

    [Fact]
    public void TrendsRankPopularFoldersAndCompareWithEarlierUse()
    {
        var events = new List<Usage> { File(@"C:\Old\start.dgn") with { At = now.AddDays(-27) } };
        // A: three files this week and never before. B: steady earlier use, quiet this week. C: two folder picks this week.
        events.AddRange(Enumerable.Range(1, 3).Select(day => File($@"C:\Proj\A\sheet{day}.dgn") with { At = now.AddDays(-day) }));
        events.AddRange(Enumerable.Range(8, 6).Select(day => File($@"C:\Proj\B\model{day}.dgn") with { At = now.AddDays(-day) }));
        events.Add(File(@"C:\Proj\B\model.dgn") with { At = now.AddHours(-2) });
        events.AddRange([Folder(@"C:\Proj\C") with { At = now.AddDays(-2) }, Folder(@"C:\Proj\C") with { At = now.AddHours(-5) }]);
        store.Record(events, settings, now);

        var week = store.Trends(TrendHorizon.Week, now);
        Assert.True(week.Comparable);
        Assert.Equal(20, week.BaselineDays);
        Assert.Equal(6, week.Events);
        Assert.Equal([@"C:\Proj\A", @"C:\Proj\C", @"C:\Proj\B"], week.Popular.Select(folder => folder.Path));
        Assert.Equal([3L, 2, 1], week.Popular.Select(folder => folder.Uses));
        Assert.Equal(6 * 7 / 20.0, week.Popular[2].Expected!.Value, 6);
        Assert.Equal([@"C:\Proj\A", @"C:\Proj\C"], week.Trending.Select(folder => folder.Path));
        Assert.Equal(0, week.Trending[0].Expected);

        // Short horizons compare with the three windows before them: 12 hours for a 4-hour window.
        var hours = store.Trends(TrendHorizon.FourHours, now);
        Assert.True(hours.Comparable);
        Assert.Equal(0.5, hours.BaselineDays);
        Assert.Equal([@"C:\Proj\B"], hours.Popular.Select(folder => folder.Path));
        Assert.Equal(1, hours.Popular[0].Uses);
        Assert.Empty(hours.Trending);
        Assert.Empty(store.Trends(TrendHorizon.ThirtyMinutes, now).Popular);

        var fresh = new HistoryStore(Path.Combine(directory, "fresh.db"));
        fresh.Initialize();
        fresh.Record([File(@"C:\New\a.dgn") with { At = now.AddHours(-2) }, File(@"C:\New\b.dgn") with { At = now.AddHours(-1) }], settings, now);
        var early = fresh.Trends(TrendHorizon.Day, now);
        Assert.False(early.Comparable);
        Assert.Empty(early.Trending);
        Assert.Null(Assert.Single(early.Popular).Expected);
        Assert.Equal(2, early.Popular[0].Uses);
    }

    private Usage Folder(string path) => new(Guid.NewGuid(), path, LocationKind.Directory, "CAD", @"C:\CAD\CAD.exe",
        1234, null, "Folder", now, "test observation", .8);

    private Usage File(string path) => new(Guid.NewGuid(), path, LocationKind.File, "CAD", @"C:\CAD\CAD.exe",
        1234, null, "Open", now, "test observation", .8);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, true);
    }
}
