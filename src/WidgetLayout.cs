using System;
using System.Drawing;
using System.Linq;

enum Placement { Left, Right, Center, Spread }

// Pack from the top right before aligning the group within its working area.
// Six windows are small enough to try all groupings, avoiding a needlessly
// narrow layout when a tall widget and a short one can share a column.
static class WidgetLayout
{
    public static Rectangle[] Plan(Rectangle area, Size[] logical, float dpi, out int percent)
    {
        if (logical.Length == 0 || dpi <= 0 || area.Width <= 0 || area.Height <= 0) { percent = 0; return null; }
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

    // Keep a draggable piece of the title strip on a real monitor.
    public static bool Reachable(Rectangle area, Rectangle window)
    {
        var header = new Rectangle(window.Left, window.Top, window.Width, Math.Min(window.Height, 36));
        var hit = Rectangle.Intersect(area, header);
        return hit.Width >= Math.Min(window.Width, 48) && hit.Height >= Math.Min(header.Height, 16);
    }

    // Each monitor has its own working area. Never pack into the virtual desktop:
    // it can include empty space between monitors and more than one taskbar.
    public static Rectangle[] Arrange(Rectangle[] areas, Size[] logical, float dpi, Placement mode, out int[] zoom)
    {
        zoom = new int[logical.Length];
        if (areas.Length == 0 || logical.Length == 0 || dpi <= 0) return null;
        var result = new Rectangle[logical.Length];
        int offset = 0;
        for (int i = 0; i < areas.Length && offset < logical.Length; i++)
        {
            int count = logical.Length / areas.Length + (i < logical.Length % areas.Length ? 1 : 0);
            var sizes = new Size[count];
            Array.Copy(logical, offset, sizes, 0, count);
            int percent;
            Rectangle area = areas[i];
            var slots = Plan(area, sizes, dpi, out percent);
            if (slots == null) return null;
            Align(area, slots, mode);
            Array.Copy(slots, 0, result, offset, count);
            for (int j = 0; j < count; j++) zoom[offset + j] = percent;
            offset += count;
        }
        return result;
    }

    static void Align(Rectangle area, Rectangle[] slots, Placement mode)
    {
        if (mode == Placement.Right) return;
        if (mode == Placement.Left)
        {
            for (int i = 0; i < slots.Length; i++)
                slots[i].X = area.Left + (area.Right - slots[i].Right);
            return;
        }
        if (mode == Placement.Center || slots.Length == 1)
        {
            var box = slots.Aggregate(Rectangle.Union);
            int dx = area.Left + (area.Width - box.Width) / 2 - box.Left;
            int dy = area.Top + (area.Height - box.Height) / 2 - box.Top;
            for (int i = 0; i < slots.Length; i++) slots[i].Offset(dx, dy);
            return;
        }

        // Spread the same fitted columns across the screen. Split long stacks
        // first, but only when another column fits at the current zoom.
        int gap = slots[0].Top - area.Top, width = slots.Max(r => r.Width);
        var columns = Enumerable.Range(0, slots.Length).GroupBy(i => slots[i].Right)
            .Select(g => g.ToList()).ToList();
        int desired = Math.Min((area.Width - gap) / (width + gap), Math.Max(2, (slots.Length + 1) / 2));
        while (columns.Count < desired)
        {
            var longest = columns.OrderByDescending(c => c.Count).First();
            int split = (longest.Count + 1) / 2;
            columns.Insert(columns.IndexOf(longest) + 1, longest.GetRange(split, longest.Count - split));
            longest.RemoveRange(split, longest.Count - split);
        }
        for (int c = 0; c < columns.Count; c++)
        {
            var column = columns[c];
            int x = area.Left + gap + EvenSpace(area.Width - gap * 2 - width, c, columns.Count);
            int free = area.Height - gap * 2 - column.Sum(i => slots[i].Height);
            int y = area.Top + gap;
            for (int row = 0; row < column.Count; row++)
            {
                int i = column[row];
                int inset = column.Count == 1 && columns.Count > 1 ? (c % 2 == 0 ? 0 : free)
                    : EvenSpace(free, row, column.Count);
                slots[i].Location = new Point(x, y + inset);
                y += slots[i].Height;
            }
        }
    }

    static int EvenSpace(int space, int index, int count)
    {
        return count == 1 ? space / 2 : space * index / (count - 1);
    }

    // Prefer the space above the trigger. At an edge, open below or slide
    // inside this monitor rather than straddling a second one.
    public static Point PopupLocation(Rectangle area, Rectangle anchor, Size size, int gap)
    {
        int x = anchor.Right - size.Width + gap * 2;
        int y = anchor.Top - size.Height - gap;
        if (y < area.Top && anchor.Bottom + gap + size.Height <= area.Bottom) y = anchor.Bottom + gap;
        return new Point(Math.Max(area.Left, Math.Min(x, area.Right - size.Width)),
            Math.Max(area.Top, Math.Min(y, area.Bottom - size.Height)));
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
