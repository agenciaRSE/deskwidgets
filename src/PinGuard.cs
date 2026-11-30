using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

// Watches what makes a pinned widget fall behind other windows. Each Widget repairs itself (Widget.GuardPin);
// this class finds the problem and keeps the context to explain it in %APPDATA%\DeskWidgets\pin.log.
// The log has process names and window classes only, never window titles.
static class PinGuard
{
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc cb, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetWindowBand(IntPtr h, out uint band); // undocumented
    [DllImport("user32.dll")] static extern uint InSendMessageEx(IntPtr reserved);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
    struct RECT { public int L, T, R, B; }

    public static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated"); // Explorer restarted
    static readonly int ownPid = Process.GetCurrentProcess().Id;
    static WinEventProc callback; // kept referenced: Windows calls it for as long as the app runs
    static string fgNow = "?", fgPrev = "?", sysEvent = "none";
    static DateTime fgAt = DateTime.Now;

    // Call on the UI thread: the hook delivers its events through that thread's message loop.
    public static void Start(Action check)
    {
        fgNow = Name(Native.GetForegroundWindow());
        callback = (hook, ev, h, obj, child, thread, time) =>
        {
            fgPrev = fgNow;
            fgNow = Name(h);
            fgAt = DateTime.Now;
            check();
        };
        if (SetWinEventHook(3, 3 /* EVENT_SYSTEM_FOREGROUND */, IntPtr.Zero, callback, 0, 0, 0 /* out of context */) == IntPtr.Zero)
            Log("foreground hook failed; only the 1 s check is running");
        SystemEvents.DisplaySettingsChanged += (s, e) => Note("display settings changed");
        SystemEvents.PowerModeChanged += (s, e) => Note("power " + e.Mode);
        SystemEvents.SessionSwitch += (s, e) => Note("session " + e.Reason);
    }

    public static void Note(string what) { sysEvent = what + " at " + DateTime.Now.ToString("s"); }

    static bool IsTop(IntPtr h) { return (GetWindowLong(h, -20 /* GWL_EXSTYLE */) & 8 /* WS_EX_TOPMOST */) != 0; }

    // The shell's own layers (Start, notifications…) always sit above normal topmost windows: band 1 is the desktop's.
    static uint Band(IntPtr h)
    {
        uint b;
        try { return GetWindowBand(h, out b) ? b : 1; } catch (EntryPointNotFoundException) { return 1; }
    }

    // Windows above h that the user can see, nearest first, without our own (dialogs, menus, other widgets).
    static IEnumerable<IntPtr> Above(IntPtr h)
    {
        int n = 0; // the order can change while we walk it: never loop forever
        for (var p = GetWindow(h, 3 /* GW_HWNDPREV */); p != IntPtr.Zero && n++ < 2000; p = GetWindow(p, 3))
        {
            int pid, cloaked;
            if (!MemNative.IsWindowVisible(p) || MemNative.IsIconic(p)) continue;
            if (DwmGetWindowAttribute(p, 14 /* DWMWA_CLOAKED */, out cloaked, 4) == 0 && cloaked != 0) continue;
            MemNative.GetWindowThreadProcessId(p, out pid);
            if (pid != ownPid) yield return p;
        }
    }

    // null = fine. Windows can leave the topmost bit set on a window that sits under normal ones, so the bit alone
    // proves nothing: also look for a normal window above. Other topmost windows may be above; that is allowed.
    public static string Problem(IntPtr h)
    {
        if (!IsTop(h)) return "lost the topmost bit";
        foreach (var p in Above(h))
            if (!IsTop(p) && Band(p) == 1) return "topmost bit set, but under " + Name(p);
        return null;
    }

    // Raises h without activating it. NOTOPMOST first: with the bit already set, TOPMOST alone may change nothing.
    public static void Raise(IntPtr h)
    {
        const uint flags = 0x213; // NOSIZE|NOMOVE|NOACTIVATE|NOOWNERZORDER
        if (IsTop(h)) Native.SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, flags);
        Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, flags);
    }

    // Who asked for a z-order change. Windows does not say which process, only whether it came from outside this thread.
    public static string Request(IntPtr after)
    {
        long a = after.ToInt64();
        string where = a == 0 ? "TOP" : a == 1 ? "BOTTOM" : a == -1 ? "TOPMOST" : a == -2 ? "NOTOPMOST" : "after " + Name(after) + (IsTop(after) ? " (topmost)" : "");
        return where + (InSendMessageEx(IntPtr.Zero) != 0 ? ", from another thread or process" : ", from this thread or the system")
            + ", at " + DateTime.Now.ToString("HH:mm:ss.fff");
    }

    public static string Context()
    {
        return "foreground " + fgNow + " since " + fgAt.ToString("HH:mm:ss.fff") + " (before: " + fgPrev + "); last system event: " + sysEvent;
    }

    // What covers h right now, including other topmost windows, which Problem() accepts.
    public static string Covering(IntPtr h)
    {
        var list = new List<string>();
        RECT me, r;
        GetWindowRect(h, out me);
        var mine = Rectangle.FromLTRB(me.L, me.T, me.R, me.B);
        foreach (var p in Above(h))
        {
            if (!GetWindowRect(p, out r) || !mine.IntersectsWith(Rectangle.FromLTRB(r.L, r.T, r.R, r.B))) continue;
            list.Add(Name(p) + (IsTop(p) ? " topmost" : "") + " band " + Band(p));
            if (list.Count == 6) break;
        }
        return list.Count == 0 ? "nothing" : string.Join(", ", list);
    }

    static string Name(IntPtr h)
    {
        if (h == IntPtr.Zero) return "none";
        int pid;
        MemNative.GetWindowThreadProcessId(h, out pid);
        var cls = new StringBuilder(128);
        MemNative.GetClassName(h, cls, cls.Capacity);
        string proc = "pid " + pid;
        try { using (var p = Process.GetProcessById(pid)) proc = p.ProcessName; } catch { }
        return proc + " [" + cls + "]";
    }

    public static void Log(string text)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "pin.log");
            // Two files of 256 KB at most.
            if (File.Exists(file) && new FileInfo(file).Length > 256 * 1024)
            {
                File.Delete(file + ".old");
                File.Move(file, file + ".old");
            }
            File.AppendAllText(file, DateTime.Now.ToString("s") + " " + text + "\r\n");
        }
        catch { }
    }
}
