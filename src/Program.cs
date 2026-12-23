using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    const string AppName = "DeskWidgets";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static NetWidget net;
    static PcWidget pc;
    static CpuWidget cpu;
    static ClaudeWidget cl;
    static CodexWidget codex;
    static AntigravityWidget agy;
    static KimiWidget kimi;
    static MemWidget mem;
    static NotifyIcon tray;
    static Action onBalloon;
    static TodayController today;

    [STAThread]
    static void Main()
    {
        bool fresh;
        using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskWidgets.Show"))
        using (var todaySignal = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskWidgets.Today"))
        using (new Mutex(true, "DeskWidgets.Singleton", out fresh))
        {
            // Already running (e.g. opened from the shortcut): bring that instance's widgets back instead.
            bool openToday = true.Equals(AppDomain.CurrentDomain.GetData("DeskWidgets.Today"));
            if (!fresh) { (openToday ? todaySignal : showSignal).Set(); return; }
            // A failed paint or tick (e.g. while the GPU driver resets) is logged and the widgets keep running,
            // instead of a dialog nobody sees. Background-thread crashes still end the process: log them first,
            // DeskWidgets.ps1 then restarts it.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            string lastUiError = null;
            Application.ThreadException += (s, e) =>
            {
                // A paint that fails once fails every second: log each distinct error once.
                var text = e.Exception.ToString();
                if (text != lastUiError) Log("UI thread: " + text);
                lastUiError = text;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("background thread, process ending: " + e.ExceptionObject);
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Settings.Load();
            L.Init();

            net = new NetWidget();
            pc = new PcWidget();
            cpu = new CpuWidget();
            cl = new ClaudeWidget();
            codex = new CodexWidget();
            agy = new AntigravityWidget();
            kimi = new KimiWidget();
            mem = new MemWidget();
            var wa = Screen.PrimaryScreen.WorkingArea;
            net.PlaceDefault(wa.Right - net.Width - 16, wa.Top + 16);
            pc.PlaceDefault(wa.Right - pc.Width - 16, wa.Top + 16 + net.Height + 12);
            mem.PlaceDefault(wa.Right - net.Width - 16 - mem.Width - 12, wa.Top + 16);

            PlaceFree(cl, wa, net, pc, mem);
            PlaceFree(cpu, wa, net, pc, mem, cl);
            PlaceFree(codex, wa, net, pc, mem, cl, cpu);
            PlaceFree(agy, wa, net, pc, mem, cl, cpu, codex);
            PlaceFree(kimi, wa, net, pc, mem, cl, cpu, codex, agy);

            pc.AddSwitch(L.T("Net", "Red"), net);
            pc.AddSwitch("CPU", cpu);
            pc.AddSwitch(L.T("Memory", "Memoria"), mem);
            pc.AddSwitch("Claude", cl);
            pc.AddSwitch("Codex", codex);
            pc.AddSwitch("Antigravity", agy);
            pc.AddSwitch("Kimi", kimi);
            pc.Analyze += (s, e) => ShowAdvisor();
            pc.Layouts = new ArrangeController(pc, net, pc, mem, cpu, codex, cl, agy, kimi);
            today = new TodayController();
            pc.OpenToday = () => pc.BeginInvoke((Action)today.Open);
            var menu = BuildMenu();
            net.ContextMenuStrip = pc.ContextMenuStrip = cpu.ContextMenuStrip = cl.ContextMenuStrip = codex.ContextMenuStrip = agy.ContextMenuStrip = kimi.ContextMenuStrip = mem.ContextMenuStrip = menu;
            tray = new NotifyIcon { Icon = MakeIcon(), Text = AppName, ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) today.ScheduleClick(); };
            tray.DoubleClick += (s, e) => { today.CancelClick(); ShowAll(); };
            var ui = SynchronizationContext.Current; // set by WinForms once the first control exists
            ThreadPool.RegisterWaitForSingleObject(showSignal, (o, t) => ui.Post(_ => ShowAll(), null), null, -1, false);
            ThreadPool.RegisterWaitForSingleObject(todaySignal, (o, t) => ui.Post(_ => today.Open(), null), null, -1, false);
            today.Notify += (title, body) =>
            {
                onBalloon = today.Open;
                tray.ShowBalloonTip(9000, title, body, ToolTipIcon.Info);
            };
            today.Updated += () =>
            {
                pc.TodayCount = today.Badge;
                tray.Text = today.TrayText;
            };
            today.Start(ui, menu);
            tray.Text = today.TrayText;
            if (openToday) ui.Post(_ => today.Open(), null);
            cl.Notify += (title, body) => { onBalloon = null; tray.ShowBalloonTip(10000, title, body, ToolTipIcon.Warning); };
            // High-memory alert: clicking the balloon opens the "Free up memory" panel.
            mem.Alert += (title, body) => { onBalloon = () => mem.ShowFreePanel(); tray.ShowBalloonTip(15000, title, body, ToolTipIcon.Warning); };
            tray.BalloonTipClicked += (s, e) => { if (onBalloon != null) onBalloon(); };

            if (Settings.Bool("net.visible", true)) net.Show();
            if (Settings.Bool("pc.visible", true)) pc.Show();
            if (Settings.Bool("cpu.visible", true)) cpu.Show();
            if (Settings.Bool("claude.visible", true)) cl.Show();
            if (Settings.Bool("codex.visible", false)) codex.Show();
            if (Settings.Bool("antigravity.visible", true)) agy.Show();
            if (Settings.Bool("kimi.visible", true)) kimi.Show();
            if (Settings.Bool("mem.visible", true)) mem.Show();
            PinGuard.Start(() => { foreach (var w in new Widget[] { net, pc, cpu, cl, codex, agy, kimi, mem }) w.GuardPin(); });
            Updates.Start(ui, () =>
            {
                Settings.Save();
                tray.Visible = false;
                AppDomain.CurrentDomain.SetData("DeskWidgets.Restart", true);
                Application.ExitThread();
            }, Log);
            using (today)
            using (pc.Layouts)
            {
                pc.Layouts.Start();
                Application.Run();
            }
        }
    }

    static ContextMenuStrip BuildMenu()
    {
        var m = new ContextMenuStrip();
        var iToday = new ToolStripMenuItem(L.T("Today", "Hoy")) { Font = new Font(m.Font, FontStyle.Bold) };
        iToday.Click += (s, e) => pc.BeginInvoke((Action)today.Open);
        var iBar = new ToolStripMenuItem(L.T("Today button on the taskbar", "Botón Hoy en la barra de tareas"));
        iBar.Click += (s, e) => pc.BeginInvoke((Action)today.ToggleButton);
        var iNet = new ToolStripMenuItem(L.T("Network widget", "Widget de red"));
        var iPc = new ToolStripMenuItem(L.T("System widget", "Widget de rendimiento"));
        var iCpu = new ToolStripMenuItem(L.T("CPU widget", "Widget de CPU"));
        var iCodex = new ToolStripMenuItem(L.T("Codex widget", "Widget de Codex"));
        var iCl = new ToolStripMenuItem(L.T("Claude widget", "Widget de Claude"));
        var iAgy = new ToolStripMenuItem(L.T("Antigravity widget", "Widget de Antigravity"));
        var iKimi = new ToolStripMenuItem(L.T("Kimi widget", "Widget de Kimi"));
        var iMem = new ToolStripMenuItem(L.T("Memory widget", "Widget de memoria"));
        var iArrange = new ToolStripMenuItem(L.T("Arrange widgets…", "Ordenar widgets…"));
        iArrange.Click += (s, e) => {
            var anchor = new Rectangle(Cursor.Position, new Size(1, 1));
            pc.BeginInvoke((Action)(() => pc.Layouts.Open(anchor)));
        };
        var iTop = new ToolStripMenuItem(L.T("Pin all above other windows", "Fijar todos encima de las ventanas"));
        var iRun = new ToolStripMenuItem(L.T("Start with Windows", "Iniciar con Windows"));
        var iUpdates = new ToolStripMenuItem(L.T("Update automatically", "Actualizar automáticamente"))
        {
            Enabled = Updates.Installed,
            ToolTipText = Updates.Installed ? L.T("Stable releases from GitHub · v", "Versiones estables de GitHub · v") + Updates.Current.ToString(3)
                : L.T("Run install.ps1 first", "Ejecuta install.ps1 primero")
        };
        iUpdates.Click += (s, e) => Updates.Toggle();
        var iExit = new ToolStripMenuItem(L.T("Exit", "Salir"));
        var iAi = new ToolStripMenuItem(L.T("Analyze with Claude…", "Analizar con Claude…")) { Font = new Font(m.Font, FontStyle.Bold) };
        iAi.Click += (s, e) => ShowAdvisor();
        var iFree = new ToolStripMenuItem(L.T("Free up memory…", "Liberar memoria…")) { Font = new Font(m.Font, FontStyle.Bold) };
        iFree.Click += (s, e) => mem.ShowFreePanel();
        var iAlert = new ToolStripMenuItem(L.T("Alert when memory goes over 85%", "Avisar si la memoria pasa del 85 %"));
        iAlert.Click += (s, e) => MemWidget.AlertsOn = !MemWidget.AlertsOn;
        iNet.Click += (s, e) => net.ToggleVisibility();
        iPc.Click += (s, e) => pc.ToggleVisibility();
        iCpu.Click += (s, e) => cpu.ToggleVisibility();
        iCodex.Click += (s, e) => codex.ToggleVisibility();
        iCl.Click += (s, e) => cl.ToggleVisibility();
        iAgy.Click += (s, e) => agy.ToggleVisibility();
        iKimi.Click += (s, e) => kimi.ToggleVisibility();
        iMem.Click += (s, e) => mem.ToggleVisibility();
        iTop.Click += (s, e) =>
        {
            bool v = !(net.Pinned && pc.Pinned && cpu.Pinned && codex.Pinned && cl.Pinned && agy.Pinned && kimi.Pinned && mem.Pinned);
            net.Pinned = pc.Pinned = cpu.Pinned = codex.Pinned = cl.Pinned = agy.Pinned = kimi.Pinned = mem.Pinned = v;
        };
        iRun.Click += (s, e) => SetAutostart(!IsAutostart());
        iExit.Click += (s, e) => { mem.OnExit(); tray.Visible = false; Settings.Save(); Application.Exit(); };
        m.Items.AddRange(new ToolStripItem[] { iToday, iAi, iFree, new ToolStripSeparator(), iBar, iNet, iPc, iCpu, iCodex, iCl, iAgy, iKimi, iMem, new ToolStripSeparator(), iArrange, iTop, iRun, iUpdates, iAlert, new ToolStripSeparator(), iExit });
        m.Opening += (s, e) =>
        {
            iToday.ShortcutKeyDisplayString = today.HasShortcut ? "Ctrl+Alt+W" : "";
            iBar.Checked = today.ShowButton;
            iNet.Checked = net.Visible;
            iCpu.Checked = cpu.Visible;
            iPc.Checked = pc.Visible;
            iCodex.Checked = codex.Visible;
            iCl.Checked = cl.Visible;
            iAgy.Checked = agy.Visible;
            iKimi.Checked = kimi.Visible;
            iMem.Checked = mem.Visible;
            iArrange.Enabled = pc.Layouts.HasVisible;
            iTop.Checked = net.Pinned && pc.Pinned && cpu.Pinned && codex.Pinned && cl.Pinned && agy.Pinned && kimi.Pinned && mem.Pinned;
            iUpdates.Checked = Updates.Enabled;
            iRun.Checked = IsAutostart();
            iAlert.Checked = MemWidget.AlertsOn;
        };
        return m;
    }

    static AdvisorForm advisor;

    // One analysis window, reused; opening it starts a fresh analysis unless one is already running.
    static void ShowAdvisor()
    {
        if (advisor == null || advisor.IsDisposed)
            advisor = new AdvisorForm(() =>
            {
                var d = pc.Snapshot();
                d["network"] = net.Snapshot();
                return d;
            }, () => net.Gateway);
        advisor.Show();
        if (advisor.WindowState == FormWindowState.Minimized) advisor.WindowState = FormWindowState.Normal;
        advisor.Activate();
        advisor.Run();
    }

    // Prefer a free column to placing the next widget below the taskbar.
    static void PlaceFree(Widget widget, Rectangle area, params Widget[] others)
    {
        for (int x = area.Right - widget.Width - 16; x >= area.Left; x -= widget.Width + 12)
        {
            int y = area.Top + 16;
            while (y + widget.Height <= area.Bottom)
            {
                var slot = new Rectangle(x, y, widget.Width, widget.Height);
                var hit = Array.Find(others, other => slot.IntersectsWith(other.Bounds));
                if (hit == null) { widget.PlaceDefault(x, y); return; }
                y = hit.Bottom + 12;
            }
        }
        widget.PlaceDefault(area.Left + 16, Math.Max(area.Top, area.Bottom - widget.Height - 16));
    }

    static void ShowAll()
    {
        foreach (var w in new Form[] { net, pc, cpu, cl, codex, agy, kimi, mem })
        {
            w.Show();
            w.Activate();
        }
        pc.Layouts.Restore(false);
        Settings.SetBool("net.visible", true);
        Settings.SetBool("pc.visible", true);
        Settings.SetBool("cpu.visible", true);
        Settings.SetBool("codex.visible", true);
        Settings.SetBool("claude.visible", true);
        Settings.SetBool("antigravity.visible", true);
        Settings.SetBool("kimi.visible", true);
        Settings.SetBool("mem.visible", true);
        Settings.Save();
    }

    // Same file DeskWidgets.ps1 writes startup failures and restarts to.
    static void Log(string text)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"),
                DateTime.Now.ToString("s") + " pid " + System.Diagnostics.Process.GetCurrentProcess().Id + " " + text + "\r\n\r\n");
        }
        catch { }
    }

    static bool IsAutostart()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(AppName) != null;
    }

    static void SetAutostart(bool on)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            // The full command line, not ExecutablePath: hosted by DeskWidgets.ps1 that would be bare powershell.exe.
            // Minus -Child, so Windows starts the supervisor rather than an unwatched widget process, and inside a
            // headless conhost like install.ps1 does, so no Windows Terminal tab hosts it.
            if (on) k.SetValue(AppName, "\"" + System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "conhost.exe")
                + "\" --headless " + Environment.CommandLine.Replace(" -Child", "").Replace(" -Today", ""));
            else k.DeleteValue(AppName, false);
        }
    }

    // App icon drawn at runtime: three bars on a round tile, laid out on a 32-unit grid.
    static Bitmap DrawIcon(int size)
    {
        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 32f, size / 32f);
            using (var b = new SolidBrush(Theme.Bg)) g.FillEllipse(b, 0, 0, 31, 31);
            using (var b = new SolidBrush(Theme.Blue))
            {
                g.FillRectangle(b, 8, 17, 4, 7);
                g.FillRectangle(b, 14, 12, 4, 12);
                g.FillRectangle(b, 20, 7, 4, 17);
            }
        }
        return bmp;
    }

    static Icon MakeIcon()
    {
        using (var bmp = DrawIcon(32)) return Icon.FromHandle(bmp.GetHicon());
    }

    // Writes the icon as a 256px PNG-in-ICO for the shortcuts; called by install.ps1.
    public static void SaveIcon(string path)
    {
        byte[] png;
        using (var bmp = DrawIcon(256))
        using (var ms = new System.IO.MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
        using (var w = new System.IO.BinaryWriter(System.IO.File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)1);  // ICONDIR: reserved, type icon, one image
            w.Write((byte)0); w.Write((byte)0);                         // 0 = 256 px wide and high
            w.Write((byte)0); w.Write((byte)0);                         // no palette, reserved
            w.Write((short)1); w.Write((short)32);                      // planes, bits per pixel
            w.Write(png.Length); w.Write(6 + 16);                       // image size, offset after this entry
            w.Write(png);
        }
    }
}
