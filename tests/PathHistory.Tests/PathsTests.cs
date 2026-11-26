using PathHistory.Core;
using Xunit;

namespace PathHistory.Tests;

public sealed class PathsTests
{
    [Theory]
    [InlineData(@"x:\SWE\Göteborg\N-Data\40\..\109", @"X:\SWE\GÖTEBORG\N-DATA\109", false)]
    [InlineData(@"\\Server\Projects\Engineering\", @"\\SERVER\PROJECTS\ENGINEERING", true)]
    [InlineData(@"\\?\UNC\Server\Projects\Engineering", @"\\SERVER\PROJECTS\ENGINEERING", true)]
    [InlineData(@"\\?\C:\one\two.txt", @"C:\ONE\TWO.TXT", false)]
    [InlineData(@"C:\", @"C:\", false)]
    [InlineData(@"\\Server\Projects", @"\\SERVER\PROJECTS\", true)]
    public void NormalizesWindowsPaths(string raw, string key, bool unc)
    {
        Assert.True(WindowsPath.TryParse(raw, out var path));
        Assert.Equal(key, path.Key);
        Assert.Equal(unc, path.IsUnc);
    }

    [Theory]
    [InlineData(@"https://example.test/document")]
    [InlineData(@"C:relative.txt")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"\\server")]
    [InlineData(@"C:\Logs\CON.txt")]
    [InlineData(@"C:\..\file")]
    [InlineData(@"C:\file.txt:stream")]
    [InlineData(@"C:\project\*.txt")]
    public void RejectsNonFilesystemInputs(string raw) => Assert.False(WindowsPath.TryParse(raw, out _));

    [Fact]
    public void PreservesDisplayParentUnicodeAndLongPaths()
    {
        var dir = @"\\?\D:\" + string.Join('\\', Enumerable.Repeat("Ångström drawings", 40));
        Assert.True(WindowsPath.TryParse(dir + @"\Gångväg.dgn", out var path));
        Assert.Equal(dir, path.Parent);
        Assert.Equal("Gångväg.dgn", path.Name);
        Assert.Equal(".dgn", path.Extension);
    }

    [Fact]
    public void ExclusionsUseDirectoryBoundariesAndProcessIdentity()
    {
        var settings = new Preferences(IncludeNetwork: false, ExcludedApps: ["Excel.exe"],
            ExcludedDirectories: [@"c:\Private"]).Validate();
        Assert.False(settings.AllowsApplication("EXCEL", @"C:\Office\EXCEL.EXE"));
        Assert.True(settings.AllowsApplication("excelhelper", null));
        Assert.False(settings.AllowsPath(Parse(@"C:\Private\schema.xlsx")));
        Assert.True(settings.AllowsPath(Parse(@"C:\Private Preview\public.xlsx")));
        Assert.False(settings.AllowsPath(Parse(@"\\host\share\file.xlsx")));
    }

    [Fact]
    public void RankingAppliesExplicitWeightsDeterministically()
    {
        var now = new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero);
        var recent = new HistoryEntry(1, @"C:\Project\design.dgn", @"C:\Project", "design.dgn", ".dgn", LocationKind.File,
            "MicroStation", "Open", now.AddHours(-1), 40, false, false, Availability.Unknown, .8, false);
        var pinned = recent with { Pinned = true, LastAccess = now.AddDays(-30) };
        var weights = new RankingWeights();
        Assert.True(Ranking.Score(pinned, new(), weights, now) > Ranking.Score(recent, new(), weights, now));
        Assert.True(Ranking.Score(recent, new(ActiveApplication: "MICROSTATION", Extension: ".dgn", Project: @"C:\Project"), weights, now)
            > Ranking.Score(recent, new(), weights, now));
    }

    private static WindowsPath Parse(string value) =>
        WindowsPath.TryParse(value, out var path) ? path : throw new ArgumentException(value);
}
