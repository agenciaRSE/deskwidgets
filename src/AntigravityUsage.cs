using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

// Reads Antigravity local transcripts (~/.gemini/antigravity-cli/brain/*/.system_generated/logs/transcript.jsonl)
// incrementally by byte offset and queries `agy usage --json` for account quota windows.
sealed class AntigravityUsage
{
    public sealed class Usage
    {
        public long total_tokens;
        public long input_tokens;
        public long output_tokens;
        public long cached_input_tokens;

        public void Add(long input, long cached, long output)
        {
            input_tokens += Math.Max(0, input);
            cached_input_tokens += Math.Max(0, cached);
            output_tokens += Math.Max(0, output);
            total_tokens += Math.Max(0, input) + Math.Max(0, cached) + Math.Max(0, output);
        }

        public void Add(Usage other)
        {
            input_tokens += other.input_tokens;
            cached_input_tokens += other.cached_input_tokens;
            output_tokens += other.output_tokens;
            total_tokens += other.total_tokens;
        }
    }

    public sealed class Window
    {
        public double used_percent;
        public int window_minutes;
        public DateTime resets_at;
        public bool Valid { get { return used_percent >= 0 && used_percent <= 100; } }
    }

    public sealed class Limits
    {
        public string group_name;
        public Window primary;
        public Window secondary;
    }

    public sealed class Summary
    {
        public Usage Today = new Usage();
        public long Week, Month;
        public long[] Days = new long[14];
        public string TopModel = "";
        public bool HasData, Partial;
    }

    sealed class Transcript
    {
        public long Offset, Length;
        public DateTime Written;
        public readonly HashSet<int> Steps = new HashSet<int>();
        public readonly Dictionary<DateTime, Usage> Days = new Dictionary<DateTime, Usage>();
        public readonly Dictionary<DateTime, Dictionary<string, long>> Models = new Dictionary<DateTime, Dictionary<string, long>>();
    }

    readonly Dictionary<string, Transcript> files = new Dictionary<string, Transcript>(StringComparer.OrdinalIgnoreCase);
    readonly byte[] buffer = new byte[65536], line = new byte[65536];
    static readonly byte[] marker = Encoding.ASCII.GetBytes("\"PLANNER_RESPONSE\"");

    bool IsPlanner(int length)
    {
        for (int i = 0; i <= length - marker.Length; i++)
        {
            if (line[i] != marker[0]) continue;
            int j = 1;
            while (j < marker.Length && line[i + j] == marker[j]) j++;
            if (j == marker.Length) return true;
        }
        return false;
    }

    static long GrabLong(string s, string key)
    {
        int i = s.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return -1;
        i += key.Length;
        while (i < s.Length && s[i] == ' ') i++;
        int j = i;
        while (j < s.Length && s[j] >= '0' && s[j] <= '9') j++;
        long v;
        return j > i && long.TryParse(s.Substring(i, j - i), out v) ? v : -1;
    }

    static string GrabString(string s, string key)
    {
        int i = s.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        int j = s.IndexOf('"', i);
        return j < 0 ? null : s.Substring(i, j - i);
    }

    static void AcceptLine(string text, Transcript state)
    {
        if (text.IndexOf("\"input_tokens\":", StringComparison.Ordinal) < 0) return;
        long step = GrabLong(text, "\"step_index\":");
        if (step >= 0 && !state.Steps.Add((int)step)) return;

        string ts = GrabString(text, "\"created_at\":\"");
        DateTimeOffset stamp;
        if (string.IsNullOrEmpty(ts) || !DateTimeOffset.TryParse(ts, out stamp)) return;

        long inp = Math.Max(0, GrabLong(text, "\"input_tokens\":"));
        long cached = Math.Max(0, GrabLong(text, "\"cache_read_tokens\":"));
        long outp = Math.Max(0, GrabLong(text, "\"output_tokens\":"));
        long think = Math.Max(0, GrabLong(text, "\"thinking_tokens\":"));
        long totalOut = outp + think;
        if (inp + cached + totalOut <= 0) return;

        var date = stamp.LocalDateTime.Date;
        Usage day;
        if (!state.Days.TryGetValue(date, out day)) state.Days[date] = day = new Usage();
        day.Add(inp, cached, totalOut);

        string model = GrabString(text, "\"model\":\"");
        if (!string.IsNullOrEmpty(model))
        {
            Dictionary<string, long> map;
            if (!state.Models.TryGetValue(date, out map)) state.Models[date] = map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long cur;
            map[model] = (map.TryGetValue(model, out cur) ? cur : 0) + inp + cached + totalOut;
        }
    }

