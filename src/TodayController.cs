using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

// A single UI-thread owner. Each data source can fail, retry or be disabled
// independently. Background work never calls into the form or notification area.
sealed class TodayController : IDisposable
{
    readonly TodaySessions sessions = new TodaySessions();
    readonly WorkItem.Tracker activity = new WorkItem.Tracker();
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 5000 };
    readonly System.Windows.Forms.Timer trayClick = new System.Windows.Forms.Timer { Interval = SystemInformation.DoubleClickTime + 15 };
    MailSnapshot.Tracker[] trackers;
    bool[] reading;
    DateTime[] nextRead;
    DateTime nextNews, nextWork, nextPaint;
    bool disposed, scanning, loaded, started;
    SynchronizationContext ui;
    TodayPanel panel;

    public MailSnapshot[] Mail = new MailSnapshot[0];
    public WorkItem[] Work = new WorkItem[0];
    public NewsReader.Edition News = new NewsReader.Edition();
    public List<Headline> Saved = new List<Headline>();
    public bool InvalidAccounts, LoadingNews, WorkReady;
    public Action<string, string> Notify;
    public Action Updated;

    public bool SessionAlerts { get { return Settings.Bool("today.sessions", true); } }
    public bool MailAlerts { get { return Settings.Bool("today.mail", true); } }
    public bool Headlines { get { return Settings.Bool("today.news", true); } }
    public string Badge
    {
        get
        {
            if (!started || !MailAlerts || Mail.Length == 0 || Mail.Any(m => m.State != MailState.Ready)) return "";
            long count = Mail.Sum(m => (long)m.Unread);
            return count == 0 ? "" : "  " + (count > 99 ? "99+" : count.ToString());
        }
    }

    public string TrayText
    {
        get
        {
            string label = "DeskWidgets · " + L.T("Today", "Hoy");
            if (Badge.Length > 0) label += Badge + L.T(" unread", " sin leer");
            if (HasShortcut) label += " · Ctrl+Alt+W";
            return label;
        }
    }
    public bool HasShortcut { get { return panel != null && panel.HasShortcut; } }

    public void Start(SynchronizationContext context)
    {
        ui = context;
        panel = new TodayPanel(this);
        panel.BindShortcut();
        clock.Tick += (s, e) => Tick(false);
        trayClick.Tick += (s, e) => { trayClick.Stop(); Toggle(); };
        if (Settings.Bool("today.active", false)) Enable();
    }

    void Enable()
    {
        if (started) return;
        started = true;
        Mail = Inbox.Load(out InvalidAccounts).Select(x => new MailSnapshot { Account = x }).ToArray();
        nextRead = new DateTime[Mail.Length];
        reading = new bool[Mail.Length];
        trackers = Mail.Select(x => new MailSnapshot.Tracker()).ToArray();
        clock.Start();
        Tick(false);
    }

    public void ScheduleClick() { trayClick.Stop(); trayClick.Start(); }
    public void CancelClick() { trayClick.Stop(); }

    public void Toggle()
    {
        if (panel.Visible) panel.Hide(); else Open();
    }

    public void Open()
    {
        if (disposed) return;
        if (!started)
        {
            Settings.SetBool("today.active", true);
            Settings.Save();
            Enable();
        }
        if (!loaded)
        {
            loaded = true;
            Saved = NewsReader.Saved();
            News = NewsReader.Load(false);
            if (News.Updated != DateTime.MinValue) nextNews = News.Updated.AddMinutes(30);
        }
        panel.Present();
        Tick(false);
    }

    public void Change(string key, bool value)
    {
        Settings.SetBool("today." + key, value);
        Settings.Save();
        if (started) Tick(false);
        Repaint();
    }

    public void Refresh()
    {
        if (started) Tick(true);
    }

    void Repaint()
    {
        if (panel != null && panel.Visible) panel.Redraw();
        if (Updated != null) Updated();
    }

    void Background<T>(Func<T> read, Action<T> apply) where T : class
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            T data = null;
            try { data = read(); } catch { }
            try
            {
                ui.Post(unused =>
                {
                    if (disposed) return;
                    apply(data);
                    Repaint();
                }, null);
            }
            catch (InvalidOperationException) { }
        });
    }

    void ScanMail(int index)
    {
        var box = Mail[index].Account;
        reading[index] = true;
        Background(() => InboxReader.Read(box), value =>
        {
            reading[index] = false;
            var snapshot = value ?? new MailSnapshot { Account = box, State = MailState.Unavailable };
            nextRead[index] = DateTime.UtcNow.AddSeconds(box.Type == "gmail" ? 45 : 120);
            Mail[index] = snapshot;
            int count = trackers[index].Observe(snapshot);
            if (count > 0 && MailAlerts && Notify != null)
            {
                // In particular, never put a sender, subject or session title on the lock screen.
                Notify(box.Name, count == 1 ? L.T("One more unread email", "Un correo más sin leer")
                    : count + L.T(" more unread emails", " correos más sin leer"));
            }
        });
    }

    void ScanWork()
    {
        scanning = true;
        Background(sessions.Scan, current =>
        {
            scanning = false;
            nextWork = DateTime.UtcNow.AddSeconds(8);
            if (current == null) return;
            Work = current;
            WorkReady = true;
            var changes = activity.Observe(current, DateTime.UtcNow);
            if (!SessionAlerts || changes.Count == 0 || Notify == null) return;
            var first = changes[0];
            string line = first.State == WorkState.Waiting ? L.T("A session needs your input", "Una sesión espera tu respuesta")
                : first.State == WorkState.Stopped ? L.T("A session stopped", "Se ha detenido una sesión")
                : L.T("A session finished its turn", "Una sesión ha terminado su turno");
            if (changes.Count > 1) line += "  +" + (changes.Count - 1);
            Notify(first.Agent, line);
        });
    }

    void Tick(bool manual)
    {
        DateTime now = DateTime.UtcNow;
        if (!scanning && (SessionAlerts || panel.Visible) && (manual || now >= nextWork)) ScanWork();
        if (MailAlerts || panel.Visible)
            for (int i = 0; i < Mail.Length; i++)
                if (!reading[i] && (manual || now >= nextRead[i])) ScanMail(i);
        if (!panel.Visible) return;
        if (Headlines && !LoadingNews && (manual || now >= nextNews))
        {
            LoadingNews = true;
            Background(() => NewsReader.Load(true), edition =>
            {
                LoadingNews = false;
                if (edition != null) News = edition;
                nextNews = DateTime.UtcNow.AddMinutes(edition == null || edition.Online == 0 ? 5 : 30);
            });
            Repaint();
        }
        if (manual || now >= nextPaint)
        {
            nextPaint = now.AddSeconds(30);
            Repaint();
        }
    }

    public bool Bookmark(Headline story)
    {
        var result = Saved.Where(x => x.Url != story.Url).ToList();
        if (result.Count == Saved.Count)
        {
            if (result.Count >= 100) return false;
            result.Insert(0, story);
        }
        if (!NewsReader.Save(result)) return false;
        Saved = result;
        Repaint();
        return true;
    }

    public void Dispose()
    {
        disposed = true;
        clock.Dispose();
        trayClick.Dispose();
        if (panel != null) panel.Dispose();
    }
}
