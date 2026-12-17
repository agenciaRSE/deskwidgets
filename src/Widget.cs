using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(18, 20, 26);
    public static readonly Color Text = Color.FromArgb(232, 234, 240);
    public static readonly Color Dim = Color.FromArgb(138, 144, 160);
    public static readonly Color Track = Color.FromArgb(40, 44, 54);
    public static readonly Color Hot = Color.FromArgb(56, 62, 76);
    public static readonly Color Blue = Color.FromArgb(76, 194, 255);
    public static readonly Color Violet = Color.FromArgb(167, 139, 250);
    public static readonly Color Green = Color.FromArgb(61, 220, 151);
    public static readonly Color Amber = Color.FromArgb(255, 190, 70);
    public static readonly Color Red = Color.FromArgb(255, 95, 95);

    // Load colour: green, amber from 60 %, red from 85 %.
    public static Color Load(double frac) { return frac < 0.6 ? Green : frac < 0.85 ? Amber : Red; }
}

static class Settings
{
    static readonly string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets");
    static readonly string file = Path.Combine(dir, "settings.ini");
    static readonly Dictionary<string, string> d = new Dictionary<string, string>();

    // Read by the UI timers and written from worker threads (kDrive pause): every access takes the lock.
    public static void Load()
    {
        try
        {
            foreach (var line in File.ReadAllLines(file))
            {
                int i = line.IndexOf('=');
                if (i > 0) lock (d) d[line.Substring(0, i)] = line.Substring(i + 1);
            }
        }
        catch { }
    }
    public static void Save()
    {
        try
        {
            string[] lines;
            lock (d) lines = d.Select(kv => kv.Key + "=" + kv.Value).ToArray();
            Directory.CreateDirectory(dir);
            lock (file) File.WriteAllLines(file, lines);
        }
        catch { }
    }
    public static string Get(string k) { string v; lock (d) return d.TryGetValue(k, out v) ? v : null; }
    public static void Set(string k, object v) { lock (d) d[k] = v.ToString(); }
    public static bool Bool(string k, bool def) { var v = Get(k); return v == null ? def : v == "1"; }
    public static void SetBool(string k, bool v) { lock (d) d[k] = v ? "1" : "0"; }
}

sealed class History
{
    readonly float[] v; int n, head;
    public History(int cap) { v = new float[cap]; }
    public int Count { get { return n; } }
    public int Capacity { get { return v.Length; } }
    public float this[int i] { get { return v[(head - n + i + v.Length) % v.Length]; } }
    public void Clear() { n = head = 0; }
    public void Push(float x) { v[head] = x; head = (head + 1) % v.Length; if (n < v.Length) n++; }
    public float Max() { float m = 0; for (int i = 0; i < n; i++) m = Math.Max(m, this[i]); return m; }
}

// Borderless, DPI-aware, draggable desktop panel. Subclasses draw in logical 96-dpi units.
abstract class Widget : Form
{
    protected readonly float S;
    protected readonly Font fTitle, fBig, fText, fSmall;
    protected RectangleF Btn;
    protected bool BtnHot;
    // Extra clickable zones with their own actions (close buttons, etc.), rebuilt each Draw.
    readonly List<KeyValuePair<RectangleF, Action>> zones = new List<KeyValuePair<RectangleF, Action>>();
    RectangleF hotZone;
    // Pin toggle in the top-right corner; right-aligned header items end at HeaderRight.
    protected readonly RectangleF Pin;
    protected float HeaderRight { get { return Pin.X - 6; } }
    readonly Font fIcon = new Font("Segoe MDL2 Assets", 12f, GraphicsUnit.Pixel);
    readonly ToolTip pinTip = new ToolTip();
    // Own flag: Form.TopMost only flips after SetWindowPos returns, too late for WM_WINDOWPOSCHANGING.
    bool pinned;
    readonly string id;
    readonly bool hasPos;
    readonly Timer timer = new Timer();
    static readonly StringFormat SF = (StringFormat)StringFormat.GenericTypographic.Clone();

