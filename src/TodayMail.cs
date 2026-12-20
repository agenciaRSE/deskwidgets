using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Web.Script.Serialization;

sealed class Inbox
{
    // Private per-machine opt-in, outside the settings and the public repository.
    public string Name { get; set; }
    public string Address { get; set; }
    public string Type { get; set; }
    public string Python { get; set; }
    public string Connector { get; set; }
    public string Server { get; set; }
    public string Webmail { get; set; }

    internal string OpenUrl
    {
        get
        {
            if (Type == "gmail")
                return "https://mail.google.com/mail/u/?authuser=" + Uri.EscapeDataString(Address) + "#inbox";
            return TodayText.WebLink(Webmail) ? Webmail : "ms-outlook://";
        }
    }

    internal static readonly string PathName = Path.Combine(NewsReader.Folder, "accounts.json");

    internal static Inbox[] Load(string path, out string raw, out bool invalid)
    {
        invalid = false;
        raw = null;
        try
        {
            raw = TodayFiles.Read(path, 16384);
            if (raw == null) return new Inbox[0];
            var boxes = new JavaScriptSerializer().Deserialize<Inbox[]>(raw);
            if (!Valid(boxes)) throw new InvalidDataException();
            foreach (var b in boxes) b.Name = TodayText.Clean(b.Name, 32);
            return boxes;
        }
        catch { invalid = true; return new Inbox[0]; }
    }

    internal static bool Valid(Inbox[] boxes)
    {
        if (boxes == null || boxes.Length > 4) return false;
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in boxes)
        {
            if (b == null || (b.Type != "imap" && b.Type != "gmail") || string.IsNullOrWhiteSpace(b.Address) ||
                b.Address.Length > 254 || !addresses.Add(b.Address) || TodayText.Clean(b.Name, 32).Length == 0) return false;
            try { if (new MailAddress(b.Address).Address != b.Address) return false; }
            catch (FormatException) { return false; }
        }
        return true;
    }
}

sealed class MailHeader
{
    public long uid { get; set; }
    public string from { get; set; }
    public string subject { get; set; }
    public string date { get; set; }
    public bool unread { get; set; }
    public DateTime Time
    {
        get
        {
            DateTimeOffset stamp;
            return DateTimeOffset.TryParse(Regex.Replace(date ?? "", @"\s*\([^)]*\)$", ""), CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out stamp) ? stamp.UtcDateTime : DateTime.MinValue;
        }
    }
}

enum MailState { Loading, Ready, OpenInbox, Unavailable, MissingConnector }

sealed class MailSnapshot
{
    public Inbox Account;
    public MailState State;
    public int Unread;
    public DateTime Checked;
    public MailHeader[] Messages = new MailHeader[0];

    public string Count
    {
        get
        {
            if (State != MailState.Ready) return "—";
            return Account.Type == "imap" && Unread == 100 ? "100+" : Unread.ToString();
        }
    }

    // One baseline per account. Only notify after a successful reading. Marking older
    // mail unread again is not a new delivery. Gmail only exposes a net change.
    internal sealed class Tracker
    {
        bool seen;
        long highest;
        int previous;
        public int Observe(MailSnapshot snapshot)
        {
            if (snapshot.State != MailState.Ready)
            {
                if (snapshot.State == MailState.OpenInbox) seen = false;
                return 0;
            }
            int added = snapshot.Account.Type == "gmail" ? Math.Max(0, snapshot.Unread - previous)
                : snapshot.Messages.Count(m => m.uid > highest && (highest > 0 || m.Time >= DateTime.UtcNow.AddMinutes(-10)));
            previous = snapshot.Unread;
            highest = Math.Max(highest, snapshot.Messages.Select(m => m.uid).DefaultIfEmpty().Max());
            bool notify = seen;
            seen = true;
            return notify ? added : 0;
        }
    }
}

// Read-only adapter for the user's existing imap-email-mcp. The connector handles
// TLS and the OS credential store. No passwords, message bodies, mail mutations or
// subprocess output in logs. Paths come only from the user's local opt-in file.
static class InboxReader
{
    public sealed class Envelope
    {
        public int id { get; set; }
        public Result result { get; set; }
    }
    public sealed class Result
    {
        public bool isError { get; set; }
        public Part[] content { get; set; }
    }
    public sealed class Part { public string text { get; set; } }

    internal static bool FileAt(string path, string expectedName)
    {
        return !string.IsNullOrEmpty(path) && Regex.IsMatch(path, @"^[A-Za-z]:[\\/]") &&
            path.IndexOfAny(new[] { '"', '\r', '\n' }) < 0 && File.Exists(path) &&
            string.Equals(Path.GetFileName(path), expectedName, StringComparison.OrdinalIgnoreCase);
    }

