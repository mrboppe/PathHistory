namespace PathHistory.Core;

public enum LocationKind { Directory, File }
public enum Availability { Unknown, Exists, Missing }
public enum Theme { System, Light, Dark }
public enum ClipboardMode { Explicit, File, Parent, Disabled }
public enum LauncherAction { Contextual, Open, Copy }
public enum HistoryOrder { Ranked, Recent, Frequency, Name, Application, Operation, Availability, Confidence }
public sealed record Preferences(bool Monitoring = true, bool PrivateMode = false, bool Startup = false,
    bool CloseToTray = true, string Shortcut = "Ctrl+Alt+P", Theme Theme = Theme.System,
    int RetentionDays = 180, int MaxEvents = 20000, ClipboardMode Clipboard = ClipboardMode.Explicit,
    LauncherAction LauncherAction = LauncherAction.Contextual, bool IncludeNetwork = true, bool ResolveMappedDrives = false,
    double MinimumConfidence = 0.75, bool DiagnosticLogging = false, string[]? ExcludedApps = null,
    string[]? ExcludedDirectories = null, RankingWeights? Ranking = null, int DiagnosticLimit = 250, int SearchCacheRows = 25000,
    string PopupShortcut = "Shift+Win+V")
{
    public Preferences Validate()
    {
        if (RetentionDays is < 1 or > 3650 || MaxEvents is < 10 or > 200000 || DiagnosticLimit is < 25 or > 1000
            || SearchCacheRows is < 0 or > 60000 || !double.IsFinite(MinimumConfidence) || MinimumConfidence is < 0 or > 1
            || Shortcut is null || Shortcut.Length > 32 || PopupShortcut is null || PopupShortcut.Length > 32
            || !Enum.IsDefined(Theme) || !Enum.IsDefined(Clipboard) || !Enum.IsDefined(LauncherAction))
            throw new ArgumentException("Check the settings values.");
        if (!PathHistory.Core.Shortcut.TryParse(Shortcut, out var launcher, out var error)) throw new ArgumentException("Launcher shortcut: " + error);
        var popup = default(PathHistory.Core.Shortcut);
        if (PopupShortcut.Trim().Length > 0 && !PathHistory.Core.Shortcut.TryParse(PopupShortcut, out popup, out error))
            throw new ArgumentException("History popup shortcut: " + error);
        if (launcher == popup) throw new ArgumentException("Choose different shortcuts for the launcher and the history popup.");
        var apps = (ExcludedApps ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var paths = (ExcludedDirectories ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s =>
            WindowsPath.TryParse(s.Trim(), out var path) ? path.Display : throw new ArgumentException("Exclusions must be absolute Windows paths."))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (apps.Length > 200 || paths.Length > 200 || apps.Any(s => s.Length > 1024))
            throw new ArgumentException("Too many or oversized exclusions.");
        return this with { ExcludedApps = apps, ExcludedDirectories = paths, Ranking = (Ranking ?? new()).Validate(),
            Shortcut = launcher.ToString(), PopupShortcut = PopupShortcut.Trim().Length > 0 ? popup.ToString() : "" };
    }

    public bool AllowsApplication(string application, string? executable) =>
        !(ExcludedApps ?? []).Any(value => string.Equals(value, application, StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, application + ".exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, executable, StringComparison.OrdinalIgnoreCase));

    public bool AllowsPath(WindowsPath candidate) => (IncludeNetwork || !candidate.IsUnc)
        && !(ExcludedDirectories ?? []).Any(value => WindowsPath.TryParse(value, out var excluded) && candidate.IsWithin(excluded));
}

public sealed record RankingWeights(double Recency = 26, double Frequency = 5, double Application = 18,
    double Favorite = 16, double Pinned = 40, double Search = 35, double Extension = 10, double Project = 12)
{
    public RankingWeights Validate()
    {
        if (new[] { Recency, Frequency, Application, Favorite, Pinned, Search, Extension, Project }
            .Any(value => !double.IsFinite(value) || value is < 0 or > 100))
            throw new ArgumentException("Ranking weights must be between 0 and 100.");
        return this;
    }
}

public sealed record Usage(Guid EventId, string Path, LocationKind Kind, string? Application, string? Executable,
    int? ProcessId, string? Title, string Operation, DateTimeOffset At, string Method, double Confidence,
    Availability Availability = Availability.Unknown, bool? Network = null, bool? Written = null);
public sealed record HistoryEntry(long Id, string Path, string? Parent, string Name, string Extension, LocationKind Kind,
    string? Application, string Operation, DateTimeOffset? LastAccess, long Uses, bool Pinned, bool Favorite,
    Availability Availability, double? Confidence, bool? Network);
public sealed record HistoryQuery(string Search = "", LocationKind? Kind = null, string? Application = null,
    string? Operation = null, bool Favorites = false, long? Collection = null, HistoryOrder Order = HistoryOrder.Ranked,
    bool Ascending = false, int Limit = 200, string? ActiveApplication = null, string? Extension = null, string? Project = null);
public sealed record ApplicationCount(string Name, long Uses);
public sealed record Collection(long Id, string Name);
public sealed record LibraryStats(long Locations, long Files, long Directories, long Events, ApplicationCount[] Applications);
public sealed record SavedLocation(string Path, LocationKind Kind, bool Pinned, bool Favorite, string[] Collections);
public sealed record HistoryArchive(int Version, Usage[] Events, SavedLocation[] Locations, string[] Collections);

public enum TrendHorizon { ThirtyMinutes, FourHours, Day, Week, Month, Quarter, Year }
public sealed record TrendRequest(TrendHorizon Horizon);
public sealed record TimelineQuery(string Search = "", LocationKind? Kind = null, string? Application = null, int Limit = 200);
public sealed record UsageEvent(string Id, long LocationId, string Path, string Name, LocationKind Kind,
    string? Application, string Operation, DateTimeOffset At, bool Pinned, bool Favorite);
// Uses counts folder selections plus files used inside the folder. Expected is the folder's average use per
// period of the same length before the window, or null when there is too little earlier history to compare.
public sealed record FolderTrend(long Id, string Path, string Name, long Uses, long Previous, double? Expected,
    double Score, DateTimeOffset? LastAccess, long Applications, bool Pinned, bool Favorite);
public sealed record TrendReport(TrendHorizon Horizon, DateTimeOffset From, DateTimeOffset To, double BaselineDays,
    bool Comparable, long Events, FolderTrend[] Popular, FolderTrend[] Trending);