    protected Widget(string id, int w, int h)
    {
        this.id = id;
        FormBorderStyle = FormBorderStyle.None;
        // Kept true on purpose: false makes WinForms parent the form to a hidden owner window, and an owned
        // window cannot stay topmost reliably. WS_EX_TOOLWINDOW (CreateParams) already hides it from the taskbar.
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        Text = "DeskWidgets " + id;
        using (var g = CreateGraphics()) S = g.DpiX / 96f;
        ClientSize = new Size((int)Math.Round(w * S), (int)Math.Round(h * S));
        Pin = new RectangleF(w - 16 - 20, 10, 20, 20);
        TopMost = pinned = Settings.Bool(id + ".topmost", Settings.Bool("topmost", false));

        fTitle = new Font("Segoe UI Semibold", 16f, GraphicsUnit.Pixel);
        fBig = new Font("Segoe UI Semibold", 21f, GraphicsUnit.Pixel);
        fText = new Font("Segoe UI", 13f, GraphicsUnit.Pixel);
        fSmall = new Font("Segoe UI", 11f, GraphicsUnit.Pixel);

        int x, y;
        if (int.TryParse(Settings.Get(id + ".x"), out x) && int.TryParse(Settings.Get(id + ".y"), out y)
            && Screen.AllScreens.Any(s => s.WorkingArea.Contains(x + 20, y + 20)))
        {
            Location = new Point(x, y);
            hasPos = true;
        }

        timer.Interval = 1000;
        timer.Tick += (s, e) => { GuardPin(); if (Visible) { Tick(); Invalidate(); } };
        VisibleChanged += (sender, args) => timer.Enabled = Visible;
    }

    public void ToggleVisibility()
    {
        if (Visible) Hide(); else Show();
        Settings.SetBool(id + ".visible", Visible);
        Settings.Save();
    }

    public void PlaceDefault(int x, int y) { if (!hasPos) Location = new Point(x, y); }

    // Pinned = above every window, to keep an eye on it while you work; otherwise it sits on the desktop.
    public bool Pinned
    {
        get { return pinned; }
        set
        {
            if (value == pinned) return;
            // Unpinning is also how you bring back a widget that fell behind: note what was covering it.
            if (!value && IsHandleCreated)
                PinGuard.Log(id + ": unpinned by the user; state: " + (PinGuard.Problem(Handle) ?? "ok")
                    + "; covered by: " + PinGuard.Covering(Handle) + "; " + PinGuard.Context());
            pinned = value;
            raises = 0; // pinning by hand also ends the 30 s slowdown of GuardPin
            nextGuard = DateTime.MinValue;
            // Windows refuses to raise a background process's window into the topmost band, and this widget never
            // activates, so it never counts as foreground. The click that got us here allows taking the foreground
            // for a moment: take it, raise the widget, then hand focus back to the app you were using.
            var prev = value ? Native.GetForegroundWindow() : IntPtr.Zero;
            if (value) Native.SetForegroundWindow(Handle);
            TopMost = value;
            Native.SetWindowPos(Handle, new IntPtr(value ? -1 : -2), 0, 0, 0, 0, 0x13 /* NOSIZE|NOMOVE|NOACTIVATE */);
            if (prev != IntPtr.Zero && prev != Handle) Native.SetForegroundWindow(prev);
            Settings.SetBool(id + ".topmost", value);
            Settings.Save();
            Invalidate();
        }
    }

    bool raising;
    string lastRequest = "none";
    DateTime nextGuard = DateTime.MinValue, lastRaise = DateTime.MinValue;
    int raises;

    // Puts a pinned widget back on top if something moved it behind normal windows, and logs when and why.
    // Runs on every foreground change, on every z-order change of this window and once a second.
    public void GuardPin()
    {
        if (!pinned || raising || !IsHandleCreated || !Visible || DateTime.Now < nextGuard) return;
        var problem = PinGuard.Problem(Handle);
        if (problem == null) return;
        // Something that keeps pushing it down: slow down to one try every 30 s instead of fighting over the screen.
        if ((DateTime.Now - lastRaise).TotalSeconds > 60) raises = 0;
        raises++;
        lastRaise = DateTime.Now;
        if (raises > 5) nextGuard = DateTime.Now.AddSeconds(30);
        string info = problem + "; covered by: " + PinGuard.Covering(Handle) + "; last z-order request: " + lastRequest + "; " + PinGuard.Context();
        raising = true;
        try { PinGuard.Raise(Handle); }
        finally { raising = false; }
        var after = PinGuard.Problem(Handle);
        PinGuard.Log(id + ": " + info + " -> " + (after == null ? "raised" : "NOT raised (" + after + ")"));
    }

    protected abstract void Tick();
    // A partial paint must preserve the hit targets from the last full frame.
    protected virtual bool DrawPartial(Graphics g, Rectangle clip) { return false; }