    internal static MailHeader[] Parse(string line)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 1000000 };
        var res = json.Deserialize<Envelope>(line);
        if (res == null || res.id != 2 || res.result == null || res.result.isError ||
            res.result.content == null || res.result.content.Length != 1) throw new InvalidDataException();
        var rows = json.Deserialize<MailHeader[]>(res.result.content[0].text);
        if (rows == null || rows.Length > 100) throw new InvalidDataException();
        foreach (MailHeader row in rows)
        {
            if (row == null || row.uid <= 0 || !row.unread) throw new InvalidDataException();
            string sender = row.from;
            try
            {
                var address = new MailAddress(sender);
                sender = address.DisplayName.Length > 0 ? address.DisplayName : address.Address;
            }
            catch { }
            row.from = TodayText.Clean(sender, 90);
            row.subject = TodayText.Clean(row.subject, 180);
        }
        return rows.OrderByDescending(row => row.uid).ToArray();
    }

    static MailHeader[] Search(Inbox account)
    {
        var start = new ProcessStartInfo {
            FileName = account.Python, Arguments = "-I -B \"" + account.Connector + "\"",
            WorkingDirectory = Path.GetDirectoryName(account.Connector), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardInput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        start.EnvironmentVariables["MAIL_USER"] = account.Address;
        start.EnvironmentVariables.Remove("MAIL_PASSWORD");
        start.EnvironmentVariables.Remove("IMAP_HOST");
        start.EnvironmentVariables.Remove("IMAP_PORT");
        if (!string.IsNullOrEmpty(account.Server))
        {
            if (Uri.CheckHostName(account.Server) != UriHostNameType.Dns) throw new InvalidDataException();
            start.EnvironmentVariables["IMAP_HOST"] = account.Server;
        }
        using (var proc = Process.Start(start))
        {
            try
            {
                var response = proc.StandardOutput.ReadToEndAsync();
                proc.BeginErrorReadLine();
                proc.StandardInput.WriteLine(@"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize"",""params"":{""protocolVersion"":""2025-06-18"",""capabilities"":{},""clientInfo"":{""name"":""DeskWidgets"",""version"":""" + Updates.Current.ToString(3) + @"""}}}");
                proc.StandardInput.WriteLine(@"{""jsonrpc"":""2.0"",""method"":""notifications/initialized""}");
                proc.StandardInput.WriteLine(@"{""jsonrpc"":""2.0"",""id"":2,""method"":""tools/call"",""params"":{""name"":""search_emails"",""arguments"":{""folder"":""INBOX"",""unseen_only"":true,""limit"":100}}}");
                proc.StandardInput.Close();
                if (!proc.WaitForExit(35000) || proc.ExitCode != 0 || !response.Wait(1500)) throw new IOException();
                var lines = response.Result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length != 2) throw new InvalidDataException();
                return Parse(lines[1]);
            }
            finally
            {
                try { if (!proc.HasExited) proc.Kill(); } catch { }
            }
        }
    }

    public static MailSnapshot Read(Inbox account)
    {
        var snapshot = new MailSnapshot { Account = account, State = MailState.Unavailable };
        try
        {
            if (account.Type == "gmail")
            {
                int? count = GmailTab.Count(account.Address);
                if (!count.HasValue) { snapshot.State = MailState.OpenInbox; return snapshot; }
                snapshot.Unread = count.Value;
            }
            else
            {
                if (!FileAt(account.Python, "python.exe") || !FileAt(account.Connector, "imap_mcp.py"))
                {
                    snapshot.State = MailState.MissingConnector;
                    return snapshot;
                }
                snapshot.Messages = Search(account);
                snapshot.Unread = snapshot.Messages.Length;
            }
            snapshot.Checked = DateTime.UtcNow;
            snapshot.State = MailState.Ready;
        }
        catch { }
        return snapshot;
    }
}

// A Gmail tab is a count-only source. Match the precise account and inbox caption,
// never a search, a message title, the all-mail folder or an unrelated account.
// Read browser chrome only. Do not visit documents, activate tabs or inspect cookies.
static class GmailTab
{
    delegate bool WindowVisitor(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor, IntPtr param);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder value, int size);

    internal static int? Parse(string label, string address)
    {
        string prefix = @"^(?:\((?<n>[\d., ]+)\)\s*)?(?:Inbox|Recibidos|Bandeja de entrada|Safata d'entrada|Bústia d'entrada)(?:\s*\((?<n>[\d., ]+)\))?\s+[-–—]\s+";
        var match = Regex.Match((label ?? "").Trim(), prefix + Regex.Escape(address) + @"\s+[-–—]\s+(?:Gmail|Google Mail|Correo de |Correu de |.*?\bMail\b)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        if (!match.Groups["n"].Success) return 0;
        int count;
        return int.TryParse(Regex.Replace(match.Groups["n"].Value, "[., ]", ""), out count) ? count : (int?)null;
    }

    static int? InWindow(AutomationElement window, string address)
    {
        var value = Parse(window.Current.Name, address);
        if (value.HasValue) return value;
        // The native browser tab strip is a Tab with TabItem children. Stop at
        // the document boundary, and keep the walk small even with many open tabs.
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<AutomationElement>();
        queue.Enqueue(window);
        for (int i = 0; i < 160 && queue.Count > 0; i++)
        {
            var parent = queue.Dequeue();
            for (var child = walker.GetFirstChild(parent); child != null && queue.Count < 240; child = walker.GetNextSibling(child))
            {
                var kind = child.Current.ControlType;
                if (kind == ControlType.Document || kind == ControlType.Edit || kind == ControlType.ToolBar) continue;
                if (kind == ControlType.TabItem)
                {
                    value = Parse(child.Current.Name, address);
                    if (value.HasValue) return value;
                }
                else if (kind != ControlType.Button && kind != ControlType.Text) queue.Enqueue(child);
            }
        }
        return null;
    }

    public static int? Count(string address)
    {
        var windows = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            var name = new StringBuilder(80);
            GetClassName(hwnd, name, name.Capacity);
            if (name.ToString() == "Chrome_WidgetWin_1" || name.ToString() == "MozillaWindowClass") windows.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        foreach (var hwnd in windows)
        {
            try
            {
                var window = AutomationElement.FromHandle(hwnd);
                using (var proc = Process.GetProcessById(window.Current.ProcessId))
                {
                    if (!Regex.IsMatch(proc.ProcessName, "^(chrome|msedge|firefox|brave|vivaldi)$", RegexOptions.IgnoreCase)) continue;
                }
                var count = InWindow(window, address);
                if (count.HasValue) return count;
            }
            catch { }
        }
        return null;
    }
}
