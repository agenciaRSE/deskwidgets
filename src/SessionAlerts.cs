using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Notification labels are separate from the work panel. A notice cannot
// launch a process, open a path, inject a command or change the settings.
sealed class SessionNotice
{
    internal string Key, Heading, Body;
    internal DateTime At;
    internal bool Direct, Waiting, Paired;

    static string Provider(string value)
    {
        switch (value)
        {
            case "codex": return "Codex";
            case "claude": return "Claude Code";
            case "ollama": return "Ollama";
            default: return null;
        }
    }

    static string Role(string value)
    {
        switch (value)
        {
            case "shell": return "Terminal";
            case "code": return L.T("Code", "Código");
            case "debug": return L.T("Debug", "Diagnóstico");
            case "review": return L.T("Review", "Revisión");
            case "plan": return L.T("Planning", "Planificación");
            default: return null;
        }
    }

    static string Result(string state)
    {
        switch (state)
        {
            case "ok": return L.T("Turn finished", "Turno terminado");
            case "error": return L.T("Failed", "Ha fallado");
            case "cancelled": return L.T("Stopped", "Se ha detenido");
            case "waiting": return L.T("Needs your input", "Te espera");
            default: return null;
        }
    }

    static string Label(string title, string id)
    {
        string clean = TodayText.Clean(title, 130);
        string suffix = id.Substring(Math.Max(0, id.Length - 6));
        if (clean.Length == 0) return L.T("Session ", "Sesión ") + suffix;
        return clean.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? clean : clean + " · " + suffix;
    }

    internal static SessionNotice FromWork(WorkItem item)
    {
        bool waiting = item.State == WorkState.Waiting;
        string state = waiting ? "waiting" : item.State == WorkState.Stopped ? "cancelled" : "ok";
        string agent = item.Agent == "Claude" ? "Claude Code" : item.Agent;
        return new SessionNotice {
            Key = agent + "/" + item.Id, Heading = agent + " · " + Result(state),
            Body = Label(item.Title, item.Id), At = item.Updated, Waiting = waiting
        };
    }

    public sealed class Packet
    {
        public string kind { get; set; }
        public string id { get; set; }
        public string title { get; set; }
        public string provider { get; set; }
        public string role { get; set; }
        public string state { get; set; }
        public uint slot { get; set; }
        public long at { get; set; }
    }

    internal static SessionNotice Parse(string json, DateTime now)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 2048) return null;
        try
        {
            var parser = new JavaScriptSerializer { MaxJsonLength = 2048, RecursionLimit = 3 };
            var p = parser.Deserialize<Packet>(json);
            if (p == null || string.IsNullOrEmpty(p.id)) return null;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(p.at).UtcDateTime;
            if (at < now.AddMinutes(-3) || at > now.AddSeconds(15)) return null;
            string provider = Provider(p.provider), role = Role(p.role), result = Result(p.state);
            if (provider == null || result == null || role == null || p.state == "waiting") return null;
            string body, key;
            if (p.kind == "terminal")
            {
                Guid id;
                if (p.role != "shell" || p.provider == "ollama" || !Guid.TryParseExact(p.id, "D", out id)) return null;
                key = provider + "/" + id;
                body = Label(p.title, id.ToString());
            }
            else
            {
                uint id;
                if (!uint.TryParse(p.id, NumberStyles.None, CultureInfo.InvariantCulture, out id)) return null;
                if (p.kind == "compare" && p.slot < 4)
                    body = L.T("Compare · Session ", "Comparar · Sesión ") + "ABCD"[(int)p.slot];
                else if (p.kind == "assistant")
                    body = L.T("Assistant · Request ", "Asistente · Consulta ") + id;
                else return null;
                body += " · " + role;
                key = "Nexo/" + p.kind + "/" + id;
            }
            return new SessionNotice { Key = key, Direct = true, At = at, Body = body,
                Heading = "Nexo · " + provider + " · " + result };
        }
        catch (Exception) { return null; }
    }
}

// One balloon per session. A fast notification from Nexo and the slower
// work-panel scan can describe the same turn. Pair them one-to-one, never
// merging two distinct turns received over the same channel.
sealed class SessionQueue
{
    readonly List<SessionNotice> recent = new List<SessionNotice>();
    readonly List<SessionNotice> pending = new List<SessionNotice>();

    internal int Count { get { return pending.Count; } }

    internal void Clear()
    {
        pending.Clear();
        recent.Clear();
    }

