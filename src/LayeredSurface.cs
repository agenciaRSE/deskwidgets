using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Top-down DIB shared by GDI+ and the compositor. Keep it across frames, including
// the small sprite repaints, so no HBITMAP is allocated or copied every 33 ms.
sealed class LayeredSurface : IDisposable
{
    public const int WindowStyle = 0x80000; // WS_EX_LAYERED
    public Bitmap Pixels { get; private set; }
    IntPtr dc, dib, original;

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public int size, width, height;
        public short planes, bitCount;
        public int compression, sizeImage, xPelsPerMeter, yPelsPerMeter, clrUsed, clrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Blend { public byte op, flags, alpha, format; }

    [DllImport("gdi32.dll", SetLastError = true)]
    static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll", SetLastError = true)]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader info, uint usage,
        out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, IntPtr position, ref Size size,
        IntPtr src, ref Point origin, uint key, ref Blend blend, uint flags);

    public LayeredSurface(Size size)
    {
        var info = new BitmapInfoHeader
        {
            size = Marshal.SizeOf(typeof(BitmapInfoHeader)),
            width = size.Width, height = -size.Height, planes = 1, bitCount = 32
        };
        try
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new Win32Exception();
            IntPtr bits;
            dib = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) throw new Win32Exception();
            original = SelectObject(dc, dib);
            if (original == IntPtr.Zero) throw new Win32Exception();
            Pixels = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits);
        }
        catch { Dispose(); throw; }
    }

    public bool Present(IntPtr handle)
    {
        var size = Pixels.Size;
        var origin = Point.Empty;
        var blend = new Blend { alpha = 255, format = 1 }; // AC_SRC_ALPHA
        // Null destination position leaves dragging and window placement to Windows.
        return UpdateLayeredWindow(handle, IntPtr.Zero, IntPtr.Zero, ref size,
            dc, ref origin, 0, ref blend, 2 /* ULW_ALPHA */);
    }

    public void Dispose()
    {
        if (Pixels != null) { Pixels.Dispose(); Pixels = null; }
        if (original != IntPtr.Zero) SelectObject(dc, original);
        if (dib != IntPtr.Zero) DeleteObject(dib);
        if (dc != IntPtr.Zero) DeleteDC(dc);
        dc = dib = original = IntPtr.Zero;
    }
}
