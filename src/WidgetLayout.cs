using System;
using System.Drawing;

// A click places the visible widgets in columns starting at the top right.
// Six windows are small enough to try all groupings, avoiding a needlessly
// narrow layout when a tall widget and a short one can share a column.
static class WidgetLayout
{
    public static Rectangle[] Plan(Rectangle area, Size[] logical, float dpi, out int percent)
    {
        var result = new Rectangle[logical.Length];
        var sizes = new Size[logical.Length];
        for (percent = 100; percent > 0; percent--)
        {
            float scale = dpi * percent / 100f;
            int width = 0;
            for (int i = 0; i < sizes.Length; i++)
            {
                sizes[i] = Scaled(logical[i], scale);
                width = Math.Max(width, sizes[i].Width);
            }
            // Keep the native size whenever possible, reducing gutters first.
            for (int columns = 1; columns <= sizes.Length; columns++)
            {
                for (int spacing = 8; spacing >= 4; spacing -= 4)
                {
                    int gap = Math.Max(1, (int)Math.Round(spacing * scale));
                    if (columns * (width + gap) + gap > area.Width) continue;
                    if (Place(0, area, sizes, width, gap, new int[columns], result)) return result;
                }
            }
        }
        return null;
    }

    public static Size Scaled(Size size, float scale)
    {
        return new Size((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale));
    }

    static bool Place(int index, Rectangle area, Size[] sizes, int width, int gap, int[] used, Rectangle[] result)
    {
        if (index == sizes.Length) return true;
        var size = sizes[index];
        for (int col = 0; col < used.Length; col++)
        {
            int before = used[col];
            if (before + size.Height + gap * 2 > area.Height) continue;
            int right = area.Right - gap - col * (width + gap);
            result[index] = new Rectangle(right - size.Width, area.Top + gap + before, size.Width, size.Height);
            used[col] += size.Height + gap;
            if (Place(index + 1, area, sizes, width, gap, used, result)) return true;
            used[col] = before;
            if (before == 0) break; // all empty columns are equivalent
        }
        return false;
    }
}
