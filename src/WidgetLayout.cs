using System;
using System.Drawing;
using System.Linq;

enum Placement { Left, Right, Center, Spread }

// Pack from the top right before aligning the group within its working area.
// Six windows are small enough to try all groupings, avoiding a needlessly
// narrow layout when a tall widget and a short one can share a column.
static class WidgetLayout
{
    public const int MinGap = 4;
    public const int MaxGap = 64;
    const int AutoLimit = 48;

    // Zero is automatic. Explicit values are in 96-dpi pixels, just like widget sizes.
    public static int Spacing(int value) { return value >= MinGap && value <= MaxGap ? value : 0; }

    public static Rectangle[] Plan(Rectangle area, Size[] logical, float dpi, out int percent)
    {
        int gap;
        return Fit(area, logical, dpi, 0, out percent, out gap);
    }

    static Rectangle[] Fit(Rectangle area, Size[] logical, float dpi, int requested, out int percent, out int gap)
    {
        percent = gap = 0;
        if (logical.Length == 0 || dpi <= 0 || area.Width <= 0 || area.Height <= 0) return null;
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
            // Preserve readable widget sizes and the smallest possible column count.
            // Increasing the requested space must never shrink widgets or add columns.
            for (int columns = 1; columns <= sizes.Length; columns++)
            {
                int edge = Math.Max(1, (int)Math.Round(8 * scale));
                int floor = Math.Max(1, (int)Math.Round(MinGap * scale));
                if (!Pack(area, sizes, width, columns, edge, floor, floor, result))
                {
                    edge = floor;
                    if (!Pack(area, sizes, width, columns, edge, floor, floor, result)) continue;
                }
                if (sizes.Length == 1)
                {
                    result[0].Y = area.Top + Math.Min(edge, (area.Height - sizes[0].Height) / 2);
                    return result;
                }

                // Repack for each candidate, so a tall column can share its load with
                // a shorter one. The cap keeps sparse desktops from looking scattered.
                int target = requested == 0 ? Math.Min((int)Math.Round(AutoLimit * scale), area.Height / 25)
                    : (int)Math.Round(requested * dpi);
                int lo = floor, hi = Math.Max(lo, target);
                while (lo < hi)
                {
                    int trial = (lo + hi + 1) / 2;
                    int margin = requested == 0 ? trial : floor;
                    if (Pack(area, sizes, width, columns, edge, margin, trial, result)) lo = trial;
                    else hi = trial - 1;
                }
                // Prefer equal top/bottom breathing room. A fixed gap can use the
                // space at the edges first if it would otherwise be reduced.
                if (!Pack(area, sizes, width, columns, edge, lo, lo, result))
                {
                    Pack(area, sizes, width, columns, edge, floor, lo, result);
                    int extra = area.Bottom - result.Max(r => r.Bottom) - floor;
                    for (int i = 0; i < result.Length; i++) result[i].Y += extra / 2;
                }
                gap = lo;
                return result;
            }
        }
        return null;
    }

    static bool Pack(Rectangle area, Size[] sizes, int width, int columns, int edge, int margin, int gap, Rectangle[] result)
    {
        if (columns * width + (columns - 1) * gap + edge * 2 > area.Width) return false;
        return Place(0, area, sizes, width, edge, margin, gap, new int[columns], result);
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
        int[] gaps;
        return ArrangeWithSpacing(areas, logical, dpi, mode, 0, out zoom, out gaps);
    }

    public static Rectangle[] ArrangeWithSpacing(Rectangle[] areas, Size[] logical, float dpi,
        Placement mode, int requested, out int[] zoom, out int[] gaps)
    {
        requested = Spacing(requested);
        gaps = new int[areas.Length];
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
            var slots = Fit(area, sizes, dpi, requested, out percent, out gaps[i]);
            if (slots == null) return null;
            Align(area, slots, mode, gaps[i]);
            gaps[i] = (int)Math.Round(gaps[i] / dpi);
            Array.Copy(slots, 0, result, offset, count);
            for (int j = 0; j < count; j++) zoom[offset + j] = percent;
            offset += count;
        }
        return result;
    }

    static void Align(Rectangle area, Rectangle[] slots, Placement mode, int spacing)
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
        int edge = Math.Min(slots[0].Top - area.Top, area.Right - slots[0].Right);
        int width = slots.Max(r => r.Width);
        var columns = Enumerable.Range(0, slots.Length).GroupBy(i => slots[i].Right)
            .Select(g => g.ToList()).ToList();
        int desired = Math.Min((area.Width - 2 * edge + spacing) / (width + spacing), Math.Max(2, (slots.Length + 1) / 2));
        while (columns.Count < desired)
        {
            var longest = columns.OrderByDescending(c => c.Count).First();
            int split = (longest.Count + 1) / 2;
            columns.Insert(columns.IndexOf(longest) + 1, longest.GetRange(split, longest.Count - split));
            longest.RemoveRange(split, longest.Count - split);
        }
        // In Spread the gaps also absorb the remaining desktop space. Use
        // the chosen spacing as a border inset, keeping room for every stack.
        int freeWidth = area.Width - columns.Count * width - (columns.Count - 1) * spacing;
        int freeHeight = columns.Min(col => area.Height - col.Sum(i => slots[i].Height) - (col.Count - 1) * spacing);
        int horizontal = Math.Min(spacing, freeWidth / 2);
        int vertical = Math.Min(spacing, freeHeight / 2);
        for (int c = 0; c < columns.Count; c++)
        {
            var column = columns[c];
            int x = area.Left + horizontal + EvenSpace(area.Width - horizontal * 2 - width, c, columns.Count);
            int free = area.Height - vertical * 2 - column.Sum(i => slots[i].Height);
            int y = area.Top + vertical;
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

    static bool Place(int index, Rectangle area, Size[] sizes, int width, int edge, int margin, int gap, int[] used, Rectangle[] result)
    {
        if (index == sizes.Length) return true;
        var size = sizes[index];
        for (int col = 0; col < used.Length; col++)
        {
            int before = used[col];
            if (before + size.Height + margin * 2 > area.Height) continue;
            int right = area.Right - edge - col * (width + gap);
            result[index] = new Rectangle(right - size.Width, area.Top + margin + before, size.Width, size.Height);
            used[col] += size.Height + gap;
            if (Place(index + 1, area, sizes, width, edge, margin, gap, used, result)) return true;
            used[col] = before;
            if (before == 0) break; // all empty columns are equivalent
        }
        return false;
    }
}
