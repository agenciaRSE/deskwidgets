using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

// A lightweight, keyboard-accessible window. The desktop widgets themselves
// never activate, so clicks on another widget also need to dismiss the flyout.
sealed class ArrangeFlyout : Form, IMessageFilter
{
    const int PanelWidth = 316;
    const int MarginSize = 14;
    const int Gap = 8;
    const int CardWidth = (PanelWidth - 2 * MarginSize - Gap) / 2;
    const int CardHeight = 91;
    static readonly Color Canvas = Color.FromArgb(16, 25, 40);
    static readonly Color Rim = Color.FromArgb(68, 87, 113);
    static readonly Color Ink = Color.FromArgb(160, 197, 255);
    readonly Rectangle anchor;
    readonly Rectangle[] displays;
    readonly Size[] sizes;
    readonly Color[] accents;
    readonly int original;
    readonly Placement? active;
    readonly float scale, desktopScale;
    readonly Choice[] screens;
    readonly Choice[] cards;
    readonly ToolTip tips = new ToolTip();
    readonly Font heading, label, small;
    readonly int panelHeight;
    readonly int spacingY;
    Choice auto, decrease, increase;
    string spacingText;
    int smallest, largest;
    bool limited;
    int selected;
    bool filtering;

    public event Action<int, Placement> Chosen;
    public event Action UndoRequested;

