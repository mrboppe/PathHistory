namespace PathHistory.Core;

public sealed record WindowsPath(string Display, string Key, string? Parent, string Name, string Extension, bool IsUnc)
{
    public static bool TryParse(string? value, out WindowsPath path)
    {
        path = null!;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 32767 || value.Any(char.IsControl)) return false;
        var original = value.Replace('/', '\\');
        if (original.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase)) return false;
        var ordinary = original.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + original[8..]
            : original.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase) ? original[4..] : original;
        var extended = original.StartsWith(@"\\?\", StringComparison.Ordinal);
        var unc = ordinary.StartsWith(@"\\", StringComparison.Ordinal);
        if (!unc && !(ordinary.Length >= 3 && char.IsAsciiLetter(ordinary[0]) && ordinary[1] == ':' && ordinary[2] == '\\')) return false;
        if (ordinary.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0 || ordinary[(unc ? 2 : 3)..].Contains(':')) return false;
        var segments = ordinary[(unc ? 2 : 3)..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (unc && (segments.Length < 2 || segments.Take(2).Any(s => s is "." or ".."))) return false;
        var root = unc ? @"\\" + string.Join('\\', segments.Take(2)) + "\\" : ordinary[..3];
        var stack = new List<string>();
        foreach (var segment in segments.Skip(unc ? 2 : 0))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (stack.Count == 0) return false;
                stack.RemoveAt(stack.Count - 1);
            }
            else
            {
                var component = extended ? segment : segment.TrimEnd(' ', '.');
                if (component.Length == 0) return false;
                var stem = component.Split('.')[0].TrimEnd(' ');
                if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                    || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase)
                    || stem.Equals("CONIN$", StringComparison.OrdinalIgnoreCase) || stem.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase)
                    || (stem.Length == 4 && (stem[3] is >= '1' and <= '9' or '¹' or '²' or '³')
                        && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)))) return false;
                stack.Add(component);
            }
        }
        var normalized = root + string.Join('\\', stack);
        var prefix = extended ? (unc ? @"\\?\UNC\" : @"\\?\") : "";
        string DisplayOf(string p) => prefix + (extended && unc ? p[2..] : p);
        var name = stack.LastOrDefault() ?? root;
        var extension = name.LastIndexOf('.');
        path = new(DisplayOf(normalized), normalized.ToUpperInvariant(), stack.Count > 0 ? DisplayOf(root + string.Join('\\', stack.Take(stack.Count - 1))) : null,
            name, stack.Count > 0 && extension > 0 ? name[extension..] : "", unc);
        return true;
    }

    public bool IsWithin(WindowsPath root) =>
        Key.Equals(root.Key, StringComparison.Ordinal)
        || Key.StartsWith(root.Key.EndsWith('\\') ? root.Key : root.Key + "\\", StringComparison.Ordinal);
}

public static class Ranking
{
    public static double Score(HistoryEntry entry, HistoryQuery query, RankingWeights weights, DateTimeOffset now)
    {
        var age = entry.LastAccess is { } last ? Math.Max(0, (now - last).TotalDays) : double.PositiveInfinity;
        var search = query.Search.Trim();
        return weights.Recency / (1 + age / 7)
            + weights.Frequency * Math.Log2(1 + Math.Min(1000, entry.Uses))
            + (entry.Pinned ? weights.Pinned : 0)
            + (entry.Favorite ? weights.Favorite : 0)
            + (query.ActiveApplication is not null && string.Equals(entry.Application, query.ActiveApplication, StringComparison.OrdinalIgnoreCase) ? weights.Application : 0)
            + (query.Extension is not null && string.Equals(entry.Extension, query.Extension, StringComparison.OrdinalIgnoreCase) ? weights.Extension : 0)
            + (query.Project is not null && WindowsPath.TryParse(query.Project, out var project)
                && WindowsPath.TryParse(entry.Path, out var candidate) && candidate.IsWithin(project) ? weights.Project : 0)
            + (search.Length == 0 ? 0 : weights.Search * (entry.Name.Equals(search, StringComparison.OrdinalIgnoreCase) ? 2
                : entry.Name.StartsWith(search, StringComparison.OrdinalIgnoreCase) ? 1 : entry.Path.Contains(search, StringComparison.OrdinalIgnoreCase) ? 0.5 : 0));
    }
}
