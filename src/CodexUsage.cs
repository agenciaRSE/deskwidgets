using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

// Each rollout reports cumulative counters, sometimes repeated with only a quota update.
// Keep offsets and numeric summaries in memory. Never deserialize conversation records.
sealed class CodexUsage
{
    public sealed class Usage
    {
        public long total_tokens { get; set; }
        public long input_tokens { get; set; }
        public long output_tokens { get; set; }
        public long cached_input_tokens { get; set; }

        public void Add(Usage value, Usage previous)
        {
            total_tokens += Math.Max(0, value.total_tokens - previous.total_tokens);
            input_tokens += Math.Max(0, value.input_tokens - previous.input_tokens);
            output_tokens += Math.Max(0, value.output_tokens - previous.output_tokens);
            cached_input_tokens += Math.Max(0, value.cached_input_tokens - previous.cached_input_tokens);
        }
    }

    public sealed class Window
    {
        public double? used_percent { get; set; }
        public int window_minutes { get; set; }
        public long resets_at { get; set; }
        public bool Valid { get { return used_percent.HasValue && resets_at > 0 && resets_at < 253402300800L; } }
    }

    public sealed class Limits
    {
        public string limit_id { get; set; }
        public string plan_type { get; set; }
        public Window primary { get; set; }
        public Window secondary { get; set; }
    }

    public sealed class Info
    {
        public Usage total_token_usage { get; set; }
        public Usage last_token_usage { get; set; }
    }

    public sealed class Payload
    {
        public string type { get; set; }
        public Info info { get; set; }
        public Limits rate_limits { get; set; }
    }

    public sealed class Record
    {
        public string timestamp { get; set; }
        public string type { get; set; }
        public Payload payload { get; set; }
    }

    public sealed class Summary
    {
        public Usage Today = new Usage();
        public long Week, Month;
        public long[] Days = new long[14];
        public Limits Quota;
        public DateTime AsOf;
        public bool HasData, Partial;
    }

    sealed class Rollout
    {
        public long Offset, Length;
        public DateTime Written, AsOf;
        public Usage Previous;
        public Limits Quota;
        public bool Partial;
        public readonly Dictionary<DateTime, Usage> Days = new Dictionary<DateTime, Usage>();

        public void Accept(Record record)
        {
            DateTimeOffset stamp;
            if (record == null || record.type != "event_msg" || record.payload == null ||
                record.payload.type != "token_count" || !DateTimeOffset.TryParse(record.timestamp, out stamp)) return;
            var payload = record.payload;
            var quota = payload.rate_limits;
            if (quota != null && (quota.limit_id == null || quota.limit_id == "codex") &&
                ((quota.primary != null && quota.primary.Valid) || (quota.secondary != null && quota.secondary.Valid))
                && stamp.UtcDateTime >= AsOf)
            {
                Quota = quota;
                AsOf = stamp.UtcDateTime;
            }
            if (payload.info == null || payload.info.total_token_usage == null) return;
            var total = payload.info.total_token_usage;
            var before = Previous;
            Previous = total;
            if (before != null && before.total_tokens == total.total_tokens) return;
            var date = stamp.LocalDateTime.Date;
            Usage day;
            if (!Days.TryGetValue(date, out day)) Days[date] = day = new Usage();
            // The first event of a fork may already include its parent's history.
            if (before == null || total.total_tokens < before.total_tokens)
                day.Add(payload.info.last_token_usage ?? total, new Usage());
            else day.Add(total, before);
        }
    }

    readonly Dictionary<string, Rollout> files = new Dictionary<string, Rollout>(StringComparer.OrdinalIgnoreCase);
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly byte[] buffer = new byte[65536], line = new byte[32768];

    // JSON object keys may arrive in any order. Match the literal event name before decoding.
    static readonly byte[] marker = Encoding.ASCII.GetBytes("\"token_count\"");

    bool IsMetric(int length)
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

    void Read(FileInfo file, Rollout state)
    {
        using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, buffer.Length, FileOptions.SequentialScan))
        {
            stream.Position = state.Offset;
            int n = 0, count;
            // Bound line storage even for multi-megabyte embedded images. Commit offsets
            // only at newlines, so a partially written final record is retried next time.
            while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                int start = 0;
                while (start < count)
                {
                    int end = Array.IndexOf(buffer, (byte)10, start, count - start);
                    int take = Math.Min(line.Length - n, (end < 0 ? count : end) - start);
                    Buffer.BlockCopy(buffer, start, line, n, take);
                    n += take;
                    if (end < 0) break;
                    if (n > 0 && n < line.Length && IsMetric(n))
                    {
                        try { state.Accept(json.Deserialize<Record>(Encoding.UTF8.GetString(line, 0, n))); }
                        catch (ArgumentException) { state.Partial = true; }
                        catch (InvalidOperationException) { state.Partial = true; }
                    }
                    state.Offset = stream.Position - count + end + 1;
                    n = 0;
                    start = end + 1;
                }
            }
            state.Length = file.Length;
            state.Written = file.LastWriteTimeUtc;
        }
    }

    public Summary Scan(string home)
    {
        var result = new Summary();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var today = DateTime.Today;
        foreach (var sub in new[] { "sessions", "archived_sessions" })
        {
            var dir = new DirectoryInfo(Path.Combine(home, sub));
            if (!dir.Exists) continue;
            foreach (var file in dir.EnumerateFiles("*.jsonl", SearchOption.AllDirectories))
            {
                if (file.LastWriteTime < today.AddDays(-29) || !seen.Add(file.Name)) continue;
                Rollout state;
                if (!files.TryGetValue(file.Name, out state) || file.Length < state.Length ||
                    (file.Length == state.Length && state.Written != file.LastWriteTimeUtc))
                    files[file.Name] = state = new Rollout();
                try { if (file.Length != state.Length) Read(file, state); }
                catch (IOException) { result.Partial = true; }
                catch (UnauthorizedAccessException) { result.Partial = true; }
                result.Partial |= state.Partial;
                if (state.AsOf > result.AsOf) { result.AsOf = state.AsOf; result.Quota = state.Quota; }
                foreach (var entry in state.Days)
                {
                    int ago = (today - entry.Key).Days;
                    if (ago < 0 || ago >= 30) continue;
                    result.HasData = true;
                    if (ago == 0) result.Today.Add(entry.Value, new Usage());
                    if (ago < 7) result.Week += entry.Value.total_tokens;
                    if (ago < 14) result.Days[13 - ago] += entry.Value.total_tokens;
                    result.Month += entry.Value.total_tokens;
                }
            }
        }
        foreach (var key in files.Keys.Where(k => !seen.Contains(k)).ToArray()) files.Remove(key);
        return result;
    }
}