    void Read(FileInfo file, Transcript state)
    {
        using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, buffer.Length, FileOptions.SequentialScan))
        {
            stream.Position = state.Offset;
            int n = 0, count;
            bool overflow = false;
            while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                int start = 0;
                while (start < count)
                {
                    int end = Array.IndexOf(buffer, (byte)10, start, count - start);
                    int segLen = (end < 0 ? count : end) - start;
                    if (!overflow)
                    {
                        int take = Math.Min(line.Length - n, segLen);
                        if (take > 0) { Buffer.BlockCopy(buffer, start, line, n, take); n += take; }
                        if (n >= line.Length) overflow = true;
                    }
                    if (end < 0) break;
                    // PLANNER_RESPONSE metadata (step_index, created_at, model, *_tokens) is at the start of the line,
                    // before thinking/tool_calls, so even a line longer than 64 KB still has all token fields in the prefix.
                    if (n > 0 && IsPlanner(n))
                        AcceptLine(Encoding.UTF8.GetString(line, 0, n), state);
                    state.Offset = stream.Position - count + end + 1;
                    n = 0;
                    overflow = false;
                    start = end + 1;
                }
            }
            state.Length = file.Length;
            state.Written = file.LastWriteTimeUtc;
        }
    }

    public static string[] DefaultRoots()
    {
        string custom = Environment.GetEnvironmentVariable("AGY_HOME");
        if (!string.IsNullOrWhiteSpace(custom)) return new[] { custom };
        string gemini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini");
        return new[]
        {
            Path.Combine(gemini, "antigravity-cli"),
            Path.Combine(gemini, "antigravity")
        };
    }

    static IEnumerable<FileInfo> TranscriptFiles(string[] roots, DateTime cutoff)
    {
        foreach (var root in roots)
        {
            var brain = new DirectoryInfo(Path.Combine(root, "brain"));
            if (!brain.Exists) continue;
            DirectoryInfo[] convs;
            try { convs = brain.GetDirectories(); } catch { continue; }
            foreach (var conv in convs)
            {
                var path = Path.Combine(conv.FullName, ".system_generated", "logs", "transcript.jsonl");
                FileInfo file;
                try { file = new FileInfo(path); } catch { continue; }
                if (file.Exists && file.LastWriteTime >= cutoff) yield return file;
            }
        }
    }

    public Summary Scan(params string[] roots)
    {
        if (roots == null || roots.Length == 0) roots = DefaultRoots();
        var result = new Summary();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var today = DateTime.Today;
        var cutoff = today.AddDays(-29);
        var todayModels = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in TranscriptFiles(roots, cutoff))
        {
            if (!seen.Add(file.FullName)) continue;
            Transcript state;
            if (!files.TryGetValue(file.FullName, out state) || file.Length < state.Length ||
                (file.Length == state.Length && state.Written != file.LastWriteTimeUtc))
                files[file.FullName] = state = new Transcript();
            try { if (file.Length != state.Length) Read(file, state); }
            catch (IOException) { result.Partial = true; }
            catch (UnauthorizedAccessException) { result.Partial = true; }

            foreach (var entry in state.Days)
            {
                int ago = (today - entry.Key).Days;
                if (ago < 0 || ago >= 30) continue;
                result.HasData = true;
                if (ago == 0) result.Today.Add(entry.Value);
                if (ago < 7) result.Week += entry.Value.total_tokens;
                if (ago < 14) result.Days[13 - ago] += entry.Value.total_tokens;
                result.Month += entry.Value.total_tokens;
            }
            Dictionary<string, long> tm;
            if (state.Models.TryGetValue(today, out tm))
                foreach (var kv in tm)
                {
                    long cur;
                    todayModels[kv.Key] = (todayModels.TryGetValue(kv.Key, out cur) ? cur : 0) + kv.Value;
                }
        }
        foreach (var key in files.Keys.Where(k => !seen.Contains(k)).ToArray()) files.Remove(key);
        if (todayModels.Count > 0)
            result.TopModel = PrettyModel(todayModels.OrderByDescending(kv => kv.Value).First().Key);
        return result;
    }

    public static string PrettyModel(string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return "";
        string m = model.Trim().ToLowerInvariant();
        if (m.Contains("neon")) return "Neon";
        if (m.Contains("carbon")) return "Carbon";
        if (m.Contains("helium")) return "Helium";
        if (m.Contains("hydrogen")) return "Hydrogen";
        if (m.Contains("orchestrator")) return "Orchestrator";
        if (m.StartsWith("gemini-")) m = m.Substring(7);
        var parts = m.Split('-');
        return parts.Length > 2 ? parts[0] + " " + parts[1] : m.Replace('-', ' ');
    }

    // Parses the JSON output of `agy usage --json`.
    public static Limits ParseQuotaJson(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            var root = js.DeserializeObject(raw) as Dictionary<string, object>;
            if (root == null) return null;
            var cmd = root.ContainsKey("command") ? root["command"] as Dictionary<string, object> : null;
            var data = cmd != null && cmd.ContainsKey("data") ? cmd["data"] as Dictionary<string, object> : null;
            var groups = data != null && data.ContainsKey("groups") ? data["groups"] as object[] : null;
            if (groups == null || groups.Length == 0) return null;

            Dictionary<string, object> chosen = null;
            foreach (var item in groups)
            {
                var g = item as Dictionary<string, object>;
                if (g == null) continue;
                string name = g.ContainsKey("name") ? Convert.ToString(g["name"]) : "";
                if (name.IndexOf("gemini", StringComparison.OrdinalIgnoreCase) >= 0) { chosen = g; break; }
                if (chosen == null) chosen = g;
            }
            if (chosen == null) return null;
            var buckets = chosen.ContainsKey("buckets") ? chosen["buckets"] as object[] : null;
            if (buckets == null) return null;

            var limits = new Limits { group_name = chosen.ContainsKey("name") ? Convert.ToString(chosen["name"]) : "Gemini" };
            foreach (var item in buckets)
            {
                var b = item as Dictionary<string, object>;
                if (b == null || !b.ContainsKey("remaining_fraction")) continue;
                double rem = Convert.ToDouble(b["remaining_fraction"]);
                double used = Math.Max(0, Math.Min(100, (1.0 - rem) * 100.0));
                string win = b.ContainsKey("window") ? Convert.ToString(b["window"]) : "";
                string resetStr = b.ContainsKey("reset_time") ? Convert.ToString(b["reset_time"]) : null;
                DateTime resetUtc = DateTime.MaxValue;
                DateTimeOffset parsed;
                if (!string.IsNullOrEmpty(resetStr) && DateTimeOffset.TryParse(resetStr, out parsed))
                    resetUtc = parsed.UtcDateTime;

                var w = new Window
                {
                    used_percent = used,
                    window_minutes = string.Equals(win, "weekly", StringComparison.OrdinalIgnoreCase) ? 10080 : 300,
                    resets_at = resetUtc
                };
                if (w.window_minutes == 300) limits.primary = w;
                else if (w.window_minutes == 10080) limits.secondary = w;
            }
            return (limits.primary != null || limits.secondary != null) ? limits : null;
        }
        catch { return null; }
    }

    static string FindAgy()
    {
        string env = Environment.GetEnvironmentVariable("AGY_PATH");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe");
        if (File.Exists(local)) return local;
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';'))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                string cand = Path.Combine(dir.Trim(), "agy.exe");
                if (File.Exists(cand)) return cand;
            }
            catch { }
        }
        return null;
    }

    public static Limits FetchQuota()
    {
        string exe = FindAgy();
        if (exe == null) return null;
        try
        {
            var psi = new ProcessStartInfo(exe, "usage --json")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(psi))
            {
                if (p == null) return null;
                string output = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return null; }
                return p.ExitCode == 0 ? ParseQuotaJson(output) : null;
            }
        }
        catch { return null; }
    }
}
