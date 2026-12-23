using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

sealed class PcWidget : Widget
{
    readonly Pdh pdh = new Pdh();
    readonly IntPtr cGpu, cIdle, cRead, cWrite, cProcs;
    readonly History cpuH = new History(60), ramH = new History(60);
    readonly string cpuName, machineName = Environment.MachineName;
    readonly DriveInfo[] drives;
    readonly long[] driveFree, driveTotal;

    double cpu, ghz, gpu, disk, rd, wr, ramFrac;
    int procs, ticks;
    ulong ramUsed, ramTotal;

    static DriveInfo[] FixedDrives()
    {
        return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Take(4).ToArray();
    }

    // name, RAM MB, CPU %: the heaviest closable foreground apps, so they can be closed from the widget.
    readonly object offLock = new object();
    sealed class Off { public string Name; public double Ram, Cpu; }
    List<Off> offenders = new List<Off>();
    volatile bool sampling, sizing;

    public PcWidget() : base("pc", 300, 542 + FixedDrives().Length * 22)
    {
        cGpu = pdh.Add(@"\GPU Engine(*engtype_3D)\Utilization Percentage");
        // Per disk, not _Total: a busy HDD next to two idle disks would show a third of its load.
        cIdle = pdh.Add(@"\PhysicalDisk(*)\% Idle Time");
        cRead = pdh.Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        cWrite = pdh.Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        cProcs = pdh.Add(@"\System\Processes");
        pdh.Collect(); // rate counters need two samples

        drives = FixedDrives();
        driveFree = new long[drives.Length];
        driveTotal = new long[drives.Length];
        cpuName = CpuMeter.Model;
    }

    static double Clamp(double v) { return double.IsNaN(v) ? double.NaN : Math.Max(0, Math.Min(100, v)); }

