using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// The button and the tray share one layout, one flyout and one undo snapshot.
sealed class ArrangeController : IDisposable
{
    readonly PcWidget system;
    readonly Widget[] widgets;
    readonly System.Windows.Forms.Timer settle = new System.Windows.Forms.Timer();
    readonly SynchronizationContext ui;
    ArrangeFlyout popup;
    Action undo;
    bool applying, disposed;
    Placement? mode;
    string monitor;
    int spacing;
    const string All = "*";

    public bool CanUndo { get { return undo != null; } }
    public bool HasVisible { get { return widgets.Any(w => w.Visible); } }

    public ArrangeController(PcWidget pc, params Widget[] order)
    {
        system = pc;
        widgets = order;
        ui = SynchronizationContext.Current;
        int value;
        if (int.TryParse(Settings.Get("layout.spacing"), out value)) spacing = WidgetLayout.Spacing(value);
        Placement saved;
        if (Enum.TryParse(Settings.Get("layout.mode"), out saved) && Enum.IsDefined(typeof(Placement), saved))
        {
            mode = saved;
            monitor = Settings.Get("layout.monitor");
        }
        settle.Tick += (s, e) => { settle.Stop(); Restore(false); };
    }

    // Attach once all six windows have their intended visibility. Windows may
    // finish connecting an external display after the logon programs start.
    public void Start()
    {
        foreach (var w in widgets)
        {
            w.ResizeEnd += ManualMove;
            w.VisibleChanged += VisibilityChanged;
            w.SizeChanged += SizeChanged;
        }
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
        Restore(true);
    }

    void ManualMove(object sender, EventArgs e)
    {
        if (applying) return;
        mode = null;
        monitor = null;
        ForgetUndo();
        SaveChoice();
    }

    void VisibilityChanged(object sender, EventArgs e)
    {
        ForgetUndo();
        if (popup != null) popup.Close();
        Schedule(180);
    }

    void SizeChanged(object sender, EventArgs e)
    {
        // Memory changes height as its list fills in. Only reflow a layout that
        // the user explicitly chose; a manual drag ends automatic placement.
        if (!applying && mode.HasValue) Schedule(240);
    }

    void DisplayChanged(object sender, EventArgs e)
    {
        ui.Post(_ => {
            if (disposed) return;
            if (popup != null) popup.Close();
            ForgetUndo();
            Schedule(1200);
        }, null);
    }

    void Schedule(int delay)
    {
        settle.Stop();
        settle.Interval = delay;
        settle.Start();
    }

    void ForgetUndo()
    {
        undo = null;
        system.RefreshPanel();
    }

    void SaveChoice()
    {
        Settings.Set("layout.mode", mode.HasValue ? mode.Value.ToString() : "");
        Settings.Set("layout.monitor", monitor ?? "");
        Settings.Set("layout.spacing", spacing);
        Settings.Save();
    }

    static Screen[] Screens()
    {
        return Screen.AllScreens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToArray();
    }

    // A user may unplug a display, or move it from the right to the left.
    // Recover unreachable headers even in a manually arranged workspace.
    public void Restore(bool startup)
    {
        var visible = widgets.Where(w => w.Visible).ToArray();
        if (visible.Length == 0) return;
        var screens = Screens();
        bool stranded = visible.Any(w => (startup && w.LostPosition) ||
            !screens.Any(s => WidgetLayout.Reachable(s.WorkingArea, w.Bounds)));
        if (!mode.HasValue && !stranded) return;
        var current = Screen.FromControl(system.Visible ? system : visible[0]);
        var target = screens.FirstOrDefault(s => s.DeviceName == monitor) ?? current;
        Rectangle[] areas = monitor == All && visible.Length > 1 ? screens.Select(s => s.WorkingArea).ToArray()
            : new[] { target.WorkingArea };
        Apply(visible, areas, mode ?? Placement.Right, spacing);
        Settings.Save();
    }