    protected static string FitText(Graphics g, string text, Font font, float width)
    {
        if (TW(g, text, font) <= width) return text;
        int lo = 0, hi = text.Length;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (TW(g, text.Substring(0, mid) + "…", font) <= width) lo = mid;
            else hi = mid;
        }
        if (lo > 0 && char.IsHighSurrogate(text[lo - 1])) lo--;
        return text.Substring(0, lo).TrimEnd() + "…";
    }

    protected abstract void Draw(Graphics g);
    protected virtual void OnButton() { }

    // Tool window (no Alt+Tab) that never steals focus from the app you are using.
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle = (cp.ExStyle | 0x80 | 0x08000000) & ~0x40000 /* no WS_EX_APPWINDOW */; return cp; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2, border = 0x00362C28; // DWMWCP_ROUND, BGR of Theme.Track-ish
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
        Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Tick(); Invalidate(); }

    protected override void WndProc(ref Message m)
    {
        // Desktop mode: keep the widget under every other window.
        if (m.Msg == 0x46 /* WM_WINDOWPOSCHANGING */ && !pinned)
        {
            var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
            wp.hwndInsertAfter = new IntPtr(1); // HWND_BOTTOM
            wp.flags &= ~4u;                    // clear SWP_NOZORDER
            Marshal.StructureToPtr(wp, m.LParam, false);
        }
        bool zChanged = false;
        if (pinned && !raising && (m.Msg == 0x46 || m.Msg == 0x47 /* WM_WINDOWPOSCHANGED */))
        {
            var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
            bool z = (wp.flags & 4) == 0; // no SWP_NOZORDER
            if (z && m.Msg == 0x46) lastRequest = PinGuard.Request(wp.hwndInsertAfter);
            zChanged = z && m.Msg == 0x47;
        }
        if (m.Msg == PinGuard.TaskbarCreated) PinGuard.Note("Explorer restarted");
        base.WndProc(ref m);
        // Posted, so whoever moved the window finishes first.
        if (zChanged && IsHandleCreated) BeginInvoke((Action)GuardPin);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        Settings.Set(id + ".x", Left);
        Settings.Set(id + ".y", Top);
        Settings.Save();
    }

    protected PointF Logical(Point p) { return new PointF(p.X / S, p.Y / S); }

    // For widgets whose content grows and shrinks: resize to the drawn height after this paint.
    protected void FitHeight(float logical)
    {
        int h = (int)Math.Round(logical * S);
        if (Math.Abs(h - ClientSize.Height) > 1 && IsHandleCreated)
            BeginInvoke((Action)(() => ClientSize = new Size(ClientSize.Width, h)));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var lp = Logical(e.Location);
        foreach (var z in zones) if (z.Key.Contains(lp)) { z.Value(); Invalidate(); return; }
        if (!Btn.IsEmpty && Btn.Contains(lp)) { OnButton(); Invalidate(); return; }
        Native.ReleaseCapture();
        Native.SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, new IntPtr(2) /* HTCAPTION */, IntPtr.Zero);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var lp = Logical(e.Location);
        RectangleF hz = RectangleF.Empty;
        foreach (var z in zones) if (z.Key.Contains(lp)) { hz = z.Key; break; }
        bool hot = (!Btn.IsEmpty && Btn.Contains(lp)) || !hz.IsEmpty;
        if (hot != (BtnHot || !hotZone.IsEmpty) || hz != hotZone)
        {
            if (hz == Pin) pinTip.Show(Pinned ? L.T("Unpin (back to the desktop)", "Soltar (volver al escritorio)") : L.T("Pin above other windows", "Fijar encima de las ventanas"), this, e.X, e.Y + (int)(20 * S));
            else if (hotZone == Pin) pinTip.Hide(this);
            BtnHot = !hz.IsEmpty ? false : (!Btn.IsEmpty && Btn.Contains(lp));
            hotZone = hz;
            Cursor = hot ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hotZone == Pin) pinTip.Hide(this);
        if (BtnHot || !hotZone.IsEmpty) { BtnHot = false; hotZone = RectangleF.Empty; Cursor = Cursors.Default; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.ScaleTransform(S, S);
        if (DrawPartial(g, e.ClipRectangle)) return;
        Btn = RectangleF.Empty;
        zones.Clear();
        Draw(g);
        DrawPin(g);
    }

    // Outline pin when free, filled blue pin on a tinted tile when pinned.
    void DrawPin(Graphics g)
    {
        zones.Add(new KeyValuePair<RectangleF, Action>(Pin, () => { Pinned = !Pinned; pinTip.Hide(this); }));
        bool on = Pinned, hot = hotZone == Pin;
        if (on || hot) Fill(g, Pin, 6, on ? Color.FromArgb(hot ? 70 : 40, Theme.Blue) : Theme.Hot);
        using (var b = new SolidBrush(on ? Theme.Blue : hot ? Theme.Text : Theme.Dim))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(on ? "" : "", fIcon, b, new RectangleF(Pin.X, Pin.Y + 1, Pin.Width, Pin.Height), sf);
    }

    // A clickable area with no drawing of its own (e.g. a row that expands).
    protected void Zone(RectangleF r, Action onClick) { zones.Add(new KeyValuePair<RectangleF, Action>(r, onClick)); }
    protected bool IsHot(RectangleF r) { return hotZone == r; }

    // A small pill button with its own action (e.g. "Close"). Registers a click zone.
    protected void ActionPill(Graphics g, RectangleF r, string label, Color c, Action onClick)
    {
        zones.Add(new KeyValuePair<RectangleF, Action>(r, onClick));
        bool hot = hotZone == r;
        Fill(g, r, r.Height / 2, hot ? Color.FromArgb(70, c) : Color.FromArgb(40, c));
        float tw = TW(g, label, fSmall);
        T(g, label, fSmall, c, r.X + (r.Width - tw) / 2, r.Y + (r.Height - 15) / 2);
    }

    // ---- drawing helpers (logical units) ----

    protected static float TW(Graphics g, string s, Font f) { return g.MeasureString(s, f, PointF.Empty, SF).Width; }

    protected static void T(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, SF);
    }
    protected static void TR(Graphics g, string s, Font f, Color c, float right, float y) { T(g, s, f, c, right - TW(g, s, f), y); }

    protected void Eyebrow(Graphics g, string s, float x, float y) { T(g, s, fSmall, Theme.Dim, x, y); }

    protected static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected static void Fill(Graphics g, RectangleF r, float rad, Color c)
    {
        using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
    }

    protected static void Bar(Graphics g, float x, float y, float w, float h, double frac, Color c)
    {
        Fill(g, new RectangleF(x, y, w, h), h / 2, Theme.Track);
        if (double.IsNaN(frac)) return;
        float fw = (float)(w * Math.Max(0, Math.Min(1, frac)));
        if (fw >= 1) Fill(g, new RectangleF(x, y, Math.Max(fw, h), h), h / 2, c);
    }

    protected static void Spark(Graphics g, RectangleF r, History h, float max, Color c, bool fill)
    {
        if (h.Count < 2 || max <= 0) return;
        float step = r.Width / (h.Capacity - 1);
        var pts = new PointF[h.Count];
        for (int i = 0; i < h.Count; i++)
            pts[i] = new PointF(r.Right - (h.Count - 1 - i) * step, r.Bottom - Math.Min(1f, h[i] / max) * r.Height);
        if (fill)
        {
            using (var path = new GraphicsPath())
            {
                path.AddLines(pts);
                path.AddLine(pts[pts.Length - 1], new PointF(pts[pts.Length - 1].X, r.Bottom));
                path.AddLine(new PointF(pts[pts.Length - 1].X, r.Bottom), new PointF(pts[0].X, r.Bottom));
                path.CloseFigure();
                var gr = RectangleF.Inflate(r, 0, 1);
                using (var b = new LinearGradientBrush(gr, Color.FromArgb(80, c), Color.FromArgb(0, c), 90f)) g.FillPath(b, path);
            }
        }
        using (var p = new Pen(c, 1.5f) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts);
    }

    protected static void Line(Graphics g, float x, float y, float w)
    {
        using (var p = new Pen(Theme.Track, 1f)) g.DrawLine(p, x, y, x + w, y);
    }

    protected void Button(Graphics g, RectangleF r, string label, bool enabled)
    {
        Btn = r;
        Fill(g, r, 7, BtnHot && enabled ? Theme.Hot : Theme.Track);
        float tw = TW(g, label, fText);
        T(g, label, fText, enabled ? Theme.Text : Theme.Dim, r.X + (r.Width - tw) / 2, r.Y + (r.Height - 17) / 2);
    }

    protected void Badge(Graphics g, string s, Color c, float right, float y)
    {
        float w = TW(g, s, fSmall) + 14;
        Fill(g, new RectangleF(right - w, y, w, 18), 9, Color.FromArgb(40, c));
        T(g, s, fSmall, c, right - w + 7, y + 2);
    }

    // Label above a value, used for metric columns.
    protected void Stat(Graphics g, string label, string value, Color c, float x, float y)
    {
        Eyebrow(g, label, x, y);
        T(g, value, fText, c, x, y + 14);
    }
}
