using System.IO;
using System.Text.Json;

namespace DeskPanel.Metrics;

internal sealed record CodexUsage(DateTime At, UsageWindow Short, UsageWindow Week)
{
    public static CodexUsage Read()
    {
        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(home))
            home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        var root = new DirectoryInfo(Path.Combine(home, "sessions"));
        CodexUsage latest = null;
        if (!root.Exists) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in root.EnumerateFiles("rollout-*.jsonl", options)
                     .OrderByDescending(f => f.LastWriteTimeUtc).Take(24))
        {
            if (latest != null && file.LastWriteTime < latest.At) break;
            try
            {
                using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > 2097152) stream.Seek(-2097152, SeekOrigin.End);
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is string line)
                {
                    if (!line.Contains("\"token_count\"") || !line.Contains("\"rate_limits\"")) continue;
                    var sample = Parse(line);
                    if (sample != null && (latest == null || sample.At > latest.At)) latest = sample;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return latest;
    }

    internal static CodexUsage Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var payload = root.GetProperty("payload");
            if (root.GetProperty("type").GetString() != "event_msg" ||
                payload.GetProperty("type").GetString() != "token_count") return null;
            var limits = payload.GetProperty("rate_limits");
            if (limits.ValueKind != JsonValueKind.Object ||
                (limits.TryGetProperty("limit_id", out var id) && id.GetString() is not (null or "codex"))) return null;
            UsageWindow shortWindow = null, week = null;
            foreach (var key in new[] { "primary", "secondary" })
            {
                if (!limits.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object ||
                    !w.TryGetProperty("window_minutes", out var minutes) ||
                    !w.TryGetProperty("used_percent", out var used) ||
                    !w.TryGetProperty("resets_at", out var reset) || reset.ValueKind != JsonValueKind.Number) continue;
                var percent = used.GetDouble();
                if (percent is < 0 or > 100) continue;
                var window = new UsageWindow { Percent = (int)Math.Round(percent),
                    ResetsAt = DateTimeOffset.FromUnixTimeSeconds(reset.GetInt64()).LocalDateTime, Ok = true };
                if (minutes.GetInt32() == 300) shortWindow = window;
                if (minutes.GetInt32() == 10080) week = window;
            }
            return shortWindow == null && week == null ? null :
                new(root.GetProperty("timestamp").GetDateTimeOffset().LocalDateTime, shortWindow, week);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException or ArgumentOutOfRangeException) { return null; }
    }
}