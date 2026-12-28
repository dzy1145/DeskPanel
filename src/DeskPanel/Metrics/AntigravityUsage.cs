using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace DeskPanel.Metrics;

/// <summary>
/// Antigravity 模型额度：调用官方 CLI `agy usage --json` 获取分组与窗口余量。
/// 无需额外密钥，直接复用本机已登录的 Antigravity 账号状态。
/// </summary>
public static class AntigravityUsage
{
    public sealed class Bucket
    {
        public string Id { get; init; } = "";
        public string Window { get; init; } = "";
        public string Label { get; init; } = "";
        public int RemainingPercent { get; init; }
        public double RemainingFraction { get; init; }
        public double UsedFraction => Math.Clamp(1.0 - RemainingFraction, 0.0, 1.0);
        public int UsedPercent => Math.Clamp((int)Math.Round(UsedFraction * 100.0, MidpointRounding.AwayFromZero), 0, 100);
        public DateTime ResetsAt { get; init; }
        public string Description { get; init; } = "";
        public bool Ok { get; init; }
        public bool IsCurrent => Ok && (ResetsAt == default || ResetsAt.ToUniversalTime() > DateTime.UtcNow);
        public string UsageText => IsCurrent ? $"{UsedPercent}%" : "--";
    }

    public sealed class Group
    {
        public string Name { get; init; } = "";
        public string ShortName { get; init; } = "";
        public string Description { get; init; } = "";
        public Bucket Short { get; init; }
        public Bucket Weekly { get; init; }
        public string Summary => $"{ShortName} 5h {Short?.UsageText ?? "--"} · 周 {Weekly?.UsageText ?? "--"}";
    }

    public sealed class Snapshot
    {
        public List<Group> Groups { get; init; } = new();
        public string Error { get; init; }
        public DateTime FetchedAt { get; init; }
        public bool Ok => string.IsNullOrEmpty(Error) &&
            Groups.Any(g => g.Short?.IsCurrent == true || g.Weekly?.IsCurrent == true);
    }

