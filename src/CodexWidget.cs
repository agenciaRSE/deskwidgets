using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

sealed class CodexWidget : Widget
{
    readonly CodexUsage reader = new CodexUsage();
    volatile CodexUsage.Summary data;
    volatile bool scanning, failed;
    int ticks;

    enum Mood { Unknown, Calm, Focused, Worried, Alarmed, Asleep }

    static double ActivePercent(CodexUsage.Window window, long now)
    {
        return window != null && window.Valid && window.resets_at > now
            ? Math.Max(0, Math.Min(100, window.used_percent.Value)) : -1;
    }

    static Mood Expression(CodexUsage.Limits quota, long now)
    {
        if (quota == null) return Mood.Unknown;
        double used = Math.Max(ActivePercent(quota.primary, now), ActivePercent(quota.secondary, now));
        return used >= 100 ? Mood.Asleep : used >= 90 ? Mood.Alarmed : used >= 75 ? Mood.Worried :
            used >= 40 ? Mood.Focused : used >= 0 ? Mood.Calm : Mood.Unknown;
    }

    // One 12 x 6 pixel face per mood. Eyes and mouths stay distinct without motion.
    static readonly string[][] Faces =
    {
        new[] { "............", "............", "..##....##..", "............", ".....++.....", "............" },
        new[] { "............", "..##....##..", "..##....##..", "..##....##..", ".++.+..+.++.", ".....++....." },
        new[] { "............", ".##......##.", "...#....#...", "..##....##..", "............", "....++++...." },
        new[] { "...#....#...", "..#......#..", "............", "..##....##..", ".....++.....", "....+..+...." },
        new[] { "..##....##..", ".#..#..#..#.", ".#..#..#..#.", "..##....##..", ".....++.....", ".....++....." },
        new[] { "............", "............", ".#..#..#..#.", "..##....##..", "............", ".....++....." }
    };

    // The timer sleeps between blinks. Faster frames only repaint the robot.
    Mood mood;
    int phase;
    readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
    readonly bool motion;
    int frame;
    static readonly RectangleF Bot = new RectangleF(210, 4, 50, 56);
    Rectangle BotClip { get { return Rectangle.Round(new RectangleF(Bot.X * S, Bot.Y * S, Bot.Width * S, Bot.Height * S)); } }

