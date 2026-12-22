using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// A shared backing surface keeps text, icons and native button rectangles aligned
// at fractional DPI. Buttons still expose a name, focus and a default action.
class TodayButton : Button
{
    internal Action Run;
    internal Bitmap Page;
    bool hover;

    public TodayButton()
    {
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        DoubleBuffered = true;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (Run != null) Run();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Page == null) return;
        var g = e.Graphics;
        g.DrawImage(Page, ClientRectangle, Bounds, GraphicsUnit.Pixel);
        if (!hover && !(Focused && ShowFocusCues)) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = TodaySurface.Round(new RectangleF(1, 1, Width - 2, Height - 2), 6))
        {
            if (hover) using (var fill = new SolidBrush(Color.FromArgb(21, Color.White))) g.FillPath(fill, shape);
            if (Focused && ShowFocusCues)
                using (var edge = new Pen(Theme.Blue, 1.5f)) g.DrawPath(edge, shape);
        }
    }
}

sealed class TodaySurface : IDisposable
{
    public readonly Graphics G;
    public static readonly Color Canvas = Color.FromArgb(13, 19, 30);
    public static readonly Color Card = Color.FromArgb(23, 32, 47);
    public static readonly Color Edge = Color.FromArgb(49, 63, 83);
    public static readonly Color Muted = Color.FromArgb(166, 183, 206);
    public static readonly Color White = Color.FromArgb(244, 247, 252);
    public static readonly Color Blue = Color.FromArgb(116, 203, 255);
    public static readonly Color Green = Color.FromArgb(107, 230, 190);
    public static readonly Color Pink = Color.FromArgb(255, 133, 186);
    public static readonly Color Purple = Color.FromArgb(194, 169, 255);
    public static readonly Color Orange = Color.FromArgb(255, 169, 123);
    public static readonly Color Gold = Color.FromArgb(254, 206, 117);
    public static readonly Color Soft = Color.FromArgb(34, 46, 65);
    readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
    readonly StringFormat line = new StringFormat(StringFormat.GenericTypographic);
    readonly StringFormat wrap = new StringFormat(StringFormat.GenericTypographic);
    readonly float scale;

    public TodaySurface(Bitmap page, float dpi)
    {
        scale = dpi;
        G = Graphics.FromImage(page);
        G.Clear(Canvas);
        G.SmoothingMode = SmoothingMode.AntiAlias;
        G.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        G.ScaleTransform(dpi, dpi);
        line.Trimming = StringTrimming.EllipsisCharacter;
        line.FormatFlags = StringFormatFlags.NoWrap;
        line.LineAlignment = StringAlignment.Center;
        wrap.FormatFlags = StringFormatFlags.LineLimit;
        wrap.Trimming = StringTrimming.EllipsisCharacter;
    }

    public void Dispose()
    {
        G.Dispose();
        foreach (var font in fonts.Values) font.Dispose();
        line.Dispose();
        wrap.Dispose();
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public void Box(float x, float y, float w, float h, Color fill, float radius, bool border = false)
    {
        using (var shape = Round(new RectangleF(x, y, w, h), radius))
        {
            using (var brush = new SolidBrush(fill)) G.FillPath(brush, shape);
            if (border) using (var pen = new Pen(Edge, 1 / scale)) G.DrawPath(pen, shape);
        }
    }

    public void Rule(float x, float y, float width)
    {
        using (var brush = new SolidBrush(Edge)) G.FillRectangle(brush, x, (float)Math.Round(y * scale) / scale, width, 1 / scale);
    }

    public void Dot(float x, float y, float radius, Color c)
    {
        using (var brush = new SolidBrush(c)) G.FillEllipse(brush, x - radius, y - radius, radius * 2, radius * 2);
    }

    Font Face(int size, bool bold)
    {
        int key = bold ? -size : size;
        Font font;
        if (!fonts.TryGetValue(key, out font)) fonts[key] = font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size, GraphicsUnit.Pixel);
        return font;
    }

    public float Width(string value, int size, bool bold)
    {
        return (float)Math.Ceiling(G.MeasureString(value, Face(size, bold), PointF.Empty, line).Width);
    }

    public void Text(string value, float x, float y, float w, float h, int size, Color ink, bool bold = false, int align = 0, bool twoLines = false)
    {
        if (w <= 1 || h <= 1 || string.IsNullOrEmpty(value)) return;
        var format = twoLines ? wrap : line;
        format.Alignment = align == 0 ? StringAlignment.Near : align == 1 ? StringAlignment.Center : StringAlignment.Far;
        using (var brush = new SolidBrush(ink))
            G.DrawString(value, Face(size, bold), brush, new RectangleF(x, y, w, h), format);
    }

