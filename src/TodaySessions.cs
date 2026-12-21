using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

enum WorkState { Waiting, Running, Done, Stopped, Idle, Quiet }

sealed class WorkItem
{
    public string Id, Agent, Title;
    public WorkState State;
    public DateTime Updated;
    public int Pid;

    public string Label
    {
        get
        {
            switch (State)
            {
                case WorkState.Waiting: return L.T("Needs you", "Te espera");
                case WorkState.Running: return L.T("Running", "En curso");
                case WorkState.Done: return L.T("Done", "Terminada");
                case WorkState.Stopped: return L.T("Stopped", "Detenida");
                case WorkState.Idle: return L.T("Idle", "En reposo");
                default: return L.T("No activity", "Sin actividad");
            }
        }
    }

    // One baseline, then only newly observed completions and changes that need attention.
    // Avoid a replay when a lock, wake-up or transient file lock hides a session.
    internal sealed class Tracker
    {
        readonly Dictionary<string, WorkItem> known = new Dictionary<string, WorkItem>();
        DateTime baseline;
        public List<WorkItem> Observe(WorkItem[] items, DateTime now)
        {
            var changed = new List<WorkItem>();
            foreach (var item in items)
            {
                WorkItem before;
                bool had = known.TryGetValue(item.Id, out before);
                bool current = item.Updated >= now.AddMinutes(-3) && item.Updated <= now.AddMinutes(1);
                // Discovery can lag behind a short turn. Compare with startup,
                // not the last scan that happened to miss its new file.
                bool first = baseline == DateTime.MinValue || (!had && item.Updated < baseline.AddSeconds(-2));
                bool completed = item.State == WorkState.Done || item.State == WorkState.Stopped;
                bool justIdle = item.State == WorkState.Idle && had &&
                    (before.State == WorkState.Running || before.State == WorkState.Waiting);
                if (!first && current && (completed || justIdle || item.State == WorkState.Waiting) &&
                    (!had || (before.Updated <= item.Updated && (before.State != item.State || (completed && before.Updated < item.Updated)))))
                    changed.Add(item);
                known[item.Id] = item;
            }
            if (baseline == DateTime.MinValue) baseline = now;
            foreach (var key in known.Where(x => x.Value.Updated < now.AddDays(-2)).Select(x => x.Key).ToList()) known.Remove(key);
            return changed;
        }
    }
}

sealed class TodaySessions
{
    public sealed class ClaudeInfo
    {
        public int pid { get; set; }
        public string sessionId { get; set; }
        public string name { get; set; }
        public string cwd { get; set; }
        public string status { get; set; }
        public string kind { get; set; }
        public long updatedAt { get; set; }
        public long statusUpdatedAt { get; set; }
    }

    public sealed class ThreadName
    {
        public string id { get; set; }
        public string thread_name { get; set; }
    }

    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly Dictionary<string, Rollout> files = new Dictionary<string, Rollout>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly byte[] buffer = new byte[65536], prefix = new byte[512];
    DateTime nextDiscovery, nameTime;
    long nameSize;
    string[] paths = new string[0];

    // Consume only the event header. Never parse prompts, responses, tool output or embedded images.
    static readonly Regex Header = new Regex(
        @"^\s*\{\s*""timestamp""\s*:\s*""(?<stamp>[^""]{10,48})""\s*,\s*(?:""ordinal""\s*:\s*\d+\s*,\s*)?""type""\s*:\s*""event_msg""\s*,\s*""payload""\s*:\s*\{\s*""type""\s*:\s*""(?<kind>[\w_]{1,60})""",
        RegexOptions.CultureInvariant);

    internal sealed class Rollout
    {
        internal DateTime Stamp, Written;
        internal WorkState State = WorkState.Quiet;
        internal long Length, Offset;
        internal bool Ignore;

