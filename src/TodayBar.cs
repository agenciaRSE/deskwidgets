using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;
using C = TodaySurface;

// A separate, non-activating window in each taskbar's empty left margin.
// Never parent a window into Explorer or change the list of pinned apps.
sealed class TodayBar : IDisposable
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr previous, string name, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rectangle edges);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w, int flags);

    sealed class Slot
    {
        public Rectangle Bar;
        public int Free;
        public bool Checking;
        public ulong Recheck, ValidUntil;
        public TodayBarWindow Button;
    }

    readonly Dictionary<IntPtr, Slot> slots = new Dictionary<IntPtr, Slot>();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 800 };
    readonly SynchronizationContext ui;
    readonly TodayController data;
    readonly ContextMenuStrip menu;
    readonly float scale;
    bool light;

    public TodayBar(SynchronizationContext ui, TodayController data, ContextMenuStrip menu)
    {
        this.ui = ui;
        this.data = data;
        this.menu = menu;
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
        timer.Tick += (s, e) => Sync();
    }

    public void Enable(bool value)
    {
        if (!value) { timer.Stop(); Clear(); return; }
        timer.Start();
        Sync();
    }

    static Rectangle Bounds(IntPtr window)
    {
        Rectangle r;
        if (window == IntPtr.Zero || !GetWindowRect(window, out r)) return Rectangle.Empty;
        // GetWindowRect returns a RECT, not an x/y/width/height tuple.
        return Rectangle.FromLTRB(r.X, r.Y, r.Width, r.Height);
    }

    // Include a gutter on both sides, even if an app opens while we are measuring.
    // The compact button is only the mark. With less space we yield entirely.
    internal static Rectangle Placement(Rectangle screen, Rectangle bar, int free, float scale)
    {
        if (bar.Left != screen.Left || bar.Right != screen.Right || bar.Bottom != screen.Bottom ||
            !screen.Contains(bar) || bar.Height < 30 * scale || bar.Height > 84 * scale) return Rectangle.Empty;
        int pad = (int)Math.Round(12 * scale);
        int height = Math.Min((int)Math.Round(40 * scale), bar.Height - (int)Math.Round(6 * scale));
        int width = (int)Math.Round(144 * scale);
        if (free < width + 2 * pad || height < 36 * scale) width = height;
        if (free < width + 2 * pad) return Rectangle.Empty;
        return new Rectangle(bar.Left + pad, bar.Top + (bar.Height - height) / 2, width, height);
    }

    // Only read geometry. A missing Start button, an unknown layout or an
    // unresponsive shell is not evidence that the whole taskbar is empty.
    // UI Automation stays on an MTA worker, never on the WinForms thread.
    static int Available(IntPtr window, int width)
    {
        var root = AutomationElement.FromHandle(window);
        var bar = root.Current.BoundingRectangle;
        if (bar.IsEmpty || bar.Width <= 0) return 0;
        var request = new CacheRequest();
        request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.AutomationIdProperty);
        request.Add(AutomationElement.IsOffscreenProperty);
        using (request.Activate())
        {
            bool start = false;
            double first = bar.Right;
            var content = new NotCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Pane));
            foreach (AutomationElement item in root.FindAll(TreeScope.Descendants, content))
            {
                var info = item.Cached;
                var r = info.BoundingRectangle;
                if (r.IsEmpty || r.Width <= 0 || r.Height <= 0 || info.IsOffscreen || !r.IntersectsWith(bar)) continue;
                if (info.AutomationId == "StartButton") start = true;
                if (r.Width >= bar.Width * .95) continue;
                first = Math.Min(first, r.Left);
            }
            return start ? Math.Max(0, (int)Math.Floor((first - bar.Left) * width / bar.Width)) : 0;
        }
    }

    void Measure(IntPtr window, Slot slot)
    {
        slot.Checking = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            int free;
            try { free = Available(window, slot.Bar.Width); } catch { free = 0; }
            try
            {
                ui.Post(unused =>
                {
                    Slot live;
                    if (!slots.TryGetValue(window, out live) || live != slot) return;
                    slot.Free = free;
                    slot.Checking = false;
                    slot.Recheck = Native.GetTickCount64() + (free == 0 ? 5000UL : 30000UL);
                    slot.ValidUntil = slot.Recheck + 5000;
                    Place(window, slot);
                }, null);
            }
            catch (InvalidOperationException) { } // App exiting.
        });
    }

    static IntPtr RootAt(int x, int y)
    {
        return GetAncestor(WindowFromPoint(new Point(x, y)), 2); // GA_ROOT
    }

    void Place(IntPtr window, Slot slot)
    {
        var bar = slot.Bar;
        var screen = Screen.FromHandle(window);
        int free = slot.Free;
        // Win32 changes immediately as apps open or alignment changes. Leave
        // space for Start, which sits just before the shell's application list.
        var list = FindWindowEx(window, IntPtr.Zero, "ReBarWindow32", null);
        if (list == IntPtr.Zero) list = FindWindowEx(window, IntPtr.Zero, "WorkerW", null);
        if (list != IntPtr.Zero) free = Math.Min(free, Bounds(list).Left - bar.Left - (int)(64 * scale));
        Rectangle target = Placement(screen.Bounds, bar, free, scale);
        // Probe outside our own bounds. Yield to full-screen apps, an auto-hidden
        // taskbar, Start or another window covering this corner.
        int middle = bar.Top + bar.Height / 2;
        if (target.IsEmpty || Native.GetTickCount64() >= slot.ValidUntil ||
            !IsWindowVisible(window) || Bounds(window) != bar ||
            RootAt(bar.Left + 3, middle) != window || RootAt(target.Right + 3, middle) != window)
        {
            if (slot.Button != null) slot.Button.Hide();
            return;
        }

        if (slot.Button == null) slot.Button = new TodayBarWindow(data, menu);
        var button = slot.Button;
        if (button.Bounds != target) button.Bounds = target;
        button.UpdateContent(light, scale);
        if (!button.Visible) button.Show();
        // Windows sometimes raises its taskbar after clicking another app.
        // Reorder only if the taskbar itself covers this button.
        else if (RootAt(target.Left + target.Width / 2, middle) == window)
            Native.SetWindowPos(button.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // No move, resize or focus.
    }

    void Sync()
    {
        try
        {
            const string path = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\";
            if ((int)Registry.GetValue(path + @"Explorer\Advanced", "TaskbarDa", 0) != 0) { Clear(); return; }
            light = (int)Registry.GetValue(path + @"Themes\Personalize", "SystemUsesLightTheme", 0) != 0;
            var missing = new HashSet<IntPtr>(slots.Keys);
            foreach (string name in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                IntPtr window = IntPtr.Zero;
                while ((window = FindWindowEx(IntPtr.Zero, window, name, null)) != IntPtr.Zero)
                {
                    var bar = Bounds(window);
                    if (bar.IsEmpty || !IsWindowVisible(window)) continue;
                    missing.Remove(window);
                    Slot slot;
                    if (!slots.TryGetValue(window, out slot) || slot.Bar != bar)
                    {
                        Remove(window);
                        slots[window] = slot = new Slot { Bar = bar };
                    }
                    if (!slot.Checking && Native.GetTickCount64() >= slot.Recheck) Measure(window, slot);
                    Place(window, slot);
                }
            }
            foreach (var window in missing) Remove(window);
        }
        catch { Clear(); } // Never block access to the rest of Today if the shell is unavailable.
    }

    void Remove(IntPtr window)
    {
        Slot slot;
        if (slots.TryGetValue(window, out slot) && slot.Button != null) slot.Button.Dispose();
        slots.Remove(window);
    }

    void Clear() { foreach (var window in slots.Keys.ToArray()) Remove(window); }
    public void Dispose() { timer.Dispose(); Clear(); }
}

