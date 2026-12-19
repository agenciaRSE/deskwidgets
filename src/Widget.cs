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
    public static readonly Color Bg = Color.FromArgb(14, 21, 33);
    public static readonly Color Text = Color.FromArgb(241, 246, 254);
    public static readonly Color Dim = Color.FromArgb(178, 194, 215);
    public static readonly Color Track = Color.FromArgb(50, 64, 83);
    public static readonly Color Hot = Color.FromArgb(62, 82, 105);
    public static readonly Color Blue = Color.FromArgb(100, 210, 255);
    public static readonly Color Violet = Color.FromArgb(193, 169, 255);
    public static readonly Color Green = Color.FromArgb(95, 231, 183);
    public static readonly Color Amber = Color.FromArgb(255, 202, 110);
    public static readonly Color Red = Color.FromArgb(255, 131, 143);

    // Load colour: green, amber from 60 %, red from 85 %.
    public static Color Load(double frac) { return double.IsNaN(frac) ? Dim : frac < 0.6 ? Green : frac < 0.85 ? Amber : Red; }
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
    protected float S;
    readonly float dpiScale;
    Size logicalSize;
    int zoom;
    protected readonly Font fTitle, fBig, fText, fSmall, fNumber;
    readonly Font fHeader, fLabel;
    protected readonly Color Accent;
    Bitmap background;
    LayeredSurface surface;
    bool layered = true, windowPaint;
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
        Accent = WidgetSkin.Accent(id);
        FormBorderStyle = FormBorderStyle.None;
        // Kept true on purpose: false makes WinForms parent the form to a hidden owner window, and an owned
        // window cannot stay topmost reliably. WS_EX_TOOLWINDOW (CreateParams) already hides it from the taskbar.
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.Manual;
        // Our surface is the back buffer. A WinForms background erase would destroy its alpha.
        SetStyle(ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Text = "DeskWidgets " + id;
        using (var g = CreateGraphics()) dpiScale = g.DpiX / 96f;
        if (!int.TryParse(Settings.Get(id + ".zoom"), out zoom) || zoom < 1 || zoom > 100) zoom = 100;
        S = dpiScale * zoom / 100f;
        logicalSize = new Size(w, h);
        ClientSize = WidgetLayout.Scaled(logicalSize, S);
        Pin = new RectangleF(w - 16 - 20, 10, 20, 20);
        TopMost = pinned = Settings.Bool(id + ".topmost", Settings.Bool("topmost", false));

        fTitle = new Font("Segoe UI Semibold", 17f, GraphicsUnit.Pixel);
        fBig = new Font("Consolas", 22f, FontStyle.Bold, GraphicsUnit.Pixel);
        fText = new Font("Segoe UI", 13f, GraphicsUnit.Pixel);
        fSmall = new Font("Segoe UI", 11.5f, GraphicsUnit.Pixel);
        fNumber = new Font("Consolas", 13f, GraphicsUnit.Pixel);
        fHeader = new Font("Consolas", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        fLabel = new Font("Consolas", 11.5f, GraphicsUnit.Pixel);

        int x, y;
        if (int.TryParse(Settings.Get(id + ".x"), out x) && int.TryParse(Settings.Get(id + ".y"), out y)
            && Screen.AllScreens.Any(s => s.WorkingArea.Contains(x + 20, y + 20)))
        {
            Location = new Point(x, y);
            hasPos = true;
        }

        timer.Interval = 1000;
        timer.Tick += (s, e) => { GuardPin(); if (Visible) { Tick(); RefreshPanel(); } };
        VisibleChanged += (sender, args) =>
        {
            timer.Enabled = Visible;
            if (Visible) RefreshPanel(); else ReleaseSurface();
        };
    }

    public void ToggleVisibility()
    {
        if (Visible) Hide(); else Show();
        Settings.SetBool(id + ".visible", Visible);
        Settings.Save();
    }

    public void PlaceDefault(int x, int y) { if (!hasPos) Location = new Point(x, y); }

    // Only the explicit Arrange action moves saved windows. Return a short-lived
    // undo operation so the user's previous layout can be recovered in one click.
    public static Action ArrangeVisible(Rectangle area, params Widget[] order)
    {
        var visible = order.Where(w => w.Visible).ToArray();
        if (visible.Length == 0) return null;
        int percent;
        var plan = WidgetLayout.Plan(area, visible.Select(w => w.logicalSize).ToArray(), visible[0].dpiScale, out percent);
        if (plan == null) return null;
        var original = visible.Select(w => new { w.Location, w.zoom }).ToArray();
        for (int i = 0; i < visible.Length; i++) visible[i].PlaceAt(plan[i].Location, percent);
        Settings.Save();
        return () =>
        {
            for (int i = 0; i < visible.Length; i++)
                if (visible[i].Visible) visible[i].PlaceAt(original[i].Location, original[i].zoom);
            Settings.Save();
        };
    }

    void PlaceAt(Point location, int percent)
    {
        if (percent != zoom)
        {
            zoom = percent;
            S = dpiScale * zoom / 100f;
            Settings.Set(id + ".zoom", zoom);
            ReleaseSurface();
        }
        Bounds = new Rectangle(location, WidgetLayout.Scaled(logicalSize, S));
        SavePosition();
        RefreshPanel();
    }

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
            RefreshPanel();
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
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle = (cp.ExStyle | 0x80 | 0x08000000) & ~0x40000 /* no WS_EX_APPWINDOW */;
            if (layered) cp.ExStyle |= LayeredSurface.WindowStyle;
            return cp;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 1, border = -2; // The alpha surface defines both the corners and the hairline.
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
        Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Tick(); RefreshPanel(); }

    protected override void WndProc(ref Message m)
    {
        // WM_PRINTCLIENT (including DrawToBitmap) paints into the caller's graphics.
        if (m.Msg == 0x0F /* WM_PAINT */)
        {
            windowPaint = true;
            try { base.WndProc(ref m); }
            finally { windowPaint = false; }
            return;
        }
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
        SavePosition();
        Settings.Save();
    }

    void SavePosition()
    {
        Settings.Set(id + ".x", Left);
        Settings.Set(id + ".y", Top);
    }

    protected PointF Logical(Point p) { return new PointF(p.X / S, p.Y / S); }

    // For widgets whose content grows and shrinks: resize to the drawn height after this paint.
    protected void FitHeight(float logical)
    {
        logicalSize.Height = (int)Math.Round(logical);
        if (Math.Abs(logicalSize.Height * S - ClientSize.Height) > 1 && IsHandleCreated)
            BeginInvoke((Action)(() =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                ClientSize = WidgetLayout.Scaled(logicalSize, S);
                RefreshPanel();
            }));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var lp = Logical(e.Location);
        foreach (var z in zones) if (z.Key.Contains(lp)) { z.Value(); RefreshPanel(); return; }
        if (!Btn.IsEmpty && Btn.Contains(lp)) { OnButton(); RefreshPanel(); return; }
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
            RefreshPanel();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hotZone == Pin) pinTip.Hide(this);
        if (BtnHot || !hotZone.IsEmpty) { BtnHot = false; hotZone = RectangleF.Empty; Cursor = Cursors.Default; RefreshPanel(); }
    }

    // Layered windows can retain their first frame indefinitely if Windows
    // coalesces or suppresses WM_PAINT. Submit each UI update explicitly.
    protected void RefreshPanel() { RefreshPanel(ClientRectangle); }

    protected void RefreshPanel(Rectangle clip)
    {
        if (!IsHandleCreated || !Visible || IsDisposed || Disposing || clip.IsEmpty) return;
        if (layered) PresentFrame(clip); else Invalidate(clip);
    }

    void EnsureBackground()
    {
        if (background != null && background.Size == ClientSize) return;
        ReleaseSurface();
        background = WidgetSkin.Background(ClientSize, S, Accent);
    }

    void PresentFrame(Rectangle clip)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        EnsureBackground();
        if (surface == null)
        {
            try { surface = new LayeredSurface(ClientSize); }
            catch (System.ComponentModel.Win32Exception) { UseOpaqueWindow(); return; }
            clip = ClientRectangle;
        }
        using (var frame = Graphics.FromImage(surface.Pixels)) Render(frame, clip);
        if (!surface.Present(Handle)) UseOpaqueWindow();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        if (layered && windowPaint) { PresentFrame(e.ClipRectangle); return; }
        EnsureBackground();
        Render(e.Graphics, e.ClipRectangle);
    }

    void Render(Graphics g, Rectangle clip)
    {
        var state = g.Save();
        try
        {
            g.SetClip(clip, CombineMode.Intersect);
            // Restore the exact pixels behind the sprite. Blending over the last
            // frame would make that small patch increasingly opaque.
            if (layered) g.CompositingMode = CompositingMode.SourceCopy;
            else g.Clear(Theme.Bg);
            g.DrawImageUnscaled(background, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(S, S);
            if (DrawPartial(g, clip)) return;
            Btn = RectangleF.Empty;
            zones.Clear();
            Draw(g);
            DrawPin(g);
        }
        finally { g.Restore(state); }
    }

    // Keep the controls usable if a display driver cannot present an alpha surface.
    void UseOpaqueWindow()
    {
        layered = false;
        ReleaseSurface();
        UpdateStyles();
        DoubleBuffered = true;
        Invalidate();
    }

    void ReleaseSurface()
    {
        if (surface != null) { surface.Dispose(); surface = null; }
        if (background != null) { background.Dispose(); background = null; }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ReleaseSurface();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseSurface();
            timer.Dispose();
            pinTip.Dispose();
            fTitle.Dispose(); fBig.Dispose(); fText.Dispose(); fSmall.Dispose();
            fNumber.Dispose(); fHeader.Dispose(); fLabel.Dispose(); fIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    // Outline pin when free, filled blue pin on a tinted tile when pinned.
    void DrawPin(Graphics g)
    {
        zones.Add(new KeyValuePair<RectangleF, Action>(Pin, () => { Pinned = !Pinned; pinTip.Hide(this); }));
        bool on = Pinned, hot = hotZone == Pin;
        if (on || hot) Tile(g, Pin, Accent, hot, on);
        using (var b = new SolidBrush(on ? Accent : hot ? Theme.Text : Theme.Dim))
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
        Tile(g, r, c, hot, c != Theme.Dim);
        float tw = TW(g, label, fSmall);
        T(g, label, fSmall, hot ? Theme.Text : c, r.X + (r.Width - tw) / 2, r.Y + (r.Height - 15) / 2);
    }

    // ---- drawing helpers (logical units) ----

    protected static float TW(Graphics g, string s, Font f) { return g.MeasureString(s, f, PointF.Empty, SF).Width; }

    protected static void T(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, SF);
    }
    protected static void TR(Graphics g, string s, Font f, Color c, float right, float y) { T(g, s, f, c, right - TW(g, s, f), y); }

    protected float Header(Graphics g, string label)
    {
        WidgetSkin.Icon(g, id, 16, 13, Accent);
        T(g, label, fHeader, Accent, 36, 13);
        return 36 + TW(g, label, fHeader);
    }

    protected void Eyebrow(Graphics g, string s, float x, float y)
    {
        T(g, s, fLabel, Theme.Dim, x, y);
    }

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

    protected static void Tile(Graphics g, RectangleF r, Color c, bool hot, bool active)
    {
        using (var shape = Round(RectangleF.Inflate(r, -.5f, -.5f), r.Height >= 26 ? 6 : 4))
        using (var b = new SolidBrush(Color.FromArgb(hot ? 56 : active ? 26 : 13, c)))
        using (var p = new Pen(Color.FromArgb(hot ? 165 : active ? 80 : 49, c), 1f))
        {
            g.FillPath(b, shape);
            g.DrawPath(p, shape);
        }
    }

    protected static void Bar(Graphics g, float x, float y, float w, float h, double frac, Color c)
    {
        if (w <= 0) return;
        float rad = Math.Min(2f, h / 2);
        Fill(g, new RectangleF(x, y, w, h), rad, Theme.Track);
        if (double.IsNaN(frac) || frac <= 0) return;
        float fw = Math.Min(w, Math.Max(1f, (float)(w * frac)));
        using (var shape = Round(new RectangleF(x, y, fw, h), rad))
        using (var ink = new LinearGradientBrush(new RectangleF(x - 1, y, w + 2, h),
            Color.FromArgb(225, c), c, 0f))
            g.FillPath(ink, shape);
        if (w >= 200)
            using (var tick = new Pen(Color.FromArgb(36, Theme.Bg), 1f))
                for (int i = 1; i < 10; i++) g.DrawLine(tick, x + w * i / 10, y, x + w * i / 10, y + h);
    }

    protected static void Spark(Graphics g, RectangleF r, History h, float max, Color c, bool fill)
    {
        if (fill)
        {
            using (var grid = new Pen(Color.FromArgb(44, Theme.Dim), .8f) { DashPattern = new[] { 2f, 4f } })
            {
                g.DrawLine(grid, r.Left, r.Top + r.Height / 2, r.Right, r.Top + r.Height / 2);
                for (int i = 1; i < 4; i++)
                    g.DrawLine(grid, r.Left + i * r.Width / 4, r.Top, r.Left + i * r.Width / 4, r.Bottom);
            }
        }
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
                using (var b = new LinearGradientBrush(gr, Color.FromArgb(94, c), Color.FromArgb(2, c), 90f)) g.FillPath(b, path);
            }
        }
        using (var p = new Pen(c, 1.5f) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts);
        var end = pts[pts.Length - 1];
        using (var b = new SolidBrush(c)) g.FillEllipse(b, end.X - 2, end.Y - 2, 4, 4);
    }

    protected static void Line(Graphics g, float x, float y, float w)
    {
        using (var p = new Pen(Color.FromArgb(53, Theme.Dim), 1f)) g.DrawLine(p, x, y, x + w, y);
    }

    protected void Button(Graphics g, RectangleF r, string label, bool enabled, bool highlight = false)
    {
        Btn = r;
        Color c = highlight ? Theme.Blue : enabled ? Accent : Theme.Dim;
        Tile(g, r, c, enabled && BtnHot, enabled);
        float tw = TW(g, label, fText);
        T(g, label, fText, enabled ? (highlight ? c : Theme.Text) : Theme.Dim,
            r.X + (r.Width - tw) / 2, r.Y + (r.Height - 17) / 2);
    }

    protected void Badge(Graphics g, string s, Color c, float right, float y)
    {
        float w = TW(g, s, fSmall) + 14;
        Tile(g, new RectangleF(right - w, y, w, 18), c, false, true);
        T(g, s, fSmall, c, right - w + 7, y + 1);
    }

    // Label above a value, used for metric columns.
    protected void Stat(Graphics g, string label, string value, Color c, float x, float y, float width = 128)
    {
        Eyebrow(g, label, x, y);
        var font = TW(g, value, fNumber) <= width ? fNumber : fSmall;
        T(g, FitText(g, value, font, width), font, c, x, y + 15);
    }
}
