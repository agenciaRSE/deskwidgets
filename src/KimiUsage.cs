using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// Reads Kimi Code local session transcripts (~/.kimi-code/sessions/**/wire.jsonl and ~/.kimi/sessions/**/wire.jsonl)
// incrementally by byte offset and fetches managed plan quota from Kimi Code's /usages endpoint when credentials exist.
// Kimi Code 2.x writes {"type":"usage.record","model":...,"usage":{"inputOther":...},"time":<unix ms>} per request.
sealed class KimiUsage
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

    sealed class WireFile
    {
        public long Offset, Length;
        public DateTime Written;
        public readonly HashSet<string> SeenIds = new HashSet<string>(StringComparer.Ordinal);
        public readonly Dictionary<DateTime, Usage> Days = new Dictionary<DateTime, Usage>();
        public readonly Dictionary<DateTime, Dictionary<string, long>> Models = new Dictionary<DateTime, Dictionary<string, long>>();
    }

    readonly Dictionary<string, WireFile> files = new Dictionary<string, WireFile>(StringComparer.OrdinalIgnoreCase);
    // Forking a session copies its transcript, so the same request can sit in several files: the first one read owns it.
    readonly Dictionary<string, WireFile> owners = new Dictionary<string, WireFile>(StringComparer.Ordinal);
    readonly byte[] buffer = new byte[65536], line = new byte[65536];
    static readonly byte[] mInputOther = Encoding.ASCII.GetBytes("\"input_other\"");
    static readonly byte[] mTokenUsage = Encoding.ASCII.GetBytes("\"token_usage\"");
    static readonly byte[] mInputTokens = Encoding.ASCII.GetBytes("\"input_tokens\"");

    const string UsageRecord = "\"type\":\"usage.record\"";
    static readonly byte[] mUsageRecord = Encoding.ASCII.GetBytes(UsageRecord);

    bool HasMarker(int length, byte[] marker)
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

    bool IsUsageLine(int length)
    {
        return HasMarker(length, mInputOther) || HasMarker(length, mTokenUsage) || HasMarker(length, mInputTokens) ||
            HasMarker(length, mUsageRecord);
    }

    static long GrabLong(string s, string key, int from)
    {
        int i = s.IndexOf(key, from, StringComparison.Ordinal);
        if (i < 0) return -1;
        i += key.Length;
        while (i < s.Length && (s[i] == ' ' || s[i] == ':')) i++;
        int j = i;
        while (j < s.Length && s[j] >= '0' && s[j] <= '9') j++;
        long v;
        return j > i && long.TryParse(s.Substring(i, j - i), out v) ? v : -1;
    }

    static double GrabDouble(string s, string key, int from)
    {
        int i = s.IndexOf(key, from, StringComparison.Ordinal);
        if (i < 0) return double.NaN;
        i += key.Length;
        while (i < s.Length && (s[i] == ' ' || s[i] == ':')) i++;
        int j = i;
        while (j < s.Length && ((s[j] >= '0' && s[j] <= '9') || s[j] == '.')) j++;
        double v;
        return j > i && double.TryParse(s.Substring(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
    }

    static string GrabString(string s, string key)
    {
        int i = s.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        while (i < s.Length && (s[i] == ' ' || s[i] == ':')) i++;
        if (i >= s.Length || s[i] != '"') return null;
        i++;
        int j = s.IndexOf('"', i);
        return j < 0 ? null : s.Substring(i, j - i);
    }

    static bool TryParseTimestamp(string text, DateTime fallbackLocal, out DateTime localDate)
    {
        foreach (var key in new[] { "\"created_at\"", "\"started_at\"", "\"ended_at\"", "\"timestamp\"" })
        {
            string s = GrabString(text, key);
            DateTimeOffset dto;
            if (!string.IsNullOrEmpty(s) && DateTimeOffset.TryParse(s, out dto))
            {
                localDate = dto.LocalDateTime.Date;
                return true;
            }
        }
        double unix = GrabDouble(text, "\"timestamp\"", 0);
        if (double.IsNaN(unix)) unix = GrabDouble(text, "\"time\"", 0) / 1000;
        if (!double.IsNaN(unix) && unix > 1000000000.0 && unix < 4000000000.0)
        {
            localDate = DateTimeOffset.FromUnixTimeSeconds((long)unix).LocalDateTime.Date;
            return true;
        }
        if (fallbackLocal != DateTime.MinValue)
        {
            localDate = fallbackLocal.Date;
            return true;
        }
        localDate = DateTime.MinValue;
        return false;
    }

    void AcceptLine(string text, DateTime fileLocalTime, WireFile state)
    {
        string dedup = GrabString(text, "\"request_id\"") ?? GrabString(text, "\"item_id\"");
        if (!string.IsNullOrEmpty(dedup) && !state.SeenIds.Add(dedup)) return;

        int u = text.IndexOf("\"token_usage\"", StringComparison.Ordinal);
        if (u < 0) u = text.IndexOf("\"usage\"", StringComparison.Ordinal);
        int from = u >= 0 ? u : 0;

        long inp, cached, outp;
        long inputOther = GrabLong(text, "\"input_other\"", from);
        if (text.Contains(UsageRecord))
        {
            inp = Math.Max(0, GrabLong(text, "\"inputOther\"", from));
            cached = Math.Max(0, GrabLong(text, "\"inputCacheRead\"", from)) +
                Math.Max(0, GrabLong(text, "\"inputCacheCreation\"", from));
            outp = Math.Max(0, GrabLong(text, "\"output\"", from));
            string key = GrabDouble(text, "\"time\"", 0).ToString("0", CultureInfo.InvariantCulture) + "|" +
                GrabString(text, "\"model\"") + "|" + inp + "|" + cached + "|" + outp;
            WireFile owner;
            if (owners.TryGetValue(key, out owner)) return;
            owners[key] = state;
        }
        else if (inputOther >= 0)
        {
            inp = inputOther;
            long cr = Math.Max(0, GrabLong(text, "\"input_cache_read\"", from));
            long cw = Math.Max(0, GrabLong(text, "\"input_cache_creation\"", from));
            cached = cr + cw;
            outp = Math.Max(0, GrabLong(text, "\"output\"", from));
        }
        else
        {
            long it = GrabLong(text, "\"input_tokens\"", from);
            if (it < 0) return;
            inp = it;
            long cr = Math.Max(0, GrabLong(text, "\"cache_read_input_tokens\"", from));
            if (cr == 0) cr = Math.Max(0, GrabLong(text, "\"cached_tokens\"", from));
            long cw = Math.Max(0, GrabLong(text, "\"cache_creation_input_tokens\"", from));
            cached = cr + cw;
            outp = Math.Max(0, GrabLong(text, "\"output_tokens\"", from));
        }
        if (inp + cached + outp <= 0) return;

        DateTime date;
        if (!TryParseTimestamp(text, fileLocalTime, out date)) return;

        Usage day;
        if (!state.Days.TryGetValue(date, out day)) state.Days[date] = day = new Usage();
        day.Add(inp, cached, outp);

        string model = GrabString(text, "\"model\"");
        if (!string.IsNullOrEmpty(model))
        {
            Dictionary<string, long> map;
            if (!state.Models.TryGetValue(date, out map)) state.Models[date] = map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long cur;
            map[model] = (map.TryGetValue(model, out cur) ? cur : 0) + inp + cached + outp;
        }
    }

    void Read(FileInfo file, WireFile state)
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
                    if (n > 0 && !overflow && IsUsageLine(n))
                        AcceptLine(Encoding.UTF8.GetString(line, 0, n), file.LastWriteTime, state);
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

    public static string[] DefaultHomes()
    {
        var list = new List<string>();
        string envCode = Environment.GetEnvironmentVariable("KIMI_CODE_HOME");
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        list.Add(!string.IsNullOrWhiteSpace(envCode) ? envCode : Path.Combine(profile, ".kimi-code"));
        string legacy = Path.Combine(profile, ".kimi");
        if (!list.Contains(legacy, StringComparer.OrdinalIgnoreCase)) list.Add(legacy);
        return list.ToArray();
    }

    static IEnumerable<FileInfo> WireFiles(string[] homes, DateTime cutoff)
    {
        foreach (var home in homes)
        {
            var dir = new DirectoryInfo(Path.Combine(home, "sessions"));
            if (!dir.Exists) continue;
            IEnumerable<FileInfo> found;
            try { found = dir.EnumerateFiles("wire.jsonl", SearchOption.AllDirectories); }
            catch { continue; }
            foreach (var f in found)
            {
                DateTime wt;
                try { wt = f.LastWriteTime; } catch { continue; }
                if (wt >= cutoff) yield return f;
            }
        }
    }

    public Summary Scan(params string[] homes)
    {
        if (homes == null || homes.Length == 0) homes = DefaultHomes();
        var result = new Summary();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var today = DateTime.Today;
        var cutoff = today.AddDays(-29);
        var todayModels = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        var found = WireFiles(homes, cutoff).ToArray();
        // A file that went away or was rewritten may own requests its forks skipped: read everything again.
        if (files.Any(kv => !found.Any(f => string.Equals(f.FullName, kv.Key, StringComparison.OrdinalIgnoreCase) &&
            f.Length >= kv.Value.Length && (f.Length != kv.Value.Length || f.LastWriteTimeUtc == kv.Value.Written))))
        {
            files.Clear();
            owners.Clear();
        }
        foreach (var file in found)
        {
            if (!seen.Add(file.FullName)) continue;
            WireFile state;
            if (!files.TryGetValue(file.FullName, out state))
                files[file.FullName] = state = new WireFile();
            try { if (file.Length != state.Length || state.Written == default(DateTime)) Read(file, state); }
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
        if (todayModels.Count > 0)
            result.TopModel = PrettyModel(todayModels.OrderByDescending(kv => kv.Value).First().Key);
        return result;
    }

    public static string PrettyModel(string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return "";
        string m = model.Trim().ToLowerInvariant();
        m = m.Substring(m.LastIndexOf('/') + 1); // "kimi-code/k3.1-pro"
        if (m.Contains("for-coding")) return "Kimi Code";
        if (m.StartsWith("kimi-")) m = m.Substring(5);
        m = Regex.Replace(m, @"^k(\d)-(\d)(?!\d)", "k$1.$2");
        return string.Join(" ", m.Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part.Substring(1)));
    }

    static bool TryToDouble(object value, out double result)
    {
        result = 0;
        if (value == null) return false;
        if (value is double) { result = (double)value; return !double.IsNaN(result) && !double.IsInfinity(result); }
        if (value is int) { result = (int)value; return true; }
        if (value is long) { result = (long)value; return true; }
        if (value is decimal) { result = (double)(decimal)value; return true; }
        return double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }

    static DateTime ParseReset(object value)
    {
        if (value == null) return DateTime.MaxValue;
        string s = Convert.ToString(value);
        DateTimeOffset dto;
        if (!string.IsNullOrEmpty(s) && DateTimeOffset.TryParse(s, out dto)) return dto.UtcDateTime;
        double unix;
        if (TryToDouble(value, out unix) && unix > 1000000000.0)
            return DateTimeOffset.FromUnixTimeSeconds((long)unix).UtcDateTime;
        return DateTime.MaxValue;
    }

    static Window ParseV2Entry(Dictionary<string, object> raw, int minutes)
    {
        if (raw == null || !raw.ContainsKey("used_ratio")) return null;
        double ratio;
        if (!TryToDouble(raw["used_ratio"], out ratio)) return null;
        return new Window
        {
            used_percent = Math.Max(0, Math.Min(100, ratio * 100.0)),
            window_minutes = minutes,
            resets_at = raw.ContainsKey("reset_time") ? ParseReset(raw["reset_time"]) : DateTime.MaxValue
        };
    }

    static Window ParseLegacyDetail(Dictionary<string, object> detail, int minutes)
    {
        if (detail == null) return null;
        double limit, used;
        if (!detail.ContainsKey("limit") || !TryToDouble(detail["limit"], out limit) || limit <= 0) return null;
        if (detail.ContainsKey("used") && TryToDouble(detail["used"], out used)) { }
        else if (detail.ContainsKey("remaining") && TryToDouble(detail["remaining"], out used)) used = limit - used;
        else return null;
        return new Window
        {
            used_percent = Math.Max(0, Math.Min(100, (used / limit) * 100.0)),
            window_minutes = minutes,
            resets_at = detail.ContainsKey("resetTime") ? ParseReset(detail["resetTime"]) :
                detail.ContainsKey("reset_time") ? ParseReset(detail["reset_time"]) : DateTime.MaxValue
        };
    }

    // Parses both Kimi Code v2 (/usages -> { usages: { limit_5h, limit_7d, ... } })
    // and legacy Kimi Code API ({ usage: {...}, limits: [{ window, detail }] }).
    public static Limits ParseQuotaJson(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };
            var root = js.DeserializeObject(raw) as Dictionary<string, object>;
            if (root == null) return null;

            var limits = new Limits();

            // Kimi Code v2 format
            var usages = root.ContainsKey("usages") ? root["usages"] as Dictionary<string, object> : null;
            if (usages != null)
            {
                if (usages.ContainsKey("limit_5h"))
                    limits.primary = ParseV2Entry(usages["limit_5h"] as Dictionary<string, object>, 300);
                if (usages.ContainsKey("limit_7d"))
                    limits.secondary = ParseV2Entry(usages["limit_7d"] as Dictionary<string, object>, 10080);
                if (limits.secondary == null)
                    // Plans without a weekly window: show whichever monthly allowance runs out first.
                    limits.secondary = new[] { "limit_month_code", "limit_month_total" }
                        .Where(usages.ContainsKey)
                        .Select(k => ParseV2Entry(usages[k] as Dictionary<string, object>, 43200))
                        .Where(w => w != null).OrderByDescending(w => w.used_percent).FirstOrDefault();
                if (limits.primary != null || limits.secondary != null) return limits;
            }

            // Legacy format
            var arr = root.ContainsKey("limits") ? root["limits"] as object[] : null;
            if (arr != null)
            {
                foreach (var item in arr)
                {
                    var entry = item as Dictionary<string, object>;
                    if (entry == null) continue;
                    int mins = 300;
                    var win = entry.ContainsKey("window") ? entry["window"] as Dictionary<string, object> : null;
                    if (win != null && win.ContainsKey("duration"))
                    {
                        double dur;
                        if (TryToDouble(win["duration"], out dur) && dur > 0)
                        {
                            string unit = win.ContainsKey("timeUnit") ? Convert.ToString(win["timeUnit"]) : "";
                            if (unit.IndexOf("HOUR", StringComparison.OrdinalIgnoreCase) >= 0) mins = (int)(dur * 60);
                            else if (unit.IndexOf("DAY", StringComparison.OrdinalIgnoreCase) >= 0) mins = (int)(dur * 1440);
                            else mins = (int)dur;
                        }
                    }
                    var w = ParseLegacyDetail(entry.ContainsKey("detail") ? entry["detail"] as Dictionary<string, object> : null, mins);
                    if (w != null && limits.primary == null) limits.primary = w;
                }
            }
            if (root.ContainsKey("usage"))
            {
                var w = ParseLegacyDetail(root["usage"] as Dictionary<string, object>, 10080);
                if (w != null)
                {
                    if (limits.primary == null) limits.primary = w;
                    else limits.secondary = w;
                }
            }
            return (limits.primary != null || limits.secondary != null) ? limits : null;
        }
        catch { return null; }
    }

    // True when the CLI has no usable login, so the widget can say so instead of a generic "no data".
    public static volatile bool NeedsLogin;
    static readonly TimeSpan RenewEvery = TimeSpan.FromMinutes(30);
    static DateTime renewedAt = DateTime.MinValue;

    // Access tokens last 15 minutes and refresh tokens rotate, so refreshing here could sign the CLI out.
    // Instead its own local server (loopback, ephemeral token, no browser) is asked for the quota, which renews
    // the login the official way, and is then shut down. Takes about 3 seconds.
    static bool RenewWithCli(string home)
    {
        string exe = Path.Combine(home, "bin", "kimi.exe");
        if (!File.Exists(exe)) return false;
        var info = new ProcessStartInfo(exe, "web --json --no-open --port 0")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = home
        };
        info.EnvironmentVariables["KIMI_CODE_HOME"] = home;
        using (var proc = Process.Start(info))
        {
            try
            {
                var ready = Task.Run(() => proc.StandardOutput.ReadLine());
                if (!ready.Wait(20000) || ready.Result == null) return false;
                string origin = GrabString(ready.Result, "\"origin\""), token = GrabString(ready.Result, "\"token\"");
                Uri uri;
                if (token == null || !Uri.TryCreate(origin, UriKind.Absolute, out uri) || !uri.IsLoopback) return false;
                string reply = Request("GET", origin + "/api/v1/oauth/usage", token);
                try { Request("POST", origin + "/api/v1/shutdown", token); } catch (WebException) { }
                return reply.Contains("\"kind\":\"ok\"");
            }
            finally
            {
                try { if (!proc.WaitForExit(5000)) proc.Kill(); } catch (InvalidOperationException) { }
            }
        }
    }

    static string Request(string method, string url, string token)
    {
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = method;
        req.Timeout = req.ReadWriteTimeout = 10000;
        req.UserAgent = "KimiCLI/2.10";
        req.Headers["Authorization"] = "Bearer " + token;
        if (method == "POST")
        {
            req.ContentType = "application/json";
            using (var body = req.GetRequestStream()) body.Write(new byte[] { 123, 125 }, 0, 2); // {}
        }
        using (var resp = (HttpWebResponse)req.GetResponse())
        using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    // The home whose saved login has run out (or is about to), or null when there is nothing to renew.
    static string ExpiredHome(string[] homes)
    {
        foreach (var home in homes)
        {
            string file = Path.Combine(home, "credentials", "kimi-code.json");
            if (!File.Exists(file)) continue;
            string text = File.ReadAllText(file);
            if (string.IsNullOrEmpty(GrabString(text, "\"access_token\""))) return null; // signed out
            long expires = GrabLong(text, "\"expires_at\"", 0);
            return expires > 0 && DateTimeOffset.UtcNow.AddSeconds(30) >= DateTimeOffset.FromUnixTimeSeconds(expires) ? home : null;
        }
        return null;
    }

    static string ResolveToken(string[] homes, out string baseUrl)
    {
        baseUrl = Environment.GetEnvironmentVariable("KIMI_CODE_BASE_URL");
        string token = null;

        // 1. OAuth credentials saved by `kimi login` in <home>/credentials/*.json
        foreach (var home in homes)
        {
            var credDir = new DirectoryInfo(Path.Combine(home, "credentials"));
            if (!credDir.Exists) continue;
            FileInfo[] files;
            try { files = credDir.GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).ToArray(); }
            catch { continue; }
            foreach (var f in files)
            {
                try
                {
                    string text = File.ReadAllText(f.FullName);
                    string at = GrabString(text, "\"access_token\"");
                    if (!string.IsNullOrWhiteSpace(at)) { token = at; break; }
                }
                catch { }
            }
            if (token != null) break;
        }

        // 2. config.toml (base_url and optional api_key)
        foreach (var home in homes)
        {
            string cfg = Path.Combine(home, "config.toml");
            if (!File.Exists(cfg)) continue;
            try
            {
                string text = File.ReadAllText(cfg);
                if (string.IsNullOrWhiteSpace(baseUrl))
                {
                    var mUrl = Regex.Match(text, @"base_url\s*=\s*""(https://api\.kimi\.(?:com|ai)/[^""]+)""");
                    if (mUrl.Success) baseUrl = mUrl.Groups[1].Value;
                }
                if (token == null)
                {
                    var mKey = Regex.Match(text, @"\[providers\.""managed:kimi-code""\][^\[]*?api_key\s*=\s*""([^""]+)""");
                    if (mKey.Success && !string.IsNullOrWhiteSpace(mKey.Groups[1].Value))
                        token = mKey.Groups[1].Value;
                }
            }
            catch { }
        }

        // 3. Environment variable fallback
        if (string.IsNullOrWhiteSpace(token))
            token = Environment.GetEnvironmentVariable("KIMI_API_KEY");

        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = "https://api.kimi.com/coding/v1";
        baseUrl = baseUrl.TrimEnd('/');
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    // Returns null when there is no fresh reading; the widget keeps showing the last one. While the CLI is in use
    // it keeps its own token fresh; otherwise it is renewed every 30 minutes, or at once when `force` is set.
    public static Limits FetchQuota(bool force, params string[] homes)
    {
        if (homes == null || homes.Length == 0) homes = DefaultHomes();
        try
        {
            string expired = ExpiredHome(homes);
            if (expired != null)
            {
                if (!force && DateTime.UtcNow - renewedAt < RenewEvery) return null;
                renewedAt = DateTime.UtcNow;
                if (!RenewWithCli(expired))
                {
                    string ignored;
                    NeedsLogin = ResolveToken(homes, out ignored) == null;
                    return null;
                }
            }
            string baseUrl;
            string token = ResolveToken(homes, out baseUrl);
            NeedsLogin = token == null;
            if (token == null) return null;
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            return ParseQuotaJson(Request("GET", baseUrl + "/usages", token));
        }
        catch { return null; }
    }
}