// Keep focus on the active application until a click actually opens Today.
// In particular, a second click should close the board, not deactivate and reopen it.
sealed class TodayBarWindow : Form
{
    // ButtonBase normally focuses itself on mouse-down. That would dismiss
    // the already open panel before mouse-up, immediately opening it again.
    // Keep PerformClick and the standard accessible action for assistive tools.
    sealed class Launcher : TodayButton
    {
        bool pressed;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            if (m.Msg == 0x201 || m.Msg == 0x203) { Capture = true; pressed = true; return; }
            if (m.Msg == 0x202 && pressed)
            {
                pressed = false;
                Capture = false;
                int p = unchecked((int)m.LParam.ToInt64());
                if (ClientRectangle.Contains((short)p, (short)(p >> 16))) PerformClick();
                return;
            }
            if (m.Msg == 0x215) pressed = false; // WM_CAPTURECHANGED
            base.WndProc(ref m);
        }
    }

    readonly TodayController data;
    readonly TodayButton button = new Launcher { Name = "today-taskbar", Dock = DockStyle.Fill, TabStop = false };
    readonly ToolTip hint = new ToolTip { InitialDelay = 500, ReshowDelay = 100 };
    string key;

    public TodayBarWindow(TodayController model, ContextMenuStrip menu)
    {
        data = model;
        Text = "DeskWidgets · " + L.T("Today button", "Botón Hoy");
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        button.ContextMenuStrip = menu;
        button.Run = () => data.ClickBar(Screen.FromControl(this));
        Controls.Add(button);
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // WM_MOUSEACTIVATE / MA_NOACTIVATE
        base.WndProc(ref m);
    }

    public void UpdateContent(bool light, float scale)
    {
        var unread = data.Unread;
        int waiting = 0, running = 0;
        if (data.SessionAlerts && data.WorkReady)
        {
            waiting = data.Work.Count(w => w.State == WorkState.Waiting);
            running = data.Work.Count(w => w.State == WorkState.Running);
        }
        string status = waiting > 0 ? waiting + L.T(" waiting", " en espera") :
            running > 0 ? running + L.T(" running", " en curso") :
            unread == "0" ? L.T("Up to date", "Al día") :
            unread != null ? L.T("Unread mail", "Correo sin leer") : L.T("Open panel", "Abrir panel");
        bool contrast = SystemInformation.HighContrast;
        string next = string.Join("|", ClientSize, status, unread, light, contrast);
        if (key == next) return;
        key = next;
        string title = L.T("Today", "Hoy");
        button.AccessibleName = data.TrayText + (running + waiting > 0 || unread == "0" ? "\n" + status : "");
        hint.SetToolTip(button, button.AccessibleName);
        var previous = button.Page;
        button.Page = new Bitmap(ClientSize.Width, ClientSize.Height);
        using (var c = new C(button.Page, scale))
        {
            float w = ClientSize.Width / scale, h = ClientSize.Height / scale;
            Color bg = contrast ? SystemColors.Control : light ? Color.FromArgb(248, 249, 253) : Color.FromArgb(39, 40, 43);
            Color fg = contrast ? SystemColors.ControlText : light ? C.Canvas : C.White;
            Color subdued = contrast ? fg : light ? Color.FromArgb(57, 71, 91) : Color.FromArgb(210, 216, 226);
            Color accent = contrast ? fg : light ? Color.FromArgb(0, 87, 136) : C.Blue;
            Color dot = waiting > 0 ? (light ? Color.FromArgb(173, 86, 0) : C.Gold) :
                (light ? Color.FromArgb(0, 116, 87) : C.Green);
            if (contrast) dot = fg;
            c.G.Clear(bg);
            bool compact = w < 100;
            float size = Math.Min(23, h - 8);
            var state = c.G.Save();
            c.G.TranslateTransform(compact ? (w - size) / 2 : 10, (h - size) / 2);
            c.G.ScaleTransform(size / 29f, size / 29f);
            c.Mark(0, 0);
            c.G.Restore(state);
            if (!compact)
            {
                float y = (h - 36) / 2;
                c.Text(title, 42, y, 46, 18, 13, fg, true);
                if (unread != null)
                {
                    float countWidth = c.Width(unread, 12, true) + 2;
                    c.Icon("mail", w - countWidth - 27, y + 2, 14, accent);
                    c.Text(unread, w - countWidth - 9, y, countWidth, 18, 12, accent, true, 2);
                }
                bool live = waiting + running > 0;
                if (live) c.Dot(45, y + 27, 3, dot);
                int start = live ? 54 : 42;
                c.Text(status, start, y + 17, w - start - 6, 18, 12, subdued);
            }
            else if (waiting > 0 || (unread != null && unread != "0"))
            {
                c.Dot(w - 6, 6, 5, bg);
                c.Dot(w - 6, 6, 3.5f, waiting > 0 ? dot : accent);
            }
            using (var clip = C.Round(ClientRectangle, 6 * scale))
            {
                var old = Region;
                Region = new Region(clip);
                if (old != null) old.Dispose();
            }
        }
        if (previous != null) previous.Dispose();
        button.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            hint.Dispose();
            if (button.Page != null) { button.Page.Dispose(); button.Page = null; }
        }
        base.Dispose(disposing);
    }
}