    public void Open(Rectangle anchor)
    {
        if (popup != null) { popup.Close(); return; }
        var visible = widgets.Where(w => w.Visible).ToArray();
        if (visible.Length == 0) return;
        Screen[] screens = Screens();
        var owner = Screen.FromRectangle(anchor);
        int index = Array.FindIndex(screens, s => s.DeviceName == monitor);
        if (monitor == All && screens.Length > 1 && visible.Length > 1) index = screens.Length;
        if (index < 0) index = Math.Max(0, Array.FindIndex(screens, s => s.DeviceName == owner.DeviceName));
        var areas = screens.Select(s => s.WorkingArea).ToArray();
        var names = screens.Select(s => s.DeviceName.Substring(s.DeviceName.LastIndexOf('Y') + 1)).ToArray();
        for (int i = 0; i < names.Length; i++)
        {
            int number;
            if (!int.TryParse(names[i], out number)) names[i] = (i + 1).ToString();
        }
        var flyout = new ArrangeFlyout(owner.WorkingArea, anchor, system.DesktopScale,
            areas, names, Array.FindIndex(screens, s => s.Primary), index, mode,
            visible.Select(w => w.LayoutSize).ToArray(), visible.Select(w => w.Accent).ToArray(), CanUndo);
        flyout.SetSpacing(spacing);
        popup = flyout;
        flyout.FormClosed += (s, e) => popup = null;
        flyout.UndoRequested += Undo;
        flyout.Chosen += (selected, position) => {
            // Validate at click time, including a display removed while open.
            if (!areas.SequenceEqual(Screens().Select(s => s.WorkingArea))) { Schedule(200); return; }
            var targets = selected == screens.Length ? areas : new[] { areas[selected] };
            string key = selected == screens.Length ? All : screens[selected].DeviceName;
            Choose(visible, targets, position, key, flyout.RequestedSpacing);
        };
        flyout.Show();
        flyout.Activate();
    }

    void Choose(Widget[] visible, Rectangle[] areas, Placement position, string key, int requested)
    {
        var previousMode = mode;
        string previousMonitor = monitor;
        int previousSpacing = spacing;
        var original = visible.Select(w => new { w.Location, w.Zoom }).ToArray();
        if (!Apply(visible, areas, position, requested)) return;
        spacing = requested;
        mode = position;
        monitor = key;
        if (previousSpacing != spacing || visible.Where((w, i) => original[i].Location != w.Location || original[i].Zoom != w.Zoom).Any())
        {
            undo = () => {
                mode = previousMode;
                monitor = previousMonitor;
                spacing = previousSpacing;
                for (int i = 0; i < visible.Length; i++)
                    visible[i].PlaceAt(original[i].Location, original[i].Zoom);
            };
        }
        SaveChoice();
        system.RefreshPanel();
    }

    bool Apply(Widget[] visible, Rectangle[] areas, Placement position, int requested)
    {
        int[] zoom, gaps;
        Rectangle[] slots = WidgetLayout.ArrangeWithSpacing(areas, visible.Select(w => w.LayoutSize).ToArray(),
            system.DesktopScale, position, requested, out zoom, out gaps);
        if (slots == null) return false;
        applying = true;
        try
        {
            for (int i = 0; i < visible.Length; i++)
                visible[i].PlaceAt(slots[i].Location, zoom[i]);
        }
        finally { applying = false; }
        return true;
    }

    public void Undo()
    {
        if (undo == null) return;
        settle.Stop();
        applying = true;
        try { undo(); }
        finally { applying = false; ForgetUndo(); }
        SaveChoice();
    }

    public void Dispose()
    {
        disposed = true;
        SystemEvents.DisplaySettingsChanged -= DisplayChanged;
        foreach (var w in widgets)
        {
            w.ResizeEnd -= ManualMove;
            w.VisibleChanged -= VisibilityChanged;
            w.SizeChanged -= SizeChanged;
        }
        settle.Dispose();
        if (popup != null) popup.Close();
    }
}