    public static string ResolveCliPath()
    {
        string envPath = Environment.GetEnvironmentVariable("AGY_CLI_PATH");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath.Trim().Trim('"')))
            return envPath.Trim().Trim('"');

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] candidates =
        {
            Path.Combine(localAppData, "agy", "bin", "agy.exe"),
            Path.Combine(userProfile, ".local", "bin", "agy.exe"),
        };
        foreach (string path in candidates)
        {
            if (File.Exists(path)) return path;
        }

        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string rawDir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string dir = rawDir.Trim().Trim('"');
            if (dir.Length == 0) continue;
            try
            {
                foreach (string name in new[] { "agy.exe", "agy.cmd" })
                {
                    string full = Path.Combine(dir, name);
                    if (File.Exists(full)) return full;
                }
            }
            catch { }
        }

        return null;
    }

    public static async Task<Snapshot> FetchAsync(CancellationToken ct = default)
    {
        string cli = ResolveCliPath();
        if (string.IsNullOrWhiteSpace(cli))
            return Failed("未找到 agy CLI（请先安装并登录 Antigravity CLI）");

        Process proc = null;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = cli,
                Arguments = "usage --json",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            proc = Process.Start(psi);
            if (proc == null) return Failed("无法启动 agy CLI");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));

            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync();

            try
            {
                await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return ct.IsCancellationRequested
                    ? Failed("已取消")
                    : Failed("agy usage 响应超时");
            }

            string stdout = (await stdoutTask.ConfigureAwait(false)).Trim();
            string stderr = (await stderrTask.ConfigureAwait(false)).Trim();

            if (string.IsNullOrWhiteSpace(stdout))
            {
                string msg = string.IsNullOrWhiteSpace(stderr)
                    ? $"agy 退出码 {proc.ExitCode}"
                    : FirstLine(stderr);
                return Failed(msg);
            }

            return ParseJson(stdout, proc.ExitCode, stderr);
        }
        catch (Exception ex)
        {
            return Failed(ex.Message);
        }
        finally
        {
            proc?.Dispose();
        }
    }

    internal static Snapshot ParseJson(string raw, int exitCode = 0, string stderr = "")
    {
        try
        {
            string json = ExtractJsonObject(raw);
            if (string.IsNullOrEmpty(json))
                return Failed(string.IsNullOrWhiteSpace(stderr) ? "返回内容不是有效 JSON" : FirstLine(stderr));

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("status", out var statusEl) && statusEl.ValueKind == JsonValueKind.String)
            {
                string status = statusEl.GetString() ?? "";
                if (!string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                {
                    string err = root.TryGetProperty("error", out var errEl) && errEl.ValueKind == JsonValueKind.String
                        ? errEl.GetString()
                        : null;
                    return Failed(string.IsNullOrWhiteSpace(err) ? $"agy 状态：{status}" : FirstLine(err));
                }
            }
            else if (exitCode != 0)
            {
                return Failed(string.IsNullOrWhiteSpace(stderr) ? $"agy 退出码 {exitCode}" : FirstLine(stderr));
            }

            if (!root.TryGetProperty("command", out var cmd) ||
                !cmd.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("groups", out var groupsEl) ||
                groupsEl.ValueKind != JsonValueKind.Array)
            {
                return Failed("当前账号未返回分组额度");
            }

            var groups = new List<Group>();
            foreach (var g in groupsEl.EnumerateArray())
            {
                if (g.ValueKind != JsonValueKind.Object) continue;
                string name = g.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString() ?? ""
                    : "";
                string desc = g.TryGetProperty("description", out var descEl) && descEl.ValueKind == JsonValueKind.String
                    ? descEl.GetString() ?? ""
                    : "";

                Bucket shortBucket = null;
                Bucket weekBucket = null;

                if (g.TryGetProperty("buckets", out var bucketsEl) && bucketsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var b in bucketsEl.EnumerateArray())
                    {
                        var parsed = ParseBucket(b);
                        if (parsed == null) continue;
                        if (parsed.Window == "5h") shortBucket = parsed;
                        else if (parsed.Window == "weekly") weekBucket = parsed;
                    }
                }

                if (shortBucket == null && weekBucket == null) continue;
                groups.Add(new Group
                {
                    Name = name,
                    ShortName = ShortenGroupName(name),
                    Description = desc,
                    Short = shortBucket,
                    Weekly = weekBucket,
                });
            }

            if (groups.Count == 0)
                return Failed("未解析到可用额度窗口");

            return new Snapshot
            {
                Groups = groups,
                FetchedAt = DateTime.Now,
            };
        }
        catch (Exception ex)
        {
            return Failed("解析失败：" + ex.Message);
        }
    }

    private static Bucket ParseBucket(JsonElement b)
    {
        if (b.ValueKind != JsonValueKind.Object) return null;

        string id = b.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
            ? idEl.GetString() ?? ""
            : "";
        string name = b.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
            ? nameEl.GetString() ?? ""
            : "";
        string windowRaw = b.TryGetProperty("window", out var winEl) && winEl.ValueKind == JsonValueKind.String
            ? winEl.GetString() ?? ""
            : "";
        string desc = b.TryGetProperty("description", out var descEl) && descEl.ValueKind == JsonValueKind.String
            ? descEl.GetString() ?? ""
            : "";

        string window = NormalizeWindow(windowRaw, id, name);
        if (window == null) return null;

        double frac = 0;
        bool hasFrac = false;
        if (b.TryGetProperty("remaining_fraction", out var fracEl) && fracEl.ValueKind == JsonValueKind.Number)
        {
            frac = fracEl.GetDouble();
            hasFrac = frac is >= 0 and <= 1;
            if (!hasFrac) frac = 0;
        }

        DateTime resetsAt = default;
        if (b.TryGetProperty("reset_time", out var resetEl) && resetEl.ValueKind == JsonValueKind.String)
        {
            string rawReset = resetEl.GetString();
            if (!string.IsNullOrWhiteSpace(rawReset))
            {
                if (!DateTimeOffset.TryParse(rawReset, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dto)) return null;
                resetsAt = dto.UtcDateTime;
            }
        }

        int pct = Math.Clamp((int)Math.Round(frac * 100.0, MidpointRounding.AwayFromZero), 0, 100);
        if (!hasFrac || (resetsAt != default && resetsAt <= DateTime.UtcNow)) return null;
        return new Bucket
        {
            Id = id,
            Window = window,
            Label = window == "weekly" ? "周" : "5h",
            RemainingPercent = pct,
            RemainingFraction = frac,
            ResetsAt = resetsAt,
            Description = desc,
            Ok = true,
        };
    }

    private static string NormalizeWindow(string window, string id, string name)
    {
        string w = (window ?? "").Trim().ToLowerInvariant();
        if (w is "5h" or "five_hour" or "5_hour" or "rolling") return "5h";
        if (w is "weekly" or "week" or "7d") return "weekly";

        string combined = $"{id} {name}".ToLowerInvariant();
        if (combined.Contains("5h") || combined.Contains("five hour") || combined.Contains("5-hour")) return "5h";
        if (combined.Contains("week")) return "weekly";
        return null;
    }

    private static string ShortenGroupName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Models";
        string n = name.Trim();
        if (n.Contains("Gemini", StringComparison.OrdinalIgnoreCase)) return "Gemini";
        if (n.Contains("Claude", StringComparison.OrdinalIgnoreCase) &&
            n.Contains("GPT", StringComparison.OrdinalIgnoreCase)) return "Claude / GPT";
        if (n.Contains("Claude", StringComparison.OrdinalIgnoreCase)) return "Claude";
        if (n.Contains("GPT", StringComparison.OrdinalIgnoreCase)) return "GPT";
        return n.Replace(" Models", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" models", "", StringComparison.OrdinalIgnoreCase)
                .Trim();
    }

    private static string ExtractJsonObject(string text)
    {
        int start = text.IndexOf('{');
        int end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return "";
        return text.Substring(start, end - start + 1);
    }

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        int idx = text.IndexOfAny(new[] { '\r', '\n' });
        string line = (idx >= 0 ? text[..idx] : text).Trim();
        return line.Length > 120 ? line[..120] + "…" : line;
    }

    private static Snapshot Failed(string error) => new()
    {
        Error = error,
        FetchedAt = DateTime.Now,
    };

    // ---------------------------------------------------------------- 本地缓存

    private sealed class CacheBucketDto
    {
        public string Id { get; set; } = "";
        public string Window { get; set; } = "";
        public string Label { get; set; } = "";
        public int RemainingPercent { get; set; }
        public double RemainingFraction { get; set; }
        public string ResetsAt { get; set; } = "";
        public string Description { get; set; } = "";
        public bool Ok { get; set; }
    }

    private sealed class CacheGroupDto
    {
        public string Name { get; set; } = "";
        public string ShortName { get; set; } = "";
        public string Description { get; set; } = "";
        public CacheBucketDto Short { get; set; }
        public CacheBucketDto Weekly { get; set; }
    }

    private sealed class CacheDto
    {
        public List<CacheGroupDto> Groups { get; set; } = new();
        public string SavedAt { get; set; } = "";
    }

    private static string CachePath => Path.Combine(Config.Dir, "antigravity-cache.json");

    public static void SaveCache(Snapshot snap)
    {
        if (snap == null || !snap.Ok) return;
        try
        {
            Directory.CreateDirectory(Config.Dir);
            static CacheBucketDto ToDto(Bucket b) => b == null ? null : new CacheBucketDto
            {
                Id = b.Id,
                Window = b.Window,
                Label = b.Label,
                RemainingPercent = b.RemainingPercent,
                RemainingFraction = b.RemainingFraction,
                ResetsAt = b.ResetsAt == default ? "" : b.ResetsAt.ToString("O"),
                Description = b.Description,
                Ok = b.Ok,
            };

            var dto = new CacheDto
            {
                SavedAt = snap.FetchedAt.ToString("O"),
                Groups = snap.Groups.Select(g => new CacheGroupDto
                {
                    Name = g.Name,
                    ShortName = g.ShortName,
                    Description = g.Description,
                    Short = ToDto(g.Short),
                    Weekly = ToDto(g.Weekly),
                }).ToList(),
            };
            File.WriteAllText(CachePath, JsonSerializer.Serialize(dto));
        }
        catch (Exception ex)
        {
            Log.Write("antigravity: 写缓存失败 :: " + ex.Message);
        }
    }

    public static Snapshot LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return null;
            var dto = JsonSerializer.Deserialize<CacheDto>(File.ReadAllText(CachePath));
            if (dto == null || dto.Groups == null || dto.Groups.Count == 0) return null;

            static DateTime ParseTime(string s) =>
                DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : default;

            static Bucket FromDto(CacheBucketDto b) => b == null ? null : new Bucket
            {
                Id = b.Id ?? "",
                Window = b.Window ?? "",
                Label = string.IsNullOrEmpty(b.Label) ? (b.Window == "weekly" ? "周" : "5h") : b.Label,
                RemainingPercent = Math.Clamp(b.RemainingPercent, 0, 100),
                RemainingFraction = Math.Clamp(b.RemainingFraction, 0, 1),
                ResetsAt = ParseTime(b.ResetsAt),
                Description = b.Description ?? "",
                Ok = b.Ok,
            };

            var groups = dto.Groups.Select(g => new Group
            {
                Name = g.Name ?? "",
                ShortName = string.IsNullOrEmpty(g.ShortName) ? ShortenGroupName(g.Name) : g.ShortName,
                Description = g.Description ?? "",
                Short = FromDto(g.Short),
                Weekly = FromDto(g.Weekly),
            }).ToList();

            var cached = new Snapshot
            {
                Groups = groups,
                FetchedAt = ParseTime(dto.SavedAt),
            };
            return cached.Ok ? cached : null;
        }
        catch
        {
            return null;
        }
    }
}