    protected override void Tick()
    {
        pdh.Collect();
        CpuMeter.Read();
        cpu = CpuMeter.Load;
        ghz = CpuMeter.GHz;
        gpu = Clamp(pdh.MaxPerAdapter(cGpu));
        disk = Clamp(100 - pdh.MinExceptTotal(cIdle));
        rd = pdh.Get(cRead);
        wr = pdh.Get(cWrite);
        double np = pdh.Get(cProcs);
        procs = double.IsNaN(np) ? 0 : (int)np;

        var m = Native.DisplayMemory();
        if (m.ullTotalPhys > 0)
        {
            ramTotal = m.ullTotalPhys;
            ramUsed = m.ullTotalPhys - m.ullAvailPhys;
            ramFrac = (double)ramUsed / ramTotal;
        }
        if (!double.IsNaN(cpu)) cpuH.Push((float)cpu);
        ramH.Push((float)(ramFrac * 100));

        // Off the UI thread: a sleeping USB disk can take seconds to answer. A disk that was unplugged
        // gets total 0, so its row is hidden instead of showing the last numbers for good.
        if (ticks++ % 10 == 0 && !sizing)
        {
            sizing = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < drives.Length; i++)
                    try { driveFree[i] = drives[i].TotalFreeSpace; driveTotal[i] = drives[i].TotalSize; }
                    catch { driveTotal[i] = 0; }
                sizing = false;
            });
        }

        if (!sampling && ticks % 8 == 1) SampleOffenders();
    }

    // The heaviest closable windowed apps, sampled off the UI thread (Procs.Top sleeps 1.5 s).
    void SampleOffenders(bool force = false)
    {
        sampling = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var top = Procs.Recent(force)
                    .Where(p => (bool)p["closable"] && (bool)p["has_window"] && Convert.ToDouble(p["ram_mb"]) >= 600)
                    .OrderByDescending(p => Convert.ToDouble(p["ram_mb"]))
                    .Take(2)
                    .Select(p => new Off { Name = (string)p["name"], Ram = Convert.ToDouble(p["ram_mb"]), Cpu = Convert.ToDouble(p["cpu_pct"]) })
                    .ToList();
                lock (offLock) offenders = top;
            }
            catch { }
            finally { sampling = false; }
        });
    }

    static string Gb(double bytes) { return (bytes / (1L << 30)).ToString(bytes < 100L * (1L << 30) ? "0.0" : "0"); }
    static string Mb(double bps) { return double.IsNaN(bps) ? "—" : (bps / 1e6).ToString(bps < 1e7 ? "0.0" : "0"); }
    static string Pct(double v) { return double.IsNaN(v) ? "—" : L.Pct(v); }

    static string Uptime()
    {
        var t = TimeSpan.FromMilliseconds(Native.GetTickCount64());
        return t.TotalDays >= 1 ? (int)t.TotalDays + " d " + t.Hours + " h" : t.Hours + " h " + t.Minutes + " min";
    }

    protected override void Draw(Graphics g)
    {
        const float x = 16, w = 268, r = x + w;

        Header(g, L.T("SYSTEM", "SISTEMA"));
        TR(g, L.T("up ", "encendido ") + Uptime(), fSmall, Theme.Dim, HeaderRight, 14);
        string installed = Native.InstalledRam(ramTotal);
        float hostWidth = w;
        if (installed != null)
        {
            string ram = installed + " RAM";
            hostWidth -= TW(g, ram, fSmall) + 22;
            Badge(g, ram, Theme.Violet, r, 33);
        }
        T(g, FitText(g, machineName, fTitle, hostWidth), fTitle, Theme.Text, x, 30);
        T(g, FitText(g, cpuName, fSmall, w), fSmall, Theme.Dim, x, 52);

        // CPU
        float y = 76;
        T(g, "CPU", fText, Theme.Text, x, y);
        string cpuTxt = double.IsNaN(cpu) ? L.T("Measuring…", "Midiendo…") : Pct(cpu) + (double.IsNaN(ghz) || ghz <= 0 ? "" : "  ·  " + ghz.ToString("0.00") + " GHz");
        TR(g, cpuTxt, fText, Theme.Load(cpu / 100), r, y);
        Spark(g, new RectangleF(x, y + 20, w, 30), cpuH, 100, Theme.Blue, true);

        // RAM
        y = 136;
        string usage = Gb(ramUsed) + " / " + Gb(ramTotal) + " GB  ·  " + L.Pct(ramFrac * 100);
        string label = installed == null ? L.T("Memory", "Memoria") : L.T("Windows RAM", "RAM Windows");
        T(g, FitText(g, label, fText, w - TW(g, usage, fText) - 6), fText, Theme.Text, x, y);
        TR(g, usage, fText, Theme.Load(ramFrac), r, y);
        Spark(g, new RectangleF(x, y + 20, w, 30), ramH, 100, Theme.Violet, true);

        // GPU
        y = 196;
        T(g, "GPU", fText, Theme.Text, x, y);
        TR(g, Pct(gpu), fText, Theme.Load(gpu / 100), r, y);
        Bar(g, x, y + 20, w, 5, gpu / 100, Theme.Load(gpu / 100));

        // Disk activity
        y = 230;
        T(g, L.T("Disk", "Disco"), fText, Theme.Text, x, y);
        TR(g, L.T("R ", "L ") + Mb(rd) + L.T("  ·  W ", "  ·  E ") + Mb(wr) + " MB/s  ·  " + Pct(disk), fText, Theme.Text, r, y);
        Bar(g, x, y + 20, w, 5, disk / 100, Theme.Load(disk / 100));

        // Drives
        y = 266;
        for (int i = 0; i < drives.Length; i++, y += 22)
        {
            if (driveTotal[i] <= 0) continue;
            double used = driveTotal[i] - driveFree[i], frac = used / driveTotal[i];
            T(g, drives[i].Name.TrimEnd('\\'), fSmall, Theme.Dim, x, y);
            string capacity = Gb(used) + " / " + Gb(driveTotal[i]) + " GB";
            Bar(g, x + 26, y + 5, Math.Min(150, w - 34 - TW(g, capacity, fSmall)), 5, frac, frac < 0.9 ? Theme.Blue : Theme.Red);
            TR(g, capacity, fSmall, Theme.Dim, r, y);
        }

        // Footer
        y += 4;
        string foot = procs + L.T(" processes", " procesos");
        var ps = SystemInformation.PowerStatus;
        if ((ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown)
            foot += L.T("  ·  battery ", "  ·  batería ") + L.Pct(ps.BatteryLifePercent * 100) + ((ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 ? L.T(" (charging)", " (cargando)")
                : ps.PowerLineStatus == PowerLineStatus.Online ? L.T(" (plugged in)", " (enchufado)") : "");
        T(g, FitText(g, foot, fSmall, w), fSmall, Theme.Dim, x, y);

        // Heavy apps you can close straight from the widget (RAM/CPU hogs with a window).
        y += 26;
        Eyebrow(g, L.T("HEAVIEST APPS", "APPS QUE MÁS CONSUMEN"), x, y);
        y += 18;
        List<Off> offs;
        lock (offLock) offs = offenders;
        if (offs.Count == 0)
            T(g, L.T("nothing notable right now", "nada destacable ahora"), fSmall, Theme.Dim, x, y + 2);
        for (int i = 0; i < 2; i++, y += 24)
        {
            if (i >= offs.Count) continue;
            var o = offs[i];
            string use = Gb(o.Ram * 1048576.0) + " GB" + (o.Cpu >= 5 ? "  ·  " + L.Pct(o.Cpu) : "");
            T(g, FitText(g, o.Name, fText, w - 74 - TW(g, use, fSmall)), fText, Theme.Text, x, y);
            TR(g, use, fSmall, Theme.Dim, r - 66, y + 1);
            string name = o.Name;
            ActionPill(g, new RectangleF(r - 58, y - 1, 58, 20), L.T("Close", "Cerrar"), Theme.Red, () => { if (Procs.AskCloseWindows(this, name)) SampleOffenders(true); });
        }

        Button(g, new RectangleF(x, y + 4, OpenToday == null ? w : w - 84, 30),
            L.T("✦  Analyze with Claude", "✦  Analizar con Claude"), true);
        if (OpenToday != null)
            ActionPill(g, new RectangleF(r - 78, y + 4, 78, 30), L.T("Today", "Hoy") + TodayCount, Theme.Green, OpenToday);

        y += 44;
        Eyebrow(g, Layouts != null && Layouts.CanUndo ? "WIDGETS" : L.T("VISIBLE WIDGETS", "WIDGETS VISIBLES"), x, y);
        ArrangeButton(g, new RectangleF(r - 88, y - 4, 88, 22));
        for (int i = 0; i < switches.Count; i++)
        {
            var item = switches[i];
            var target = item.Value;
            bool on = target.Visible;
            int row = i < 3 ? 0 : 1 + (i - 3) / 2;
            int columns = row == 0 ? 3 : 2;
            int col = row == 0 ? i : (i - 3) % 2;
            float width = (w + 6) / columns - 6;
            float left = x + col * (width + 6);
            var rect = new RectangleF(left, y + 22 + row * 36, width, 30);
            Zone(rect, target.ToggleVisibility);
            Tile(g, rect, on ? Theme.Blue : Theme.Dim, IsHot(rect), on);
            var color = on ? Theme.Blue : Theme.Dim;
            using (var pen = new Pen(color, 1.5f))
            {
                float cy = rect.Y + 15;
                g.DrawEllipse(pen, left + 7, cy - 4, 8, 8);
                if (on) using (var brush = new SolidBrush(color)) g.FillEllipse(brush, left + 9, cy - 2, 4, 4);
            }
            T(g, FitText(g, item.Key, fSmall, width - 24), fSmall, on ? Theme.Text : Theme.Dim, left + 20, rect.Y + 7);
        }
    }

    public ArrangeController Layouts;
    public Action OpenToday;
    public string TodayCount;

    void ArrangeButton(Graphics g, RectangleF rect)
    {
        if (Layouts != null && Layouts.CanUndo)
        {
            var back = new RectangleF(rect.Left - 84, rect.Top, 78, rect.Height);
            Tile(g, back, Theme.Amber, IsHot(back), true);
            string undo = L.T("Undo", "Deshacer");
            T(g, undo, fSmall, Theme.Amber, back.Left + (back.Width - TW(g, undo, fSmall)) / 2, back.Top + 3);
            Zone(back, Layouts.Undo);
        }
        Tile(g, rect, Accent, IsHot(rect), true);
        string label = L.T("Arrange", "Ordenar");
        float left = rect.X + (rect.Width - TW(g, label, fSmall) - 30) / 2;
        float top = rect.Y + 6;
        using (var pen = new Pen(Accent, 1.15f))
        {
            for (int i = 0; i < 4; i++)
                g.DrawRectangle(pen, left + i % 2 * 6, top + i / 2 * 6, 4, 4);
            float x = left + TW(g, label, fSmall) + 25;
            g.DrawLines(pen, new[] { new PointF(x - 3, top + 6), new PointF(x, top + 3), new PointF(x + 3, top + 6) });
        }
        T(g, label, fSmall, IsHot(rect) ? Theme.Text : Accent, left + 16, rect.Y + 3);
        Zone(rect, () => {
            if (Layouts == null) return;
            var anchor = RectangleToScreen(Rectangle.Round(new RectangleF(rect.X * S, rect.Y * S, rect.Width * S, rect.Height * S)));
            BeginInvoke((Action)(() => Layouts.Open(anchor)));
        });
    }

    readonly List<KeyValuePair<string, Widget>> switches = new List<KeyValuePair<string, Widget>>();

    public void AddSwitch(string label, Widget target)
    {
        switches.Add(new KeyValuePair<string, Widget>(label, target));
        target.VisibleChanged += (sender, args) => RefreshPanel();
    }

    public event EventHandler Analyze;
    protected override void OnButton() { if (Analyze != null) Analyze(this, EventArgs.Empty); }

    static object Num(double v, int digits) { return double.IsNaN(v) ? null : (object)Math.Round(v, digits); }

    public Dictionary<string, object> Snapshot()
    {
        var ps = SystemInformation.PowerStatus;
        bool battery = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown;
        return new Dictionary<string, object>
        {
            { "cpu_model", cpuName },
            { "logical_cores", Environment.ProcessorCount },
            { "cpu_pct", Num(cpu, 0) },
            { "cpu_ghz", Num(ghz, 2) },
            { "ram_used_gb", Math.Round(ramUsed / 1073741824.0, 1) },
            { "ram_total_gb", Math.Round(ramTotal / 1073741824.0, 1) },
            { "gpu_pct", Num(gpu, 0) },
            { "disk_active_pct", Num(disk, 0) },
            { "disk_read_mbs", Num(rd / 1e6, 1) },
            { "disk_write_mbs", Num(wr / 1e6, 1) },
            { "drives", drives.Select((d, i) => new Dictionary<string, object> {
                { "drive", d.Name }, { "free_gb", Math.Round(driveFree[i] / 1073741824.0) }, { "total_gb", Math.Round(driveTotal[i] / 1073741824.0) } }).ToList() },
            { "uptime_hours", Math.Round(Native.GetTickCount64() / 3600000.0, 1) },
            { "process_count", procs },
            { "battery_pct", battery ? (object)Math.Round(ps.BatteryLifePercent * 100) : null },
        };
    }
}