        // Only inspect the start of session_meta. Auxiliary runs do not
        // get a second notification alongside the Nexo task that launched them.
        internal static bool Auxiliary(string header)
        {
            int metadata = header.IndexOf("\"session_meta\"", StringComparison.Ordinal);
            if (metadata < 0) return false;
            int end = header.IndexOf("\"base_instructions\"", StringComparison.Ordinal);
            if (end > metadata) header = header.Substring(0, end);
            return Regex.IsMatch(header, @"""source""\s*:\s*(?:""exec""|\{\s*""subagent"")", RegexOptions.CultureInvariant);
        }

        internal void Accept(string prefix)
        {
            var match = Header.Match(prefix);
            DateTimeOffset when;
            if (!match.Success || !DateTimeOffset.TryParse(match.Groups["stamp"].Value, out when) || when.UtcDateTime < Stamp) return;
            switch (match.Groups["kind"].Value)
            {
                case "task_started": case "turn_started":
                    State = WorkState.Running; break;
                case "task_complete": case "turn_complete": case "turn_completed":
                    State = WorkState.Done; break;
                case "turn_aborted": case "task_aborted": case "turn_failed":
                    State = WorkState.Stopped; break;
                case "exec_approval_request": case "apply_patch_approval_request": case "request_user_input":
                    State = WorkState.Waiting; break;
                case "exec_command_begin": case "patch_apply_begin":
                    State = WorkState.Running; break;
                case "token_count": case "item_completed":
                    if (State == WorkState.Done || State == WorkState.Stopped || State == WorkState.Waiting) return;
                    State = WorkState.Running; break;
                default: return;
            }
            Stamp = when.UtcDateTime;
        }
    }

    internal void Update(FileInfo file, Rollout state)
    {
        if (file.Length == state.Length && state.Written == file.LastWriteTimeUtc) return;
        if (file.Length <= state.Length)
        {
            state.Offset = 0;
            state.State = WorkState.Quiet;
            state.Stamp = DateTime.MinValue;
        }
        using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, buffer.Length, FileOptions.SequentialScan))
        {
            if (state.Offset == 0)
            {
                int bytes = stream.Read(buffer, 0, (int)Math.Min(file.Length, 2048));
                int end = Array.IndexOf(buffer, (byte)10, 0, bytes);
                state.Ignore = Rollout.Auxiliary(Encoding.UTF8.GetString(buffer, 0, end < 0 ? bytes : end));
            }
            if (state.Ignore)
            {
                state.Length = state.Offset = file.Length;
                state.Written = file.LastWriteTimeUtc;
                return;
            }
            // Initial history is bounded. An already-running turn also emits heartbeats.
            long startAt = Math.Max(state.Offset, file.Length - 512 * 1024);
            bool partial = startAt != state.Offset;
            stream.Position = startAt;
            int n = 0, count;
            while (stream.Position < file.Length && (count = stream.Read(buffer, 0,
                (int)Math.Min(buffer.Length, file.Length - stream.Position))) > 0)
            {
                int start = 0;
                while (start < count)
                {
                    int end = Array.IndexOf(buffer, (byte)10, start, count - start);
                    int take = Math.Min(prefix.Length - n, (end < 0 ? count : end) - start);
                    Buffer.BlockCopy(buffer, start, prefix, n, take);
                    n += take;
                    if (end < 0) break;
                    if (!partial && n > 0) state.Accept(Encoding.UTF8.GetString(prefix, 0, n));
                    partial = false;
                    state.Offset = stream.Position - count + end + 1;
                    n = 0;
                    start = end + 1;
                }
            }
            state.Written = file.LastWriteTimeUtc;
            state.Length = file.Length;
        }
    }

    void Titles(string home)
    {
        var index = new FileInfo(Path.Combine(home, "session_index.jsonl"));
        if (!index.Exists || (nameTime == index.LastWriteTimeUtc && nameSize == index.Length)) return;
        using (var stream = new FileStream(index.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            stream.Position = Math.Max(0, stream.Length - 1024 * 1024);
            using (var reader = new StreamReader(stream))
            {
                var found = new Dictionary<string, string>();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length > 8192) continue;
                    try
                    {
                        var entry = json.Deserialize<ThreadName>(line);
                        Guid guid;
                        if (entry != null && Guid.TryParse(entry.id, out guid) && !string.IsNullOrWhiteSpace(entry.thread_name))
                            found[guid.ToString()] = TodayText.Clean(entry.thread_name, 120);
                    }
                    catch { }
                }
                names.Clear();
                foreach (var entry in found) names[entry.Key] = entry.Value;
            }
        }
        nameTime = index.LastWriteTimeUtc;
        nameSize = index.Length;
    }

    void Codex(string home, DateTime now, List<WorkItem> result)
    {
        var root = new DirectoryInfo(Path.Combine(home, "sessions"));
        if (!root.Exists) return;
        try { Titles(home); } catch { }
        if (now >= nextDiscovery)
        {
            // Resuming an old thread writes in its original date directory.
            paths = root.EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc >= now.AddHours(-24)).OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(100).Select(f => f.FullName).ToArray();
            foreach (string key in files.Keys.Except(paths, StringComparer.OrdinalIgnoreCase).ToList()) files.Remove(key);
            nextDiscovery = now.AddSeconds(12);
        }
        foreach (var path in paths)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.LastWriteTimeUtc < now.AddHours(-24)) continue;
                string stem = Path.GetFileNameWithoutExtension(path);
                Guid id;
                if (stem.Length < 36 || !Guid.TryParseExact(stem.Substring(stem.Length - 36), "D", out id)) continue;
                Rollout state;
                if (!files.TryGetValue(path, out state)) files[path] = state = new Rollout();
                Update(file, state);
                if (state.Stamp == DateTime.MinValue || state.Stamp < now.AddHours(-24)) continue;
                string key = id.ToString(), title;
                if (!names.TryGetValue(key, out title)) title = "Codex · " + key.Substring(key.Length - 6);
                WorkState status = state.State;
                if (status == WorkState.Running && state.Stamp < now.AddMinutes(-20)) status = WorkState.Quiet;
                result.Add(new WorkItem { Agent = "Codex", Id = key, Title = title, State = status, Updated = state.Stamp });
            }
            catch { }
        }
    }

    internal static WorkState ClaudeState(string status)
    {
        switch ((status ?? "").ToLowerInvariant())
        {
            case "busy": case "running": case "working": return WorkState.Running;
            case "idle": return WorkState.Idle;
            case "waiting": case "waiting_for_input": case "waiting_for_user": case "permission": case "needs_input":
                return WorkState.Waiting;
            default: return WorkState.Quiet;
        }
    }

    void Claude(string dir, List<WorkItem> result)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*.json"))
        {
            try
            {
                int pid;
                if (!int.TryParse(Path.GetFileNameWithoutExtension(file.Name), out pid) || file.Length > 65536) continue;
                var entry = json.Deserialize<ClaudeInfo>(File.ReadAllText(file.FullName));
                Guid id;
                if (entry == null || entry.pid != pid || !Guid.TryParse(entry.sessionId, out id) ||
                    (!string.IsNullOrEmpty(entry.kind) && entry.kind != "interactive")) continue;
                using (var process = Process.GetProcessById(pid))
                {
                    if (!Regex.IsMatch(process.ProcessName, "^(claude|node)$", RegexOptions.IgnoreCase) ||
                        process.StartTime.ToUniversalTime() > file.LastWriteTimeUtc.AddSeconds(2)) continue;
                }
                string title = TodayText.Clean(entry.name, 120);
                if (title.Length == 0 && !string.IsNullOrEmpty(entry.cwd))
                    title = TodayText.Clean(Path.GetFileName(entry.cwd.TrimEnd('\\', '/')), 100);
                long time = entry.statusUpdatedAt > 0 ? entry.statusUpdatedAt : entry.updatedAt;
                result.Add(new WorkItem {
                    Agent = "Claude", Id = id.ToString(), Title = title.Length > 0 ? title : "Claude · " + pid, Pid = pid,
                    State = ClaudeState(entry.status),
                    Updated = time > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(time).UtcDateTime : file.LastWriteTimeUtc
                });
            }
            catch { }
        }
    }

    public WorkItem[] Scan()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string home = Environment.GetEnvironmentVariable("CODEX_HOME");
        var result = new List<WorkItem>();
        try { Codex(string.IsNullOrWhiteSpace(home) ? Path.Combine(profile, ".codex") : home, DateTime.UtcNow, result); } catch { }
        string claude = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        try { Claude(Path.Combine(string.IsNullOrWhiteSpace(claude) ? Path.Combine(profile, ".claude") : claude, "sessions"), result); } catch { }
        return result.OrderBy(x => Math.Min(2, (int)x.State)).ThenByDescending(x => x.Updated)
            .GroupBy(x => x.Id).Select(x => x.First()).ToArray();
    }
}