    internal void Add(SessionNotice item, DateTime now)
    {
        if (item == null || pending.Count >= 128) return;
        recent.RemoveAll(x => x.At < now.AddMinutes(-3));
        if (recent.Any(x => x.Key == item.Key && x.Direct == item.Direct &&
            x.At == item.At && x.Waiting == item.Waiting)) return;
        if (!item.Waiting)
        {
            // Claude's idle marker follows the last answer. Codex reports the
            // same timestamp to both readers.
            int delta = item.Key.StartsWith("Claude Code/", StringComparison.Ordinal) ? 12000 : 1000;
            var other = recent.Where(x => !x.Waiting && !x.Paired && x.Key == item.Key &&
                x.Direct != item.Direct && Math.Abs((item.At - x.At).TotalMilliseconds) <= delta)
                .OrderBy(x => Math.Abs((item.At - x.At).TotalMilliseconds)).FirstOrDefault();
            if (other != null)
            {
                other.Paired = item.Paired = true;
                if (item.Direct)
                {
                    int index = pending.IndexOf(other);
                    if (index >= 0) pending[index] = item;
                }
                recent.Add(item);
                return;
            }
        }
        pending.Add(item);
        recent.Add(item);
    }

    internal SessionNotice Take(bool unlocked)
    {
        if (!unlocked || pending.Count == 0) return null;
        var item = pending[0];
        pending.RemoveAt(0);
        return item;
    }
}

// Local, one-way notifications. The listener exists only while session
// notifications are enabled. Nothing is written to disk or sent over HTTP.
sealed class NexoReceiver : NativeWindow, IDisposable
{
    internal const string Caption = "DeskWidgets.Nexo.v1";
    readonly Action<SessionNotice> receive;

    [StructLayout(LayoutKind.Sequential)]
    struct CopyData
    {
        internal IntPtr Kind;
        internal int Size;
        internal IntPtr Bytes;
    }

    internal NexoReceiver(Action<SessionNotice> target, string caption)
    {
        receive = target;
        CreateHandle(new CreateParams { Caption = caption, Parent = new IntPtr(-3) });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg != 0x004A) { base.WndProc(ref m); return; }
        m.Result = IntPtr.Zero;
        if (m.LParam == IntPtr.Zero) return;
        try
        {
            var data = (CopyData)Marshal.PtrToStructure(m.LParam, typeof(CopyData));
            if (data.Kind != new IntPtr(0x4e584f31) || data.Size < 2 || data.Size > 2048 || data.Bytes == IntPtr.Zero) return;
            var bytes = new byte[data.Size];
            Marshal.Copy(data.Bytes, bytes, 0, bytes.Length);
            var notice = SessionNotice.Parse(new UTF8Encoding(false, true).GetString(bytes), DateTime.UtcNow);
            if (notice == null) return;
            receive(notice);
            m.Result = new IntPtr(1);
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}

sealed class SessionAlerts : IDisposable
{
    readonly Timer timer = new Timer { Interval = 500 };
    readonly SessionQueue queue = new SessionQueue();
    readonly Action<string, string> notify;
    NexoReceiver receiver;
    DateTime next;
    bool enabled;

    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder info, int length, out int needed);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr handle);

    static bool Unlocked()
    {
        // Never put a session title in a new balloon on the lock screen.
        IntPtr desktop = OpenInputDesktop(0, false, 1);
        if (desktop == IntPtr.Zero) return false;
        try
        {
            var name = new StringBuilder(128);
            int needed;
            return GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out needed)
                && name.ToString().Equals("Default", StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseDesktop(desktop); }
    }

    internal SessionAlerts(Action<string, string> show)
    {
        notify = show;
        timer.Tick += (s, e) => Drain();
    }

    internal void Enable(bool value)
    {
        if (enabled == value) return;
        enabled = value;
        if (enabled)
        {
            try { receiver = new NexoReceiver(Add, NexoReceiver.Caption); }
            catch (System.ComponentModel.Win32Exception) { } // The local scanner still works.
        }
        else
        {
            if (receiver != null) receiver.Dispose();
            receiver = null;
            timer.Stop();
            queue.Clear();
        }
    }

    internal void Add(SessionNotice item)
    {
        if (!enabled) return;
        queue.Add(item, DateTime.UtcNow);
        if (queue.Count > 0) timer.Start();
    }

    void Drain()
    {
        if (DateTime.UtcNow < next) return;
        var item = queue.Take(Unlocked());
        if (item == null) return;
        next = DateTime.UtcNow.AddSeconds(9);
        if (queue.Count == 0) timer.Stop();
        notify(item.Heading, item.Body);
    }

    public void Dispose()
    {
        Enable(false);
        timer.Dispose();
    }
}
