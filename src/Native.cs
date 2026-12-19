using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

static class Native
{
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);

    // SMBIOS capacity includes RAM reserved for hardware, e.g. a unified-memory GPU.
    // Read it once. Load and pressure alerts still use the OS-visible total.
    static readonly Lazy<ulong> installed = new Lazy<ulong>(() =>
    {
        ulong kib;
        return GetPhysicallyInstalledSystemMemory(out kib) ? kib * 1024UL : 0;
    });

    public static string InstalledRam(ulong usable)
    {
        if (usable == 0 || installed.Value < usable) return null;
        return (installed.Value / 1073741824.0).ToString("0.#") + " GB";
    }

    // Called only on the UI thread. The two panels share a sample even though
    // enumerating applications in the background can take several seconds.
    static MEMORYSTATUSEX displayedMemory;
    static ulong sampledAt;
    public static MEMORYSTATUSEX DisplayMemory()
    {
        ulong now = GetTickCount64();
        if (displayedMemory.ullTotalPhys == 0 || now - sampledAt >= 750)
        {
            var next = new MEMORYSTATUSEX { dwLength = 64 };
            if (GlobalMemoryStatusEx(ref next) && next.ullTotalPhys > 0 && next.ullAvailPhys <= next.ullTotalPhys)
            {
                displayedMemory = next;
                sampledAt = now;
            }
        }
        return displayedMemory;
    }

    [DllImport("iphlpapi.dll")] public static extern int GetBestInterface(uint destAddr, out uint index);
    [DllImport("iphlpapi.dll")] public static extern int GetIpNetTable(IntPtr table, ref int size, bool order);
}

// Performance counters through PDH with English paths, so it works on any Windows language.
sealed class Pdh
{
    const uint FMT = 0x200 | 0x8000; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
    const uint MORE_DATA = 0x800007D2;

    [StructLayout(LayoutKind.Explicit)]
    struct Value { [FieldOffset(0)] public uint CStatus; [FieldOffset(8)] public double V; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string src, IntPtr user, out IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr c, uint fmt, IntPtr type, out Value v);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr c, uint fmt, ref uint size, out uint count, IntPtr buf);

    readonly IntPtr q;
    public Pdh() { PdhOpenQuery(null, IntPtr.Zero, out q); }

    public IntPtr Add(string path)
    {
        IntPtr c;
        return PdhAddEnglishCounter(q, path, IntPtr.Zero, out c) == 0 ? c : IntPtr.Zero;
    }

    public void Collect() { PdhCollectQueryData(q); }

    public double Get(IntPtr c)
    {
        Value v;
        if (c == IntPtr.Zero || PdhGetFormattedCounterValue(c, FMT, IntPtr.Zero, out v) != 0 || v.CStatus > 1) return double.NaN;
        return v.V;
    }

    // Every valid instance of a wildcard counter: name and value. null when the counter is unreadable.
    public List<KeyValuePair<string, double>> Items(IntPtr c)
    {
        var list = new List<KeyValuePair<string, double>>();
        if (c == IntPtr.Zero) return null;
        uint size = 0, count;
        if (PdhGetFormattedCounterArray(c, FMT, ref size, out count, IntPtr.Zero) != MORE_DATA) return list;
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(c, FMT, ref size, out count, buf) != 0) return null;
            // PDH_FMT_COUNTERVALUE_ITEM (x64): name pointer at 0, CStatus at 8, the double at 16; 24 bytes.
            for (int i = 0; i < count; i++)
            {
                int o = i * 24;
                if ((uint)Marshal.ReadInt32(buf, o + 8) > 1) continue;
                string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buf, o)) ?? "";
                list.Add(new KeyValuePair<string, double>(name, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buf, o + 16))));
            }
            return list;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // GPU engines: summed per adapter (the luid_0x… part of the instance name), busiest adapter wins,
    // as Task Manager shows it. Summing all adapters adds the Intel and NVIDIA loads of an Optimus laptop.
    public double MaxPerAdapter(IntPtr c)
    {
        var items = Items(c);
        if (items == null) return double.NaN;
        var per = new Dictionary<string, double>();
        foreach (var kv in items)
        {
            int a = kv.Key.IndexOf("luid_", StringComparison.Ordinal);
            int b = a < 0 ? -1 : kv.Key.IndexOf("_phys", a, StringComparison.Ordinal);
            string luid = a < 0 ? "" : b > a ? kv.Key.Substring(a, b - a) : kv.Key.Substring(a);
            double v; per.TryGetValue(luid, out v); per[luid] = v + kv.Value;
        }
        return per.Count == 0 ? 0 : per.Values.Max();
    }

    // The lowest value over every instance but _Total, e.g. the idle time of the busiest disk.
    public double MinExceptTotal(IntPtr c)
    {
        var items = Items(c);
        if (items == null) return double.NaN;
        var v = items.Where(kv => kv.Key != "_Total").Select(kv => kv.Value).ToList();
        return v.Count == 0 ? 100 : v.Min();
    }
}

