using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

// Both forms tick on the same UI thread. Keep this query independent of disk and GPU.
static class CpuMeter
{
    static readonly Pdh query = new Pdh();
    static readonly IntPtr total, processorTime, performance, frequency;
    static readonly Stopwatch age = new Stopwatch();
    public static readonly string Model;
    public static double Load = double.NaN, GHz = double.NaN;

    static CpuMeter()
    {
        total = query.Add(@"\Processor Information(_Total)\% Processor Utility");
        processorTime = query.Add(@"\Processor(_Total)\% Processor Time");
        performance = query.Add(@"\Processor Information(_Total)\% Processor Performance");
        frequency = query.Add(@"\Processor Information(_Total)\Processor Frequency");
        query.Collect(); // Prime rate counters before the first visible frame.
        using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            Model = k == null ? "" : ((k.GetValue("ProcessorNameString") as string) ?? "").Trim();
    }

    public static void Read()
    {
        if (age.IsRunning && age.ElapsedMilliseconds < 750) return;
        query.Collect();
        double value = query.Get(total);
        if (double.IsNaN(value)) value = query.Get(processorTime);
        Load = Math.Min(100, Math.Max(0, value));
        GHz = query.Get(frequency) * query.Get(performance) / 100000;
        age.Restart();
    }
}

sealed class CpuWidget : Widget
{
    readonly Pdh query = new Pdh();
    readonly IntPtr cores;
    readonly History history = new History(60);
    List<KeyValuePair<string, double>> loads;
    volatile List<Dictionary<string, object>> apps;
    volatile bool sampling;
    int ticks;

    public CpuWidget() : base("cpu", 300, 372)
    {
        cores = query.Add(@"\Processor(*)\% Processor Time");
        query.Collect();
        VisibleChanged += (s, e) => { if (!Visible) { history.Clear(); ticks = 0; apps = null; } };
    }

    protected override void Tick()
    {
        CpuMeter.Read();
        if (!double.IsNaN(CpuMeter.Load)) history.Push((float)CpuMeter.Load);
        query.Collect();
        loads = query.Items(cores);
        if (loads != null) loads.RemoveAll(k => k.Key == "_Total");
        if (ticks++ % 4 != 0 || sampling) return;
        sampling = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { apps = Procs.Recent(); }
            catch { apps = null; }
            finally { sampling = false; }
        });
    }

    protected override void Draw(Graphics g)
    {
        const float x = 16, w = 268, r = x + w;
        Header(g, "CPU");
        if (CpuMeter.GHz > 0) TR(g, CpuMeter.GHz.ToString("0.00") + " GHz", fSmall, Theme.Dim, HeaderRight, 14);
        double load = CpuMeter.Load;
        if (double.IsNaN(load))
            T(g, history.Count == 0 ? L.T("Measuring…", "Midiendo…") : "—", fText, Theme.Dim, x, 37);
        else T(g, L.Pct(load), fBig, Theme.Load(load / 100), x, 31);
        if (history.Count > 0)
        {
            double sum = 0;
            for (int i = 0; i < history.Count; i++) sum += history[i];
            TR(g, L.T("Avg ", "Media ") + L.Pct(sum / history.Count) + L.T("  ·  Peak ", "  ·  Pico ") +
                L.Pct(history.Max()), fSmall, Theme.Dim, r, 40);
        }
        T(g, FitText(g, CpuMeter.Model, fSmall, w), fSmall, Theme.Dim, x, 61);
        Spark(g, new RectangleF(x, 86, w, 46), history, 100, Theme.Blue, true);
        Line(g, x, 133, w);
        T(g, "60 s", fSmall, Theme.Dim, x, 137);
        TR(g, L.T("Now", "Ahora"), fSmall, Theme.Dim, r, 137);

        Eyebrow(g, L.T("LOGICAL PROCESSORS", "PROCESADORES LÓGICOS"), x, 162);
        int n = loads == null ? 0 : loads.Count;
        if (n == 0) T(g, "—", fText, Theme.Dim, x, 186);
        else
        {
            TR(g, n.ToString(), fSmall, Theme.Dim, r, 162);
            int rows = Math.Min(4, (n + 11) / 12);
            if (rows < 4 && n % rows != 0 && n % (rows + 1) == 0) rows++;
            int cols = (n + rows - 1) / rows;
            float dx = (w + 3) / cols, dy = 48f / rows;
            for (int i = 0; i < n; i++)
            {
                double f = Math.Max(0, Math.Min(1, loads[i].Value / 100));
                var cell = new RectangleF(x + i % cols * dx, 182 + i / cols * dy, Math.Max(1, dx - 3), dy - 3);
                Fill(g, cell, 2, Theme.Track);
                if (f > 0)
                {
                    float height = Math.Max(1, (float)f * cell.Height);
                    Fill(g, new RectangleF(cell.X, cell.Bottom - height, cell.Width, height), 1.5f, Theme.Load(f));
                }
            }
        }

        Eyebrow(g, L.T("TOP CPU USAGE", "MAYOR USO DE CPU"), x, 243);
        var top = apps;
        if (top == null || top.Count == 0)
            T(g, sampling ? L.T("Measuring…", "Midiendo…") : L.T("No data", "Sin datos"), fSmall, Theme.Dim, x, 268);
        else for (int i = 0; i < Math.Min(4, top.Count); i++)
        {
            float y = 265 + 24 * i;
            double pct = (double)top[i]["cpu_pct"];
            string name = (string)top[i]["name"];
            bool canClose = (bool)top[i]["closable"] && (bool)top[i]["has_window"];
            T(g, FitText(g, name, fText, 104), fText, Theme.Text, x, y);
            Bar(g, 124, y + 6, 34, 5, pct / 100, Theme.Blue);
            TR(g, pct.ToString("0.0") + (L.Es ? " %" : "%"), fNumber, Theme.Text, r - 66, y + 1);
            if (canClose)
                ActionPill(g, new RectangleF(r - 58, y - 2, 58, 21), L.T("Close", "Cerrar"), Theme.Red,
                    () => { if (Procs.AskCloseWindows(this, name)) ticks = 0; });
        }
    }
}
