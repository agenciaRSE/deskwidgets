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
    readonly TodayBridge windows = new TodayBridge();
    WorkItem.Tracker activity = new WorkItem.Tracker();
    SessionAlerts alerts;
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 5000 };
    readonly System.Windows.Forms.Timer trayClick = new System.Windows.Forms.Timer { Interval = SystemInformation.DoubleClickTime + 15 };
    MailSnapshot.Tracker[] trackers;
    bool[] reading;
    DateTime[] nextRead;
    DateTime nextNews, nextWork, nextPaint;
    bool disposed, scanning, loaded, started;
    SynchronizationContext ui;
    TodayPanel panel;
    TodayBar taskbar;
    string accountFile, interestFile;
    public Interests Choices = new Interests();
    public bool InvalidInterests;

    public MailSnapshot[] Mail = new MailSnapshot[0];
    public WorkItem[] Work = new WorkItem[0];
    public NewsReader.Edition News = new NewsReader.Edition();
    public List<Headline> Saved = new List<Headline>();
    public bool InvalidAccounts, LoadingNews, WorkReady;
    internal string Cleaner = InboxCleanup.Script;
    internal bool Cleaning;
    internal DateTime CleanedUntil;
    public Action<string, string> Notify;
    public Action Updated;

    public bool SessionAlerts { get { return Settings.Bool("today.sessions", true); } }
    public bool MailAlerts { get { return Settings.Bool("today.mail", true); } }
    public bool Headlines { get { return Settings.Bool("today.news", true); } }
    public bool ShowButton { get { return Settings.Bool("today.taskbar", false); } }
    internal string Unread
    {
        get
        {
            if (!MailAlerts || Mail.Length == 0 || Mail.Any(m => m.State != MailState.Ready)) return null;
            long count = Mail.Sum(m => (long)m.Unread);
            return count > 99 ? "99+" : count.ToString();
        }
    }
    public string Badge
    {
        get { string n = Unread; return n == null || n == "0" ? "" : "  " + n; }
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

    public void Start(SynchronizationContext context, ContextMenuStrip menu)
    {
        ui = context;
        panel = new TodayPanel(this);
        panel.BindShortcut();
        taskbar = new TodayBar(context, this, menu);
        taskbar.Enable(ShowButton);
        clock.Tick += (s, e) => Tick(false);
        trayClick.Tick += (s, e) => { trayClick.Stop(); Toggle(); };
        if (Settings.Bool("today.active", false)) Enable();
        // The standard install exposes no IPC endpoint for the experimental provider.
        if (Settings.Bool("today.windows", false)) windows.Start(ui, () =>
        {
            if (!started) return; // A user must first enable Today in the desktop app.
            LoadNews();
            windows.Publish(this);
            Tick(false);
        });
    }

    void Enable()
    {
        if (started) return;
        started = true;
        alerts = new SessionAlerts((title, body) => { if (!disposed && SessionAlerts && Notify != null) Notify(title, body); });
        alerts.Enable(SessionAlerts);
        SetAccounts(Inbox.Load(Inbox.PathName, out accountFile, out InvalidAccounts));
        Choices = Interests.Load(Interests.PathName, out interestFile, out InvalidInterests);
        clock.Start();
        Tick(false);
    }

    void SetAccounts(Inbox[] boxes)
    {
        Mail = boxes.Select(x => new MailSnapshot { Account = x }).ToArray();
        nextRead = new DateTime[Mail.Length];
        reading = new bool[Mail.Length];
        trackers = Mail.Select(x => new MailSnapshot.Tracker()).ToArray();
    }

    internal bool SaveAccounts(Inbox[] boxes)
    {
        if (InvalidAccounts || !Inbox.Valid(boxes) || !TodayFiles.Save(Inbox.PathName, boxes, 16384, ref accountFile)) return false;
        SetAccounts(boxes);
        Tick(false);
        Repaint();
        return true;
    }

    internal bool SaveInterests(Interests value)
    {
        if (InvalidInterests || !value.Valid() || !TodayFiles.Save(Interests.PathName, value, 32768, ref interestFile)) return false;
        Choices = value;
        News = NewsReader.Load(false, value);
        nextNews = DateTime.UtcNow.AddSeconds(2);
        Repaint();
        return true;
    }

    public void ScheduleClick() { trayClick.Stop(); trayClick.Start(); }
    public void CancelClick() { trayClick.Stop(); }

    public void Toggle()
    {
        if (panel.Editing) return;
        if (panel.Visible) panel.Hide(); else Open();
    }

    public void ToggleButton()
    {
        Change("taskbar", !ShowButton);
        taskbar.Enable(ShowButton);
    }

    internal void ClickBar(Screen display)
    {
        if (panel.Editing) return;
        CancelClick();
        if (panel.Visible && Screen.FromControl(panel).DeviceName == display.DeviceName) panel.Hide();
        else Open(display);
    }

    public void Open() { Open(null); }

    void Open(Screen display)
    {
        if (disposed) return;
        if (panel.IsDisposed)
        {
            panel = new TodayPanel(this);
            panel.BindShortcut();
        }
        if (!started)
        {
            Settings.SetBool("today.active", true);
            Settings.Save();
            Enable();
        }
        LoadNews();
        panel.Present(display);
        Tick(false);
    }

    void LoadNews()
    {
        if (!loaded)
        {
            loaded = true;
            Saved = NewsReader.Saved();
            News = NewsReader.Load(false, Choices);
            if (News.Updated != DateTime.MinValue) nextNews = News.Updated.AddMinutes(30);
        }
    }

    public void Change(string key, bool value)
    {
        Settings.SetBool("today." + key, value);
        if (key == "sessions" && started)
        {
            alerts.Enable(value);
            activity = new WorkItem.Tracker();
            nextWork = DateTime.MinValue;
        }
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
        if (windows.Active) windows.Publish(this);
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
        var current = Mail;
        var box = current[index].Account;
        reading[index] = true;
        Background(() => InboxReader.Read(box), value =>
        {
            if (Mail != current) return; // A user edited or removed this account during the read.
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

    internal bool CanClean { get { return Mail.Any(m => m.Account.Type == "gmail") && System.IO.File.Exists(Cleaner); } }

    internal void CleanInbox()
    {
        if (Cleaning || DateTime.UtcNow < CleanedUntil || !CanClean) return;
        Cleaning = true;
        Repaint();
        string script = Cleaner;
        Background(() => InboxCleanup.Run(script), result =>
        {
            Cleaning = false;
            // The routine takes a few minutes in the cloud. Its own email reports the outcome.
            if (result != null && result.Active) CleanedUntil = DateTime.UtcNow.AddMinutes(3);
            if (Notify != null) Notify(L.T("Inbox cleanup", "Limpieza de Gmail"), result != null && !string.IsNullOrEmpty(result.mensaje) ? result.mensaje :
                L.T("No answer. Check whether it started before trying again.", "Sin respuesta. Comprueba si se ha lanzado antes de repetir."));
        });
    }

    void ScanWork()
    {
        scanning = true;
        Background(sessions.Scan, current =>
        {
            scanning = false;
            nextWork = DateTime.UtcNow.AddSeconds(4);
            if (current == null) return;
            Work = current;
            WorkReady = true;
            var changes = activity.Observe(current, DateTime.UtcNow);
            if (SessionAlerts)
                foreach (var item in changes.OrderBy(x => x.Updated)) alerts.Add(SessionNotice.FromWork(item));
        });
    }

    void Tick(bool manual)
    {
        DateTime now = DateTime.UtcNow;
        windows.Expire();
        bool viewing = panel.Visible || windows.Active;
        if (!scanning && (SessionAlerts || viewing) && (manual || now >= nextWork)) ScanWork();
        if (MailAlerts || viewing)
            for (int i = 0; i < Mail.Length; i++)
                if (!reading[i] && (manual || now >= nextRead[i])) ScanMail(i);
        if (!viewing) return;
        if (Headlines && !LoadingNews && (manual || now >= nextNews) && Choices.Feeds().Length != 0)
        {
            LoadingNews = true;
            var choices = Choices;
            Background(() => NewsReader.Load(true, choices), edition =>
            {
                LoadingNews = false;
                if (choices != Choices) return;
                if (edition != null) { News = edition; NewsReader.Cache(edition); }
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
        if (alerts != null) alerts.Dispose();
        windows.Dispose();
        clock.Dispose();
        trayClick.Dispose();
        if (taskbar != null) taskbar.Dispose();
        if (panel != null) panel.Dispose();
    }
}