    public void Mark(float x, float y)
    {
        Box(x, y, 13, 13, Blue, 4);
        Box(x + 16, y, 13, 20, Purple, 4);
        Box(x, y + 16, 13, 13, Green, 4);
        Box(x + 16, y + 23, 13, 6, Color.FromArgb(98, 120, 157), 3);
    }

    // Icons share a 20-unit grid. No dependence on an icon font or remote assets.
    public void Icon(string name, float x, float y, float size, Color color, bool filled = false)
    {
        var saved = G.Save();
        G.TranslateTransform(x, y);
        G.ScaleTransform(size / 20, size / 20);
        using (var p = new Pen(color, 1.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            switch (name)
            {
                case "mail":
                    using (var shape = Round(new RectangleF(1.5f, 3.5f, 17, 13), 2.5f)) G.DrawPath(p, shape);
                    G.DrawLines(p, new[] { new Point(2, 5), new Point(10, 11), new Point(18, 5) });
                    break;
                case "activity":
                    G.DrawLines(p, new[] { new Point(1, 10), new Point(5, 10), new Point(8, 3), new Point(12, 17), new Point(15, 10), new Point(19, 10) });
                    break;
                case "news":
                    using (var page = Round(new RectangleF(2, 2, 14, 16), 2)) G.DrawPath(p, page);
                    G.DrawLine(p, 18.5f, 6, 18.5f, 15);
                    G.DrawRectangle(p, 5, 5, 3, 4);
                    G.DrawLine(p, 11, 5, 13, 5);
                    G.DrawLine(p, 11, 9, 13, 9);
                    G.DrawLine(p, 5, 12, 13, 12);
                    G.DrawLine(p, 5, 15, 11, 15);
                    break;
                case "save":
                    var path = new[] { new Point(4, 2), new Point(16, 2), new Point(16, 18), new Point(10, 14), new Point(4, 18) };
                    if (filled) using (var b = new SolidBrush(color)) G.FillPolygon(b, path);
                    G.DrawPolygon(p, path);
                    break;
                case "pin":
                    G.DrawPolygon(p, new[] { new Point(5, 3), new Point(15, 3), new Point(13, 6), new Point(13, 10),
                        new Point(16, 13), new Point(4, 13), new Point(7, 10), new Point(7, 6) });
                    G.DrawLine(p, 10, 13, 10, 18);
                    break;
                case "close":
                    G.DrawLine(p, 4, 4, 16, 16);
                    G.DrawLine(p, 4, 16, 16, 4);
                    break;
                case "external":
                    G.DrawLine(p, 4, 16, 16, 4);
                    G.DrawLine(p, 6, 4, 16, 4);
                    G.DrawLine(p, 16, 4, 16, 14);
                    break;
                case "settings":
                    for (int i = 0; i < 3; i++)
                    {
                        int cx = i == 1 ? 13 : 7, cy = 4 + 6 * i;
                        G.DrawLine(p, 2, cy, cx - 2, cy);
                        G.DrawEllipse(p, cx - 2, cy - 2, 4, 4);
                        G.DrawLine(p, cx + 2, cy, 18, cy);
                    }
                    break;
                case "refresh":
                    G.DrawArc(p, 3, 3, 14, 14, -25, 300);
                    G.DrawLines(p, new[] { new Point(12, 2), new Point(16, 6), new Point(11, 7) });
                    break;
                case "previous": case "next":
                    int a = name == "next" ? 7 : 13;
                    G.DrawLines(p, new[] { new Point(a, 4), new Point(20 - a, 10), new Point(a, 16) });
                    break;
                case "check":
                    G.DrawLines(p, new[] { new Point(3, 10), new Point(8, 15), new Point(17, 5) });
                    break;
                case "clean":
                    G.DrawLine(p, 17, 2, 11, 9);
                    G.DrawPolygon(p, new[] { new Point(8, 7), new Point(13, 12), new Point(8, 18), new Point(2, 12) });
                    G.DrawLine(p, 5, 15, 8, 12);
                    break;
                case "inbox":
                    G.DrawPolygon(p, new[] {new Point(2,10), new Point(5,4), new Point(15,4), new Point(18,10), new Point(18,16), new Point(2,16)});
                    G.DrawLines(p, new[] {new Point(2,10), new Point(7,10), new Point(8,12), new Point(12,12), new Point(13,10), new Point(18,10)});
                    break;
                case "Claude": case "Codex":
                    G.ScaleTransform(20f / 14, 20f / 14);
                    WidgetSkin.Icon(G, name.ToLowerInvariant(), 0, 0, color);
                    break;
            }
        }
        G.Restore(saved);
    }
}
