using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace PathHistory.Desktop;

internal sealed class DiagnosticLog(string path) : ILoggerProvider
{
    private readonly object gate = new();

    public ILogger CreateLogger(string categoryName) => new Sink(this, categoryName);
    public void Dispose() { }

    private void Write<T>(LogLevel level, EventId id, T state, string category, Func<T, Exception?, string> format)
    {
        if (category != "PathHistory.Application.HistoryService" || level < LogLevel.Information) return;
        lock (gate)
        {
            try
            {
                if (new FileInfo(path).Length is > 256 * 1024)
                    File.Move(path, path + ".previous", true);
            }
            catch (FileNotFoundException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
            try
            {
                var properties = state as IEnumerable<KeyValuePair<string, object?>>;
                File.AppendAllText(path, JsonSerializer.Serialize(new { when = DateTimeOffset.UtcNow,
                    level = level.ToString(), eventId = id.Id, category, message = format(state, null), properties }) + "\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private sealed class Sink(DiagnosticLog owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Information && category == "PathHistory.Application.HistoryService";
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(level)) owner.Write(level, id, state, category, formatter);
        }
    }
}