    public CodexWidget() : base("codex", 300, 330)
    {
        bool on = true;
        Native.SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref on, 0);
        motion = on;
        VisibleChanged += (sender, args) =>
        {
            ticks = frame = phase = 0;
            SetPace();
            animation.Enabled = Visible && motion;
        };
        animation.Tick += (sender, args) =>
        {
            if (frame > 0) frame = frame == 10 ? 0 : frame + 1;
            else if (mood == Mood.Calm) frame = frame == 0 ? -1 : 0;
            else phase = (phase + 1) % 4;
            SetPace();
            RefreshPanel(BotClip);
        };
        Disposed += (sender, args) => animation.Dispose();
    }

    void SetPace()
    {
        animation.Interval = frame > 0 ? 45 : frame < 0 ? 150 :
            mood == Mood.Alarmed ? 150 : mood == Mood.Worried ? 280 :
            mood == Mood.Focused ? 420 : mood == Mood.Asleep ? 1100 : 4000;
    }

    protected override void OnButton()
    {
        if (motion)
        {
            frame = 1;
            animation.Interval = 45;
        }
        if (!scanning) { ticks = 0; Tick(); }
    }

    protected override bool DrawPartial(Graphics g, Rectangle clip)
    {
        if (clip != BotClip) return false;
        DrawBot(g);
        return true;
    }

    void DrawBot(Graphics g)
    {
        var state = g.Save();
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        int lift = frame > 0 ? (int)Math.Round(7 * Math.Sin(Math.PI * frame / 11)) : 0;
        bool worried = mood == Mood.Worried, alarm = mood == Mood.Alarmed, sleeping = mood == Mood.Asleep;
        bool step = (phase & 1) != 0;
        int shake = alarm && motion && frame == 0 ? (step ? 1 : -1) : 0;
        g.TranslateTransform(213 + shake, 14 - lift);
        g.ScaleTransform(2, 2);
        bool offline = mood == Mood.Unknown;
        using (var shell = new SolidBrush(offline ? Theme.Dim : BtnHot ? Color.FromArgb(179, 255, 227) : Color.FromArgb(112, 240, 197)))
        using (var shade = new SolidBrush(offline ? Theme.Hot : Color.FromArgb(31, 166, 141)))
        using (var visor = new SolidBrush(Color.FromArgb(9, 43, 47)))
        using (var light = new SolidBrush(Color.FromArgb(226, 255, 246)))
        using (var led = new SolidBrush(offline || sleeping ? Theme.Dim : alarm ? Theme.Red :
            worried || scanning ? Theme.Amber : Theme.Blue))
        {
            // Antenna and stepped case.
            g.FillRectangle(shade, 10, 2, 2, 3);
            g.FillRectangle(led, 9, 0, 4, 3);
            g.FillRectangle(light, 10, 0, 1, 1);
            g.FillRectangle(shade, 1, 8, 20, 5);
            g.FillRectangle(shade, 4, 5, 14, 11);
            g.FillRectangle(shell, 4, 4, 14, 11);
            g.FillRectangle(shell, 3, 5, 16, 9);
            g.FillRectangle(light, 5, 4, 7, 1);
            g.FillRectangle(visor, 5, 7, 12, 6);
            g.FillRectangle(visor, 6, 6, 10, 8);
            var face = Faces[(int)mood];
            for (int row = 0; row < face.Length; row++)
            {
                if (frame < 0 && row < 3) continue;
                for (int col = 0; col < face[row].Length; col++)
                {
                    char pixel = face[row][col];
                    if (pixel != '.') g.FillRectangle(pixel == '#' ? light : alarm ? led : shell, 5 + col, 7 + row, 1, 1);
                }
            }
            if (worried)
            {
                int drop = 3 + phase;
                using (var sweat = new SolidBrush(Theme.Blue))
                {
                    g.FillRectangle(sweat, 19, drop, 1, 2);
                    g.FillRectangle(sweat, 18, drop + 2, 3, 2);
                    g.FillRectangle(sweat, 19, drop + 4, 1, 1);
                }
            }
            if (sleeping)
            {
                int z = step ? 0 : 1;
                g.FillRectangle(light, 17, z, 4, 1);
                g.FillRectangle(light, 19, z + 1, 1, 1);
                g.FillRectangle(light, 18, z + 2, 1, 1);
                g.FillRectangle(light, 17, z + 3, 4, 1);
            }
            // Terminal prompt on the chest and articulated hands.
            g.FillRectangle(shell, 6, 16, 10, 4);
            g.FillRectangle(visor, 8, 16, 1, 1);
            g.FillRectangle(visor, 9, 17, 1, 1);
            g.FillRectangle(visor, 8, 18, 1, 1);
            g.FillRectangle(visor, 11, 18, 3, 1);
            bool walking = motion && (mood == Mood.Focused || worried);
            g.FillRectangle(shade, 6, walking && step ? 19 : 20, 3, 2);
            g.FillRectangle(shade, 13, walking && !step ? 19 : 20, 3, 2);
            g.FillRectangle(shell, 2, alarm ? (step ? 13 : 11) : 16, 3, 3);
            int hand = frame > 0 ? 13 + frame % 2 : alarm ? (step ? 11 : 13) : BtnHot ? 14 : 16;
            g.FillRectangle(shell, 18, hand, 3, 3);
        }
        g.Restore(state);
    }


    static string Home()
    {
        string path = Environment.GetEnvironmentVariable("CODEX_HOME");
        return string.IsNullOrWhiteSpace(path) ?
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") : path;
    }

    protected override void Tick()
    {
        if (ticks++ % 15 != 0 || scanning) return;
        scanning = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { data = reader.Scan(Home()); failed = false; }
            catch (Exception) { failed = true; }
            finally { scanning = false; }
        });
    }

    static string Tokens(long n)
    {
        if (n >= 1000000000) return (n / 1e9).ToString("0.##") + " B";
        if (n >= 1000000) return (n / 1e6).ToString("0.##") + " M";
        if (n >= 1000) return (n / 1e3).ToString("0.#") + " k";
        return n.ToString();
    }

    static string WindowLabel(int mins)
    {
        if (mins <= 0) return L.T("Limit", "Límite");
        if (mins == 10080) return L.T("Weekly", "Semanal");
        return mins % 60 == 0 ? mins / 60 + " h" : mins + " min";
    }

    void DrawLimits(Graphics g, CodexUsage.Limits quota)
    {
        // The weekly limit can be the only window and occupy either slot.
        var first = quota == null ? null : quota.primary;
        var second = quota == null ? null : quota.secondary;
        if (second != null && !second.Valid) second = null;
        if (first == null || !first.Valid) { first = second; second = null; }
        if (first == null)
        {
            T(g, L.T("No plan limits available", "Sin datos de límites del plan"), fText, Theme.Dim, 16, 86);
            return;
        }
        QuotaBar(g, 65, first, second == null);
        if (second != null) QuotaBar(g, 103, second, false);
    }

    void QuotaBar(Graphics g, float y, CodexUsage.Window window, bool single)
    {
        const float x = 16, w = 268, right = 284;
        string label = WindowLabel(window.window_minutes);
        double used = ActivePercent(window, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        bool active = used >= 0;
        var reset = DateTimeOffset.FromUnixTimeSeconds(window.resets_at).LocalDateTime;
        string day = reset.Date == DateTime.Today ? "" : L.Day(reset) + " ";
        if (single && day.Length > 0)
            day = reset.ToString(L.T("ddd, MMM d", "ddd dd/MM"),
                System.Globalization.CultureInfo.GetCultureInfo(L.T("en-US", "es-ES"))) + " · ";
        string detail = active ? L.T("Resets ", "Reinicio ") + day + L.Time(reset)
            : L.T("Awaiting new reading", "Pendiente de lectura");
        Color accent = window.window_minutes == 10080 ? Theme.Blue : Theme.Green;
        Color color = used >= 90 ? Theme.Red : used >= 75 ? Theme.Amber : accent;
        T(g, label, fText, Theme.Text, x, y);
        if (active) T(g, L.Pct(used), fText, color, x + TW(g, label, fText) + 8, y);
        if (single && active)
            TR(g, L.Pct(100 - used) + L.T(" left", " disponible"), fText, Theme.Text, right, y);
        if (single) T(g, detail, fSmall, Theme.Dim, x, y + 44);
        else TR(g, detail, fSmall, Theme.Dim, right, y + 1);
        Bar(g, x, y + (single ? 26 : 21), w, single ? 8 : 5, active ? used / 100 : double.NaN, color);
    }

    protected override void Draw(Graphics g)
    {
        const float x = 16, r = 284;
        var s = data;
        var quota = s == null ? null : s.Quota;
        float headerEnd = Header(g, "CHATGPT");
        if (quota != null)
        {
            DateTime stamp = s.AsOf.ToLocalTime();
            string time = (stamp.Date == DateTime.Today ? "" : stamp.ToString("dd/MM") + " ") + L.Time(stamp);
            TR(g, time, fSmall, Theme.Dim, 205, 14);
            if (!string.IsNullOrEmpty(quota.plan_type))
            {
                float room = Math.Min(90, 205 - TW(g, time, fSmall) - headerEnd - 28);
                if (room >= 16)
                {
                    string plan = FitText(g, quota.plan_type.ToUpperInvariant(), fSmall, room);
                    Badge(g, plan, Theme.Green, headerEnd + 21 + TW(g, plan, fSmall), 11);
                }
            }
        }
        T(g, L.T("Codex usage", "Consumo de Codex"), fTitle, Theme.Text, x, 32);
        var next = Expression(quota, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (next != mood)
        {
            mood = next;
            phase = 0;
            if (frame < 0) frame = 0;
            SetPace();
        }
        Btn = Bot;
        DrawBot(g);
        DrawLimits(g, quota);
        Line(g, x, 145, 268);
        Eyebrow(g, L.T("TOKENS TODAY · THIS PC", "TOKENS HOY · ESTE PC"), x, 158);
        if (s == null || !s.HasData)
        {
            T(g, failed ? L.T("Read error", "Error de lectura") :
                s == null ? L.T("Reading…", "Leyendo…") : L.T("No local usage", "Sin consumo local"), fTitle, Theme.Text, x, 185);
            T(g, L.T("Local Codex sessions · last 30 days", "Sesiones locales de Codex · últimos 30 días"), fSmall, Theme.Dim, x, 214);
            return;
        }
        string total = Tokens(s.Today.total_tokens);
        var totalFont = TW(g, total, fBig) > 112 ? fTitle : fBig;
        TR(g, total, totalFont, Theme.Green, r, 153);
        Stat(g, L.T("Input", "Entrada"), Tokens(s.Today.input_tokens), Theme.Text, x, 183, 92);
        Stat(g, L.T("Cached input", "En caché"), Tokens(s.Today.cached_input_tokens), Theme.Text, 112, 183, 97);
        Stat(g, L.T("Output", "Salida"), Tokens(s.Today.output_tokens), Theme.Text, 213, 183, 71);
        long peak = Math.Max(1L, s.Days.Max());
        for (int i = 0; i < 14; i++)
        {
            float h = Math.Max(2, 34f * s.Days[i] / peak);
            Fill(g, new RectangleF(x + i * 19.5f, 260 - h, 14, h), Math.Min(2, h / 2),
                s.Days[i] == 0 ? Theme.Track : i == 13 ? Theme.Green : Theme.Blue);
        }
        T(g, L.T("Last 14 days", "Últimos 14 días"), fSmall, Theme.Dim, x, 264);
        if (s.Partial || failed) TR(g, L.T("Partial data", "Datos parciales"), fSmall, Theme.Amber, r, 264);
        Stat(g, L.T("7 DAYS", "7 DÍAS"), Tokens(s.Week), Theme.Text, x, 287);
        Stat(g, L.T("30 DAYS", "30 DÍAS"), Tokens(s.Month), Theme.Text, 156, 287);
    }
}
