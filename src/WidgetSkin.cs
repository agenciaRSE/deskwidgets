using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Static parts of the panel. Every path is deterministic: the edge stays still
// when a graph changes, and only the lower corners move when Memory grows.
static class WidgetSkin
{
    public static Color Accent(string id)
    {
        switch (id)
        {
            case "net": return Theme.Blue;
            case "pc": return Color.FromArgb(153, 183, 255);
            case "cpu": return Color.FromArgb(100, 222, 243);
            case "mem": return Theme.Violet;
            case "claude": return Color.FromArgb(255, 170, 132);
            case "codex": return Theme.Green;
            case "antigravity": return Color.FromArgb(124, 156, 255);
            case "kimi": return Color.FromArgb(255, 198, 92);
            default: return Theme.Blue;
        }
    }

    // Opposite bevels, two small radii and a shallow step in the top rail.
    static GraphicsPath Outline(float w, float h)
    {
        var path = new GraphicsPath();
        path.AddLines(new[] {
            new PointF(0, 12), new PointF(12, 0), new PointF(64, 0),
            new PointF(68, 3), new PointF(94, 3), new PointF(98, 0)
        });
        path.AddArc(w - 16, 0, 16, 16, 270, 90);
        path.AddLine(w, h - 15, w - 15, h);
        path.AddArc(0, h - 12, 12, 12, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Bitmap Background(Size size, float scale, Color accent)
    {
        var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        float w = (size.Width - 1) / scale, h = (size.Height - 1) / scale;
        using (var g = Graphics.FromImage(image))
        using (var shape = Outline(w, h))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TranslateTransform(.5f, .5f);
            g.ScaleTransform(scale, scale);
            var bounds = new RectangleF(-1, -1, w + 2, h + 2);
            using (var ink = new LinearGradientBrush(bounds, Color.Black, Color.Black, 62f))
            {
                ink.InterpolationColors = new ColorBlend {
                    Positions = new[] { 0f, .39f, .76f, 1f },
                    Colors = new[] { Color.FromArgb(219, 24, 35, 51), Color.FromArgb(226, 13, 20, 32),
                        Color.FromArgb(218, 10, 16, 27), Color.FromArgb(211, 22, 29, 45) }
                };
                g.FillPath(ink, shape);
            }
            using (var light = new LinearGradientBrush(bounds, Color.Black, Color.Black, 49f))
            {
                light.InterpolationColors = new ColorBlend {
                    Positions = new[] { 0f, .22f, .49f, 1f },
                    Colors = new[] { Color.FromArgb(29, accent), Color.FromArgb(8, accent),
                        Color.FromArgb(0, accent), Color.FromArgb(0, accent) }
                };
                g.FillPath(light, shape);
            }
            // A hairline in physical pixels, with a brighter reflection on the two cuts.
            using (var rim = new LinearGradientBrush(bounds, Color.Black, Color.Black, 38f))
            {
                rim.InterpolationColors = new ColorBlend {
                    Positions = new[] { 0f, .22f, .57f, .88f, 1f },
                    Colors = new[] { Color.FromArgb(230, accent), Color.FromArgb(126, 158, 185, 218),
                        Color.FromArgb(65, 157, 177, 209), Color.FromArgb(99, 146, 170, 204), Color.FromArgb(199, accent) }
                };
                using (var edge = new Pen(rim, 1f / scale)) g.DrawPath(edge, shape);
            }
            using (var detail = new Pen(Color.FromArgb(215, accent), 1f / scale))
            {
                g.DrawLines(detail, new[] { new PointF(0, 27), new PointF(0, 12), new PointF(12, 0), new PointF(43, 0) });
                g.DrawLine(detail, w, h - 15, w - 15, h);
            }
        }
        return image;
    }

    // Tiny line icons drawn in a 14-unit box. No icon fonts or bitmap assets required.
    public static void Icon(Graphics g, string id, float x, float y, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        using (var p = new Pen(color, 1.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            switch (id)
            {
                case "net":
                    g.DrawArc(p, -2, 2, 18, 19, 225, 90);
                    g.DrawArc(p, 1, 5.2f, 12, 13, 225, 90);
                    g.DrawArc(p, 4, 8.5f, 6, 6, 225, 90);
                    using (var dot = new SolidBrush(color)) g.FillEllipse(dot, 6, 11, 2, 2);
                    break;
                case "pc":
                    g.DrawRectangle(p, .5f, 1.5f, 13, 9);
                    g.DrawLine(p, 7, 11, 7, 13);
                    g.DrawLine(p, 4, 13, 10, 13);
                    g.DrawLines(p, new[] { new PointF(3, 5), new PointF(5, 6.5f), new PointF(3, 8) });
                    g.DrawLine(p, 7, 8, 10, 8);
                    break;
                case "cpu":
                    g.DrawRectangle(p, 2.5f, 2.5f, 9, 9);
                    g.DrawRectangle(p, 5, 5, 4, 4);
                    for (int i = 4; i <= 10; i += 3)
                    {
                        g.DrawLine(p, i, 0, i, 2); g.DrawLine(p, i, 12, i, 14);
                        g.DrawLine(p, 0, i, 2, i); g.DrawLine(p, 12, i, 14, i);
                    }
                    break;
                case "mem":
                    g.DrawPolygon(p, new[] { new PointF(.5f, 4), new PointF(7, 1), new PointF(13.5f, 4), new PointF(7, 7) });
                    for (int i = 7; i <= 10; i += 3)
                        g.DrawLines(p, new[] { new PointF(.5f, i), new PointF(7, i + 3), new PointF(13.5f, i) });
                    break;
                case "claude":
                    g.TranslateTransform(7, 7);
                    for (int i = 0; i < 6; i++) { g.DrawLine(p, 0, -6.5f, 0, 6.5f); g.RotateTransform(30); }
                    break;
                case "codex":
                    g.DrawLines(p, new[] { new PointF(1, 3), new PointF(5.5f, 7), new PointF(1, 11) });
                    g.DrawLine(p, 7, 11, 13, 11);
                    break;
                case "antigravity":
                    g.DrawLines(p, new[] { new PointF(2, 12.5f), new PointF(7, 1.5f), new PointF(12, 12.5f) });
                    g.DrawArc(p, 1, 7.5f, 12, 5, 195, 150);
                    break;
                case "kimi":
                    g.DrawArc(p, 1.5f, 1.5f, 11, 11, 45, 250);
                    g.DrawArc(p, 5, 2, 9, 9, 80, 175);
                    using (var dot = new SolidBrush(color)) g.FillEllipse(dot, 10.5f, 2, 2.2f, 2.2f);
                    break;
            }
        }
        g.Restore(state);
    }
}