    public ArrangeFlyout(Rectangle area, Rectangle trigger, float dpi, Rectangle[] areas,
        string[] names, int primary, int initial, Placement? applied, Size[] widgets, Color[] colors, bool canUndo)
    {
        anchor = trigger;
        desktopScale = dpi;
        displays = areas;
        sizes = widgets;
        accents = colors;
        selected = original = initial;
        // A single widget cannot be split across screens. Center is the only
        // meaningful result of Spread in that case, so offer just three actions.
        bool single = widgets.Length == 1;
        cards = new Choice[single ? 3 : 4];
        active = single && applied == Placement.Spread ? Placement.Center : applied;
        Text = AccessibleName = L.T("Arrange widgets", "Ordenar widgets");
        AccessibleRole = AccessibleRole.Dialog;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Canvas;
        int n = displays.Length == 1 ? 0 : displays.Length + (single ? 0 : 1);
        int perRow = n == 4 ? 4 : 3;
        int rows = (n + perRow - 1) / perRow;
        spacingY = 46 + rows * 39 + (rows > 0 ? 1 : 0);
        int gridY = spacingY + (single ? 2 : 42);
        panelHeight = gridY + 2 * CardHeight + Gap + MarginSize + (canUndo ? 40 : 0);
        scale = Math.Min(dpi, Math.Min(area.Width / (float)PanelWidth, area.Height / (float)panelHeight));
        heading = new Font("Segoe UI Semibold", 16, GraphicsUnit.Pixel);
        label = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel);
        small = new Font("Segoe UI", 12, GraphicsUnit.Pixel);
        ClientSize = new Size(Px(PanelWidth), Px(panelHeight));
        Location = WidgetLayout.PopupLocation(area, anchor, ClientSize, Px(8));
        using (var shape = Rounded(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), Px(12)))
            Region = new Region(shape);

        screens = new Choice[n];
        for (int i = 0; i < n; i++)
        {
            int index = i;
            bool all = i == displays.Length;
            string name = all ? L.T("All displays", "Todas las pantallas") : L.T("Display ", "Pantalla ") + names[i];
            string text = all ? L.T("All", "Todas") : n <= 3 ? name : names[i];
            if (i == primary) name += L.T(" (primary)", " (principal)");
            int row = i / perRow, columns = Math.Min(perRow, n - row * perRow);
            float width = (PanelWidth - 2 * MarginSize + 6f) / columns - 6;
            screens[i] = AddChoice("screen" + i, name, MarginSize + i % perRow * (width + 6), 46 + row * 39, width, 32,
                (g, b, hot) => DrawScreen(g, b, hot, index, text, all), () => SelectDisplay(index));
            tips.SetToolTip(screens[i], name);
        }
        if (!single) AddSpacingControls();
        for (int i = 0; i < cards.Length; i++)
        {
            var placement = (Placement)i;
            string name = Caption(placement);
            cards[i] = AddChoice(placement.ToString(), name, MarginSize + i % 2 * (CardWidth + Gap),
                gridY + i / 2 * (CardHeight + Gap), single && i == 2 ? PanelWidth - 2 * MarginSize : CardWidth, CardHeight,
                (g, b, hot) => DrawCard(g, b, hot, placement), () => Pick(placement));
            cards[i].AccessibleDescription = L.T("Arrange visible widgets", "Ordenar los widgets visibles") + " · " + name;
        }
        if (canUndo)
        {
            string back = L.T("Undo last layout", "Deshacer distribución");
            AddChoice("undo", back, MarginSize, panelHeight - MarginSize - 32, PanelWidth - 2 * MarginSize, 32,
                (g, b, hot) => {
                    Tile(g, b, hot, false);
                    float x = (b.Width - g.MeasureString(back, label).Width - 18) / 2;
                    using (var p = new Pen(Theme.Amber, 1.5f) { LineJoin = LineJoin.Round })
                    {
                        g.DrawArc(p, x + 3, 12, 10, 9, -90, 180);
                        g.DrawLine(p, x + 8, 21, x + 3, 21);
                        g.DrawLines(p, new[] {new PointF(x + 5, 8), new PointF(x + 1, 12), new PointF(x + 5, 16)});
                        g.DrawLine(p, x + 1, 12, x + 8, 12);
                    }
                    CenterText(g, back, label, Theme.Amber, new RectangleF(18, 0, b.Width - 18, b.Height));
                }, () => { Close(); if (UndoRequested != null) UndoRequested(); });
        }
        AddChoice("close", L.T("Close", "Cerrar"), PanelWidth - 40, 8, 30, 30,
            (g, b, hot) => {
                if (hot) Tile(g, b, true, false);
                using (var p = new Pen(hot ? Theme.Text : Theme.Dim, 1.6f))
                {
                    g.DrawLine(p, 10, 10, 20, 20);
                    g.DrawLine(p, 10, 20, 20, 10);
                }
            }, Close);
        SelectDisplay(initial);
        ActiveControl = cards[(int)(active ?? Placement.Right)];
    }

    int Px(float n) { return (int)Math.Round(n * scale); }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.ExStyle |= 0x80; return cp; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(scale, scale);
        using (var shape = Rounded(new RectangleF(.6f, .6f, PanelWidth - 1.2f, panelHeight - 1.2f), 12))
        using (var edge = new Pen(Rim, 1))
            g.DrawPath(edge, shape);
        using (var p = new Pen(Ink, 1.5f))
        {
            for (int i = 0; i < 4; i++)
                g.DrawRectangle(p, 17 + i % 2 * 8, 16 + i / 2 * 8, 5, 5);
        }
        using (var brush = new SolidBrush(Theme.Text)) g.DrawString(Text, heading, brush, 38, 12);
        if (auto != null)
        {
            using (var b = new SolidBrush(Theme.Dim)) g.DrawString(L.T("Spacing", "Separación"), label, b, 14, spacingY + 7);
            CenterText(g, spacingText, small, limited ? Theme.Amber : Theme.Text, new RectangleF(202, spacingY, 66, 32));
        }
    }

    Choice AddChoice(string id, string name, float x, float y, float width, float height,
        Action<Graphics, RectangleF, bool> draw, Action click)
    {
        var button = new Choice(scale, draw) {
            Name = id, Text = name, AccessibleName = name, TabIndex = Controls.Count,
            Bounds = Rectangle.FromLTRB(Px(x), Px(y), Px(x + width), Px(y + height)),
            BackColor = Canvas
        };
        button.Click += (s, e) => click();
        Controls.Add(button);
        return button;
    }

    void AddSpacingControls()
    {
        auto = AddChoice("spacingAuto", L.T("Automatic spacing", "Separación automática"), 104, spacingY, 56, 32,
            (g, b, hot) => {
                bool on = RequestedSpacing == 0;
                Tile(g, b, hot, on);
                CenterText(g, "Auto", label, on ? Theme.Blue : Theme.Text, b);
            }, () => SetSpacing(0));
        tips.SetToolTip(auto, L.T("Adapt to the available height on each display", "Adaptar al alto útil de cada pantalla"));
        decrease = StepButton("spacingLess", L.T("Decrease spacing", "Reducir separación"), 168, -1);
        increase = StepButton("spacingMore", L.T("Increase spacing", "Aumentar separación"), 268, 1);
    }

    Choice StepButton(string key, string name, int left, int direction)
    {
        return AddChoice(key, name, left, spacingY, 34, 32, (g, b, hot) => {
            bool enabled = direction < 0 ? decrease.Enabled : increase.Enabled;
            Tile(g, b, enabled && hot, false);
            using (var p = new Pen(enabled ? Theme.Text : Rim, 1.6f))
            {
                g.DrawLine(p, 12, 16, 22, 16);
                if (direction > 0) g.DrawLine(p, 17, 11, 17, 21);
            }
        }, () => Step(direction));
    }

    void Step(int direction)
    {
        int step = (ModifierKeys & Keys.Shift) != 0 ? 1 : 4;
        // Changing from an automatic range to one fixed value should never
        // make a larger screen's gap smaller on +, or a smaller one's larger on −.
        int from = RequestedSpacing == 0 ? (direction < 0 ? smallest : largest) : RequestedSpacing;
        SetSpacing(Math.Max(WidgetLayout.MinGap, Math.Min(WidgetLayout.MaxGap, from + direction * step)));
    }

    Rectangle[] TargetAreas
    {
        get { return selected == displays.Length ? displays : new[] { displays[selected] }; }
    }

    // Only the previews change until a layout card is chosen. Zero means Auto,
    // including after relaunch: never save the measured height-dependent value.
    public int RequestedSpacing { get; private set; }

    public void SetSpacing(int value)
    {
        RequestedSpacing = WidgetLayout.Spacing(value);
        if (auto == null) return;
        int[] zoom, gaps;
        WidgetLayout.ArrangeWithSpacing(TargetAreas, sizes, desktopScale, Placement.Right,
            RequestedSpacing, out zoom, out gaps);
        var used = gaps.Where(gap => gap > 0).ToArray();
        smallest = used.Length == 0 ? 0 : used.Min();
        largest = used.Length == 0 ? 0 : used.Max();
        bool automatic = RequestedSpacing == 0;
        limited = !automatic && smallest > 0 && smallest < RequestedSpacing;
        if (used.Length == 0) spacingText = "—";
        else if (limited) spacingText = RequestedSpacing + "→" + smallest + " px";
        else if (automatic && smallest != largest) spacingText = smallest + "–" + largest + " px";
        else spacingText = (automatic ? smallest : RequestedSpacing) + " px";
        string help = limited ? L.T("Requested ", "Has elegido ") + RequestedSpacing +
            L.T(" px. Space available on the tightest display is ", " px. En la pantalla con menos espacio caben ") + smallest + " px." :
            L.T("Hold Shift for 1 px steps", "Mantén Mayús para ajustar de 1 en 1 px");
        decrease.Enabled = used.Length != 0 && (automatic ? largest : RequestedSpacing) > WidgetLayout.MinGap;
        increase.Enabled = used.Length != 0 && (automatic ? largest : RequestedSpacing) < WidgetLayout.MaxGap;
        foreach (var button in new[] { decrease, increase })
        {
            button.AccessibleDescription = spacingText + ". " + help;
            tips.SetToolTip(button, help);
        }
        auto.AccessibleDescription = automatic ? spacingText : "";
        Invalidate(true);
    }

    void SelectDisplay(int index)
    {
        selected = index;
        for (int i = 0; i < screens.Length; i++)
        {
            screens[i].AccessibleDescription = i == index ? L.T("Selected display", "Pantalla seleccionada") : "";
            screens[i].Invalidate();
        }
        SetSpacing(RequestedSpacing);
        foreach (var card in cards) card.Invalidate();
    }

    void Pick(Placement placement)
    {
        Close();
        if (Chosen != null) Chosen(selected, placement);
    }

    static string Caption(Placement placement)
    {
        switch (placement)
        {
            case Placement.Left: return L.T("Left", "Izquierda");
            case Placement.Right: return L.T("Right", "Derecha");
            case Placement.Center: return L.T("Center", "Centro");
            default: return L.T("Spread out", "Repartidos");
        }
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void CenterText(Graphics g, string title, Font font, Color ink, RectangleF box)
    {
        using (var b = new SolidBrush(ink))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(title, font, b, box, sf);
    }

    static void Tile(Graphics g, RectangleF b, bool hot, bool on)
    {
        var fill = on ? Color.FromArgb(31, 59, 88) : hot ? Color.FromArgb(38, 55, 79) : Color.FromArgb(24, 37, 56);
        using (var shape = Rounded(RectangleF.Inflate(b, -1, -1), 8))
        using (var brush = new SolidBrush(fill))
        using (var edge = new Pen(on ? Theme.Blue : hot ? Ink : Color.FromArgb(54, 72, 96), on ? 1.5f : 1))
        {
            g.FillPath(brush, shape);
            g.DrawPath(edge, shape);
        }
    }

    void DrawScreen(Graphics g, RectangleF b, bool hot, int index, string text, bool all)
    {
        bool on = selected == index;
        Tile(g, b, hot, on);
        var color = on ? Theme.Blue : hot ? Theme.Text : Theme.Dim;
        float start = (b.Width - g.MeasureString(text, small).Width - 17) / 2;
        using (var pen = new Pen(color, 1.3f) { LineJoin = LineJoin.Round })
        {
            if (all) g.DrawLines(pen, new[] { new PointF(start + 3, 11), new PointF(start + 3, 9),
                new PointF(start + 15, 9), new PointF(start + 15, 17), new PointF(start + 13, 17) });
            g.DrawRectangle(pen, start, 12, 12, 8);
            g.DrawLine(pen, start + 6, 20, start + 6, 22);
            g.DrawLine(pen, start + 3, 22, start + 9, 22);
        }
        CenterText(g, text, small, color, new RectangleF(18, 0, b.Width - 18, b.Height));
    }

    void DrawCard(Graphics g, RectangleF b, bool hot, Placement position)
    {
        bool on = selected == original && active == position;
        Tile(g, b, hot, on);
        var areas = TargetAreas;
        int[] zoom, gaps;
        Rectangle[] slots = WidgetLayout.ArrangeWithSpacing(areas, sizes, desktopScale, position, RequestedSpacing, out zoom, out gaps);
        if (slots == null) return;

        // Use the real placements and widget colors, including a different zoom
        // per display. Shrink the drawing, not the actual windows, on hover.
        int count = Math.Min(areas.Length, sizes.Length);
        float tile = Math.Min(104, (b.Width - 16) / count);
        for (int d = 0; d < count; d++)
        {
            var area = areas[d];
            float factor = Math.Min((tile - 7) / area.Width, 44f / area.Height);
            float w = area.Width * factor, h = area.Height * factor;
            float cx = b.Width / 2 + (d - (count - 1) / 2f) * tile;
            float x = cx - w / 2, y = 33 - h / 2;
            using (var shape = Rounded(new RectangleF(x - 2, y - 2, w + 4, h + 4), 4))
            using (var panel = new SolidBrush(Color.FromArgb(9, 17, 29)))
            using (var edge = new Pen(on || hot ? Ink : Color.FromArgb(105, 131, 160), 1.2f))
            {
                g.FillPath(panel, shape);
                g.DrawPath(edge, shape);
                g.DrawLine(edge, cx, y + h + 2, cx, y + h + 5);
                g.DrawLine(edge, cx - 6, y + h + 5, cx + 6, y + h + 5);
            }
            for (int j = 0; j < slots.Length; j++)
            {
                var cell = slots[j];
                if (!area.Contains(cell)) continue;
                float left = x + (cell.Left - area.X) * factor;
                float top = y + (cell.Top - area.Y) * factor;
                var r = new RectangleF(left + .45f, top + .45f, Math.Max(1, cell.Width * factor - .9f),
                    Math.Max(1, cell.Height * factor - .9f));
                using (var block = Rounded(r, 1.4f))
                using (var color = new SolidBrush(Color.FromArgb(hot || on ? 255 : 220, accents[j])))
                    g.FillPath(color, block);
            }
        }
        CenterText(g, Caption(position), label, on ? Theme.Blue : Theme.Text, new RectangleF(0, 62, b.Width, 23));
        if (on)
        {
            using (var pen = new Pen(Theme.Blue, 1.8f) { LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(b.Width - 18, 12), new PointF(b.Width - 15, 15), new PointF(b.Width - 10, 9) });
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        filtering = true;
        Application.AddMessageFilter(this);
    }

    public bool PreFilterMessage(ref Message message)
    {
        if (message.Msg != 0x201 && message.Msg != 0x204 && message.Msg != 0x207 && message.Msg != 0xa1)
            return false;
        Point p = Cursor.Position;
        if (Bounds.Contains(p)) return false;
        Close();
        // Another press of the same trigger dismisses instead of reopening it.
        return anchor.Contains(p);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (Visible && !Disposing && !IsDisposed) Close();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == Keys.Escape) { Close(); return true; }
        if (key == (Keys.Control | Keys.Z) && Controls.ContainsKey("undo"))
        {
            ((Button)Controls["undo"]).PerformClick();
            return true;
        }
        if (auto != null)
        {
            Keys code = key & Keys.KeyCode;
            if (code == Keys.Add || code == Keys.Oemplus) { if (increase.Enabled) Step(1); return true; }
            if (code == Keys.Subtract || code == Keys.OemMinus) { if (decrease.Enabled) Step(-1); return true; }
        }
        var focus = ActiveControl as Choice;
        if (focus != null && (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down))
        {
            int card = Array.IndexOf(cards, focus);
            int screen = Array.IndexOf(screens, focus);
            if (card >= 0)
            {
                if (key == Keys.Left || key == Keys.Right) cards[Math.Min(cards.Length - 1, card ^ 1)].Focus();
                else if (key == Keys.Up && card < 2 && auto != null) auto.Focus();
                else if (key == Keys.Up && card < 2 && screens.Length > 0) screens[selected].Focus();
                else if (key == Keys.Down && card >= 2 && Controls.ContainsKey("undo")) Controls["undo"].Focus();
                else cards[Math.Min(cards.Length - 1, card ^ 2)].Focus();
            }
            else if (focus == auto || focus == decrease || focus == increase)
            {
                if (key == Keys.Left) { if (decrease.Enabled) Step(-1); }
                else if (key == Keys.Right) { if (increase.Enabled) Step(1); }
                else if (key == Keys.Up && screens.Length != 0) screens[selected].Focus();
                else cards[(int)(active ?? Placement.Right)].Focus();
            }
            else if (screen >= 0 && key == Keys.Down && auto != null) auto.Focus();
            else if (screen >= 0 && (key == Keys.Left || key == Keys.Right))
                screens[(screen + screens.Length + (key == Keys.Right ? 1 : -1)) % screens.Length].Focus();
            else cards[key == Keys.Up ? 2 : 0].Focus();
            return true;
        }
        return base.ProcessCmdKey(ref message, key);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (filtering) { Application.RemoveMessageFilter(this); filtering = false; }
            tips.Dispose();
            heading.Dispose(); label.Dispose(); small.Dispose();
        }
        base.Dispose(disposing);
    }

    // Real buttons expose names, focus and the standard click action to Windows.
    sealed class Choice : Button
    {
        readonly float scale;
        readonly Action<Graphics, RectangleF, bool> draw;
        bool hot;

        public Choice(float dpi, Action<Graphics, RectangleF, bool> paint)
        {
            scale = dpi;
            draw = paint;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale, scale);
            var b = new RectangleF(0, 0, ClientSize.Width / scale, ClientSize.Height / scale);
            draw(g, b, hot);
            if (Focused && ShowFocusCues)
            {
                using (var shape = Rounded(RectangleF.Inflate(b, -3, -3), 6))
                using (var pen = new Pen(Theme.Text, 1) { DashStyle = DashStyle.Dot }) g.DrawPath(pen, shape);
            }
        }
    }
}