sealed class WifiInfo
{
    public string Ssid, Bssid;
    public int Signal, Rssi, Channel, Phy;
    public double RxMbps, TxMbps;

    public string Standard
    {
        get
        {
            switch (Phy)
            {
                case 4: return "802.11a"; case 5: return "802.11b"; case 6: return "802.11g";
                case 7: return "Wi-Fi 4"; case 8: return "Wi-Fi 5"; case 10: return "Wi-Fi 6"; case 11: return "Wi-Fi 7";
                default: return "Wi-Fi";
            }
        }
    }
    public string Band { get { return Channel == 0 ? "" : Channel <= 14 ? L.T("2.4 GHz", "2,4 GHz") : "5 GHz"; } }
}

// Native Wi-Fi API: signal, RSSI, link rate and channel without spawning netsh.
sealed class Wlan
{
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint ver, IntPtr r, out uint neg, out IntPtr h);
    [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr h, ref Guid g, uint op, IntPtr r, out uint size, out IntPtr data, IntPtr type);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

    readonly IntPtr h;
    public Wlan() { uint v; if (WlanOpenHandle(2, IntPtr.Zero, out v, out h) != 0) h = IntPtr.Zero; }

    int QueryInt(Guid g, uint op)
    {
        uint size; IntPtr p;
        if (WlanQueryInterface(h, ref g, op, IntPtr.Zero, out size, out p, IntPtr.Zero) != 0) return 0;
        try { return Marshal.ReadInt32(p); } finally { WlanFreeMemory(p); }
    }

    public WifiInfo Query(Guid g)
    {
        if (h == IntPtr.Zero) return null;
        uint size; IntPtr p;
        if (WlanQueryInterface(h, ref g, 7 /* current_connection */, IntPtr.Zero, out size, out p, IntPtr.Zero) != 0) return null;
        var w = new WifiInfo();
        try
        {
            if (Marshal.ReadInt32(p, 0) != 1) return null; // wlan_interface_state_connected
            // WLAN_CONNECTION_ATTRIBUTES offsets: association attributes start at 520.
            var ssid = new byte[Math.Min(Marshal.ReadInt32(p, 520), 32)];
            Marshal.Copy(IntPtr.Add(p, 524), ssid, 0, ssid.Length);
            w.Ssid = Encoding.UTF8.GetString(ssid);
            var mac = new byte[6];
            Marshal.Copy(IntPtr.Add(p, 560), mac, 0, 6);
            w.Bssid = BitConverter.ToString(mac).Replace('-', ':').ToLowerInvariant();
            w.Phy = Marshal.ReadInt32(p, 568);
            w.Signal = Marshal.ReadInt32(p, 576);
            w.RxMbps = Marshal.ReadInt32(p, 580) / 1000.0;
            w.TxMbps = Marshal.ReadInt32(p, 584) / 1000.0;
        }
        finally { WlanFreeMemory(p); }
        w.Rssi = QueryInt(g, 0x10000102);
        w.Channel = QueryInt(g, 8);
        return w;
    }
}

sealed class Device { public IPAddress Ip; public string Mac, Name; }

static class Arp
{
    // IPv4 neighbours learnt on one interface (MIB_IPNETROW = 24 bytes).
    public static List<Device> Read(int ifIndex, uint broadcast)
    {
        var list = new List<Device>();
        int size = 0;
        Native.GetIpNetTable(IntPtr.Zero, ref size, true);
        if (size <= 0) return list;
        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            if (Native.GetIpNetTable(buf, ref size, true) != 0) return list;
            int n = Marshal.ReadInt32(buf);
            for (int i = 0; i < n; i++)
            {
                int off = 4 + i * 24;
                int type = Marshal.ReadInt32(buf, off + 20);
                if (Marshal.ReadInt32(buf, off) != ifIndex || (type != 3 && type != 4) || Marshal.ReadInt32(buf, off + 4) != 6) continue;
                var mac = new byte[6];
                Marshal.Copy(IntPtr.Add(buf, off + 8), mac, 0, 6);
                if ((mac[0] & 1) != 0) continue; // multicast / broadcast MAC
                uint addr = (uint)Marshal.ReadInt32(buf, off + 16);
                var ip = new IPAddress(addr);
                byte first = ip.GetAddressBytes()[0];
                if (first >= 224 || NetMath.ToHost(ip) == broadcast) continue;
                list.Add(new Device { Ip = ip, Mac = BitConverter.ToString(mac).Replace('-', ':').ToLowerInvariant() });
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }
}

static class NetMath
{
    public static uint ToHost(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }
    public static IPAddress FromHost(uint v)
    {
        return new IPAddress(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });
    }
}
