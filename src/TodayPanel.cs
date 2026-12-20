using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using C = TodaySurface;

sealed partial class TodayPanel : Form
{
    const int ShortcutId = 0x1742;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int key, ref int value, int size);

    readonly TodayController data;
    readonly ToolTip tips = new ToolTip { InitialDelay = 440, AutoPopDelay = 9000, ReshowDelay = 150 };
    readonly Dictionary<string, TodayButton> buttons = new Dictionary<string, TodayButton>();
    readonly HashSet<string> current = new HashSet<string>();
    readonly Timer messageTimer = new Timer { Interval = 3200 };
    public bool HasShortcut { get; private set; }
    Bitmap frame;
    float scale = 1;
    int width, height, workOffset, newsOffset, mailOffset, sourceOffset;
    int mailIndex = -1;
    bool pinned, configuring, sources, activeOnly, building;
    internal bool Editing { get; private set; }
    enum Page { Preferences, Accounts, Interests, Channels }
    Page preferences;
    int channelOffset;
    int section;
    Topic topic;
    string message;
    Rectangle activityArea, newsArea, mailArea;
    Action<int> wheelWork, wheelNews, wheelMail, wheelSources;

    public TodayPanel(TodayController model)
    {
        data = model;
        Text = AccessibleName = "DeskWidgets · " + L.T("Today", "Hoy");
        AccessibleRole = AccessibleRole.Dialog;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = C.Canvas;
        SetStyle(ControlStyles.Opaque, true);
        pinned = Settings.Bool("today.keep", false);
        messageTimer.Tick += (s, e) => { messageTimer.Stop(); message = null; Redraw(); };
    }

    public void BindShortcut()
    {
        // Do not take a system shortcut or intercept the keyboard. Registration fails cleanly if occupied.
        HasShortcut = RegisterHotKey(Handle, ShortcutId, 0x4003, (uint)Keys.W);
        try { int rounded = 2; DwmSetWindowAttribute(Handle, 33, ref rounded, 4); } catch { }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312 && m.WParam.ToInt32() == ShortcutId) { data.Toggle(); return; }
        // A shell WM_CLOSE can arrive without a WinForms UserClosing reason.
        // Keep the handle that owns the shortcut until the controller exits.
        if (m.Msg == 0x10 && !Disposing && !IsDisposed) { if (!Editing) Hide(); return; }
        base.WndProc(ref m);
        if ((m.Msg == 0x7e || m.Msg == 0x2e0) && Visible && !IsDisposed)
            BeginInvoke((Action)(() => { if (Visible) Fit(Screen.FromControl(this).WorkingArea); }));
    }

    internal static Rectangle Placement(Rectangle area, float dpi)
    {
        int pad = Math.Max(4, (int)Math.Round(12 * dpi));
        int w = Math.Min((int)Math.Round(980 * dpi), area.Width - 2 * pad);
        int h = Math.Min((int)Math.Round(754 * dpi), area.Height - 2 * pad);
        return new Rectangle(area.Left + pad, area.Bottom - h - pad, w, h);
    }

    void Fit(Rectangle area)
    {
        float dpi;
        using (var g = CreateGraphics()) dpi = g.DpiX / 96f;
        var target = Placement(area, dpi);
        scale = Math.Max(.5f, Math.Min(dpi, Math.Min(target.Width / 320f, target.Height / 406f)));
        Bounds = target;
        Redraw();
    }

    public void Present(Screen display)
    {
        if (Editing) return;
        if (!Visible)
        {
            mailIndex = -1;
            preferences = Page.Preferences;
            configuring = sources = false;
            Fit((display ?? Screen.FromPoint(Cursor.Position)).WorkingArea);
            Show();
        }
        else if (display != null) Fit(display.WorkingArea);
        else Redraw();
        Activate();
        BringToFront();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!pinned && !Editing && Visible && !Disposing) Hide();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.Escape)
        {
            if (configuring || sources) GoBack();
            else if (mailIndex >= 0) { mailIndex = -1; Redraw(); }
            else Hide();
            return true;
        }
        if (key == Keys.F5 || key == (Keys.Control | Keys.R)) { data.Refresh(); return true; }
        if (key == (Keys.Control | Keys.S)) { Choose(Topic.Saved); return true; }
        if (key == (Keys.Control | Keys.Tab) && width < 832)
        {
            CycleSection(section + 1);
            return true;
        }
        if (key == Keys.PageDown || key == Keys.PageUp)
        {
            var scroll = sources ? wheelSources : wheelNews ?? wheelWork;
            if (scroll != null) scroll(key == Keys.PageDown ? 1 : -1);
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var point = new Point((int)(e.X / scale), (int)(e.Y / scale));
        Action<int> scroll = sources ? wheelSources : activityArea.Contains(point) ? wheelWork :
            newsArea.Contains(point) ? wheelNews : mailArea.Contains(point) ? wheelMail : null;
        if (scroll != null && e.Delta != 0) scroll(e.Delta < 0 ? 1 : -1);
    }

    void Flash(string value)
    {
        message = value;
        messageTimer.Stop();
        messageTimer.Start();
        Redraw();
    }

    void OpenLink(string url)
    {
        if (!TodayText.WebLink(url) && url != "ms-outlook://" && !ValidThread(url)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Flash(L.T("Could not open this link", "No se pudo abrir el enlace")); }
    }

    static bool ValidThread(string url)
    {
        const string prefix = "codex://threads/";
        Guid guid;
        return url != null && url.StartsWith(prefix, StringComparison.Ordinal) &&
            Guid.TryParseExact(url.Substring(prefix.Length), "D", out guid);
    }

    void Hit(string key, string label, int x, int y, int w, int h, Action run)
    {
        if (run == null || !current.Add(key)) return;
        TodayButton button;
        if (!buttons.TryGetValue(key, out button))
        {
            buttons[key] = button = new TodayButton { Name = key, BackColor = C.Card };
            Controls.Add(button);
        }
        var bounds = Rectangle.FromLTRB(Pixels(x), Pixels(y), Pixels(x + w), Pixels(y + h));
        button.Page = frame;
        if (button.Bounds != bounds) button.Bounds = bounds;
        if (button.AccessibleName != label)
        {
            button.AccessibleName = label;
            tips.SetToolTip(button, label);
        }
        button.Run = run;
        button.TabIndex = current.Count - 1;
        button.Invalidate();
    }

    int Pixels(int value) { return (int)Math.Round(value * scale); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (frame == null) e.Graphics.Clear(C.Canvas);
        else e.Graphics.DrawImageUnscaled(frame, 0, 0);
    }

    // Build the next frame before changing the controls. Refreshes reuse the same
    // focused button and do not steal focus or reset the current page.
    internal void Redraw()
    {
        if (IsDisposed || Disposing || building || ClientSize.Width < 100 || ClientSize.Height < 100) return;
        building = true;
        SuspendLayout();
        Bitmap previous = frame;
        try
        {
            width = (int)Math.Floor(ClientSize.Width / scale);
            height = (int)Math.Floor(ClientSize.Height / scale);
            if (frame == null || frame.Size != ClientSize)
                frame = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
            current.Clear();
            wheelNews = wheelWork = wheelMail = wheelSources = null;
            activityArea = newsArea = mailArea = Rectangle.Empty;
            using (var c = new C(frame, scale))
            {
                Draw(c);
                using (var edge = new Pen(C.Edge, 1 / scale))
                    c.G.DrawRectangle(edge, 0, 0, width - 1, height - 1);
            }
            foreach (var key in buttons.Keys.Where(k => !current.Contains(k)).ToList())
            {
                var old = buttons[key];
                tips.SetToolTip(old, null);
                old.Dispose();
                buttons.Remove(key);
            }
        }
        finally
        {
            if (previous != null && previous != frame) previous.Dispose();
            ResumeLayout(false);
            building = false;
        }
        Invalidate(true);
    }

    void HeaderButton(C c, string id, string label, int x, int y, bool on, Action click)
    {
        if (on) c.Box(x + 1, y + 1, 32, 32, C.Soft, 8);
        c.Icon(id, x + 8, y + 8, 18, on ? C.Blue : C.Muted);
        Hit(id, label, x, y, 34, 34, click);
    }

    int SectionCount { get { return height < 572 ? 3 : 2; } }

    void CycleSection(int index)
    {
        sources = configuring = false;
        section = (index + SectionCount) % SectionCount;
        Redraw();
    }

    void Choose(Topic which)
    {
        sources = configuring = false;
        if (width < 832) section = SectionCount - 1;
        topic = which;
        newsOffset = 0;
        Redraw();
    }

    void Draw(C c)
    {
        bool narrow = width < 832;
        int pad = narrow ? 12 : 18;
        int full = width - 2 * pad;
        int top = narrow ? 62 : 70;
        int bottom = height - 42;
        int action = width - pad - 34;
        c.Mark(pad + 3, narrow ? 16 : 20);
        string title = L.T("Today", "Hoy");
        c.Text(title, pad + 43, 0, 85, top - 1, 25, C.White, true);
        int dateX = pad + 43 + (int)c.Width(title, 25, true) + 16;
        int room = action - 120 - dateX;
        if (room >= 64)
        {
            var culture = CultureInfo.GetCultureInfo(L.Es ? "es-ES" : "en-US");
            string date = DateTime.Now.ToString(room < 246 ? (L.Es ? "d MMM" : "MMM d") :
                L.T("dddd, MMMM d", "dddd, d 'de' MMMM"), culture);
            c.Text(char.ToUpper(date[0], culture) + date.Substring(1), dateX, 2, room, top - 1, 14, C.Muted);
        }
        HeaderButton(c, "refresh", L.T("Refresh", "Actualizar") + " · F5", action - 114, top / 2 - 17, data.LoadingNews, data.Refresh);
        HeaderButton(c, "pin", pinned ? L.T("Close on focus loss", "Cerrar al cambiar de ventana") :
            L.T("Keep open", "Mantener abierto"), action - 76, top / 2 - 17, pinned, () =>
            {
                pinned = !pinned;
                data.Change("keep", pinned);
            });
        HeaderButton(c, "settings", L.T("Preferences", "Preferencias"), action - 38, top / 2 - 17, configuring,
            () => { preferences = Page.Preferences; configuring = !configuring; sources = false; Redraw(); });
        HeaderButton(c, "close", L.T("Close", "Cerrar") + " · Esc", action, top / 2 - 17, false, Hide);

        if (configuring || sources)
        {
            int w = Math.Min(full, 650);
            var card = new Rectangle((width - w) / 2, top, w, bottom - top);
            if (sources) DrawSources(c, card);
            else if (preferences == Page.Accounts) Accounts(c, card);
            else if (preferences == Page.Interests) Topics(c, card);
            else if (preferences == Page.Channels) Channels(c, card);
            else Preferences(c, card);
        }
        else
        {
            if (narrow)
            {
                section = Math.Min(section, SectionCount - 1);
                string[] labels = SectionCount == 2 ? new[] { L.T("Activity", "Actividad"), L.T("News", "Actualidad") } :
                    new[] { L.T("Mail", "Correo"), L.T("Sessions", "Sesiones"), L.T("News", "Actualidad") };
                int unit = full / labels.Length;
                c.Box(pad, top, full, 36, C.Soft, 9);
                for (int i = 0; i < labels.Length; i++)
                {
                    int item = i, x = pad + unit * i;
                    if (i == section) c.Box(x + 3, top + 3, unit - 6, 30, Color.FromArgb(56, 76, 104), 7);
                    c.Text(labels[i], x, top, unit, 36, 13, i == section ? C.White : C.Muted, true, 1);
                    Hit("section" + i, labels[i], x, top, unit, 36, () => CycleSection(item));
                }
                top += 46;
            }
            int left = narrow ? full : Math.Min(385, (int)(full * .405f));
            int right = narrow ? pad : pad + left + 14;
            bool separate = narrow && SectionCount == 3;
            if (!narrow || section == 0)
            {
                int mailHeight = 62 + Math.Max(2, data.Mail.Length) * 65;
                if (separate) mailHeight = bottom - top;
                else mailHeight = Math.Min(mailHeight, (bottom - top) / 2);
                mailArea = new Rectangle(pad, top, left, mailHeight);
                DrawMail(c, mailArea);
            }
            if (!narrow || (separate ? section == 1 : section == 0))
            {
                int start = separate ? top : mailArea.Bottom + 14;
                activityArea = new Rectangle(pad, start, left, bottom - start);
                DrawActivity(c, activityArea);
            }
            if (!narrow || section == SectionCount - 1)
            {
                newsArea = new Rectangle(right, top, width - pad - right, bottom - top);
                DrawNews(c, newsArea);
            }
        }

        int foot = height - 39;
        if (message != null)
        {
            c.Text(message, pad + 2, foot, full - 4, 34, 12, C.Gold, true);
            return;
        }
        bool stale = data.News.Online == 0;
        var updated = data.News.Updated;
        string time = updated == DateTime.MinValue ? "" : L.Time(updated.ToLocalTime());
        if (updated != DateTime.MinValue && updated.ToLocalTime().Date != DateTime.Today)
            time = TodayText.Ago(updated) + " · " + time;
        string state = !data.Headlines ? L.T("News paused", "Noticias en pausa") :
            data.LoadingNews ? L.T("Updating news…", "Actualizando noticias…") :
            updated == DateTime.MinValue ? L.T("No recent headlines", "Sin titulares recientes") :
            (stale ? L.T("Saved copy", "Copia local") : L.T("News", "Noticias")) + " · " + time;
        c.Dot(pad + 6, foot + 17, 3, data.LoadingNews ? C.Blue : stale || !data.Headlines ? C.Gold : C.Green);
        string more = L.T("Sources", "Fuentes");
        if (data.News.Batches.Length > 0 && !narrow && data.News.Online > 0)
            more += "  " + data.News.Online + "/" + data.News.Batches.Length;
        int moreWidth = (int)c.Width(more, 12, true) + 24;
        int moreX = narrow ? width - pad - moreWidth : pad + Math.Min(270, (int)c.Width(state, 12, false) + 36);
        c.Text(state, pad + 17, foot, moreX - pad - 19, 34, 12, C.Muted);
        c.Text(more, moreX, foot, moreWidth, 34, 12, C.Blue, true, 1);
        Hit("sources", more, moreX, foot, moreWidth, 34, () => { sources = !sources; configuring = false; sourceOffset = 0; Redraw(); });
        if (!narrow) c.Text(HasShortcut ? "Ctrl + Alt + W" : "DeskWidgets", width - pad - 165, foot, 160, 34, 12, C.Muted, false, 2);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (HasShortcut && IsHandleCreated) UnregisterHotKey(Handle, ShortcutId);
            HasShortcut = false;
            tips.Dispose();
            messageTimer.Dispose();
            if (frame != null) frame.Dispose();
        }
        base.Dispose(disposing);
    }
}
