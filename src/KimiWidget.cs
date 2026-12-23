using System;
using System.Drawing;
using System.Linq;
using System.Threading;

sealed class KimiWidget : Widget
{
    readonly KimiUsage reader = new KimiUsage();
    volatile KimiUsage.Summary data;
    volatile KimiUsage.Limits quota;
    DateTime quotaAsOf;
    volatile bool scanning, fetchingQuota, failed, forceQuota;
    int ticks, quotaTicks;

    enum Mood { Unknown, Calm, Focused, Worried, Alarmed, Asleep }

    static double ActivePercent(KimiUsage.Window window, DateTime nowUtc)
    {
        if (window == null || !window.Valid) return -1;
        if (window.resets_at != DateTime.MaxValue && window.resets_at <= nowUtc) return 0;
        return Math.Max(0, Math.Min(100, window.used_percent));
    }

    static Mood Expression(KimiUsage.Limits limits, DateTime nowUtc)
    {
        if (limits == null) return Mood.Unknown;
        double used = Math.Max(ActivePercent(limits.primary, nowUtc), ActivePercent(limits.secondary, nowUtc));
        return used >= 100 ? Mood.Asleep : used >= 90 ? Mood.Alarmed : used >= 75 ? Mood.Worried :
            used >= 40 ? Mood.Focused : used >= 0 ? Mood.Calm : Mood.Unknown;
    }

    // Pixel moon-cat mascot for Kimi (click to jump and refresh quota + sessions).
    static readonly string[][] Faces =
    {
        new[] { "........", "..#..#..", "........", "...++..." },
        new[] { ".##..##.", ".##..##.", "........", "..++++.." },
        new[] { ".##..##.", "..#..#..", "........", "..++++.." },
        new[] { ".#....#.", "..#..#..", "........", "..+..+.." },
        new[] { ".##..##.", ".#.##.#.", "........", "...++..." },
        new[] { "........", ".##..##.", "........", "...++..." }
    };

    Mood mood;
    int phase;
    readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
    readonly bool motion;
    int frame;
    static readonly RectangleF Cat = new RectangleF(210, 4, 50, 56);
    Rectangle CatClip { get { return Rectangle.Round(new RectangleF(Cat.X * S, Cat.Y * S, Cat.Width * S, Cat.Height * S)); } }

    public KimiWidget() : base("kimi", 300, 330)
    {
        bool on = true;
        Native.SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref on, 0);
        motion = on;
        VisibleChanged += (sender, args) =>
        {
            ticks = quotaTicks = frame = phase = 0;
            SetPace();
            animation.Enabled = Visible && motion;
        };
        animation.Tick += (sender, args) =>
        {
            if (frame > 0) frame = frame == 10 ? 0 : frame + 1;
            else if (mood == Mood.Calm) frame = frame == 0 ? -1 : 0;
            else phase = (phase + 1) % 4;
            SetPace();
            RefreshPanel(CatClip);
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
        ticks = 0;
        quotaTicks = 0;
        forceQuota = true;
        Tick();
    }

    protected override bool DrawPartial(Graphics g, Rectangle clip)
    {
        if (clip != CatClip) return false;
        DrawMascot(g);
        return true;
    }

    void DrawMascot(Graphics g)
    {
        var state = g.Save();
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        int lift = frame > 0 ? (int)Math.Round(7 * Math.Sin(Math.PI * frame / 11)) : 0;
        bool worried = mood == Mood.Worried, alarm = mood == Mood.Alarmed, sleeping = mood == Mood.Asleep;
        bool step = (phase & 1) != 0;
        int shake = alarm && motion && frame == 0 ? (step ? 1 : -1) : 0;
        g.TranslateTransform(214 + shake, 14 - lift);
        g.ScaleTransform(2, 2);
        bool offline = mood == Mood.Unknown;
        using (var body = new SolidBrush(offline ? Theme.Dim : BtnHot ? Color.FromArgb(255, 224, 152) : Accent))
        using (var shade = new SolidBrush(offline ? Theme.Hot : Color.FromArgb(184, 128, 42)))
        using (var visor = new SolidBrush(Color.FromArgb(30, 22, 12)))
        using (var light = new SolidBrush(Color.FromArgb(255, 248, 226)))
        using (var star = new SolidBrush(offline || sleeping ? Theme.Dim : alarm ? Theme.Red :
            worried || scanning || fetchingQuota ? Theme.Amber : Theme.Blue))
        {
            // Pointed ears
            g.FillRectangle(shade, 4, 2, 3, 3);
            g.FillRectangle(shade, 13, 2, 3, 3);
            g.FillRectangle(body, 4, 1, 2, 3);
            g.FillRectangle(body, 14, 1, 2, 3);
            g.FillRectangle(light, 5, 2, 1, 1);
            g.FillRectangle(light, 14, 2, 1, 1);

            // Small moon-star badge above head
            g.FillRectangle(star, 9, 0, 2, 2);

            // Round head & body
            g.FillRectangle(shade, 3, 5, 14, 11);
            g.FillRectangle(body, 3, 4, 14, 11);
            g.FillRectangle(body, 2, 6, 16, 7);
            g.FillRectangle(light, 6, 4, 8, 1);

            // Face visor
            g.FillRectangle(visor, 5, 7, 10, 6);
            var face = Faces[(int)mood];
            for (int row = 0; row < face.Length; row++)
            {
                if (frame < 0 && row < 2) continue;
                for (int col = 0; col < face[row].Length; col++)
                {
                    char px = face[row][col];
                    if (px != '.') g.FillRectangle(px == '#' ? light : alarm ? star : body, 6 + col, 8 + row, 1, 1);
                }
            }

            // Little paws & wagging tail
            g.FillRectangle(body, 6, 15, 8, 4);
            bool walking = motion && (mood == Mood.Focused || worried);
            g.FillRectangle(shade, 6, walking && step ? 18 : 19, 3, 2);
            g.FillRectangle(shade, 11, walking && !step ? 18 : 19, 3, 2);
            int tailY = sleeping ? 17 : step ? 14 : 15;
            g.FillRectangle(body, 15, tailY, 3, 2);
            g.FillRectangle(light, 17, tailY - 1, 2, 1);

            if (worried)
            {
                int drop = 3 + phase;
                using (var sweat = new SolidBrush(Theme.Blue))
                {
                    g.FillRectangle(sweat, 19, drop, 1, 2);
                    g.FillRectangle(sweat, 18, drop + 2, 2, 2);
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
        }
        g.Restore(state);
    }

    protected override void Tick()
    {
        if (ticks++ % 15 == 0 && !scanning)
        {
            scanning = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { data = reader.Scan(); failed = false; }
                catch (Exception) { failed = true; }
                finally { scanning = false; }
            });
        }
        if (quotaTicks++ % 180 == 0 && !fetchingQuota)
        {
            fetchingQuota = true;
            bool force = forceQuota;
            forceQuota = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var q = KimiUsage.FetchQuota(force);
                    if (q != null) { quota = q; quotaAsOf = DateTime.UtcNow; }
                }
                catch { }
                finally { fetchingQuota = false; }
            });
        }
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
        if (mins >= 40000) return L.T("Monthly", "Mensual");
        return mins % 60 == 0 ? mins / 60 + " h" : mins + " min";
    }

    void DrawLimits(Graphics g, KimiUsage.Limits limits, DateTime nowUtc)
    {
        var first = limits == null ? null : limits.primary;
        var second = limits == null ? null : limits.secondary;
        if (second != null && !second.Valid) second = null;
        if (first == null || !first.Valid) { first = second; second = null; }
        if (first == null)
        {
            T(g, fetchingQuota ? L.T("Reading quota…", "Leyendo cuota…") : KimiUsage.NeedsLogin ? L.T("Sign in with: kimi login", "Inicia sesión con: kimi login") :
                L.T("No plan limits available", "Sin datos de límites del plan"),
                fText, Theme.Dim, 16, 86);
            return;
        }
        QuotaBar(g, 65, first, second == null, nowUtc);
        if (second != null) QuotaBar(g, 103, second, false, nowUtc);
    }

    void QuotaBar(Graphics g, float y, KimiUsage.Window window, bool single, DateTime nowUtc)
    {
        const float x = 16, w = 268, right = 284;
        string label = WindowLabel(window.window_minutes);
        double used = ActivePercent(window, nowUtc);
        bool active = used >= 0;
        string detail;
        if (!active) detail = L.T("Awaiting new reading", "Pendiente de lectura");
        else if (window.resets_at == DateTime.MaxValue) detail = L.T("Active window", "Ventana activa");
        else if (window.resets_at <= nowUtc) detail = L.T("Resetting…", "Reiniciando…");
        else
        {
            var reset = window.resets_at.ToLocalTime();
            string day = reset.Date == DateTime.Today ? "" : L.Day(reset) + " ";
            if (!single && (reset.Date - DateTime.Today).TotalDays > 6) day = reset.ToString("dd/MM") + " ";
            if (single && day.Length > 0)
                day = reset.ToString(L.T("ddd, MMM d", "ddd dd/MM"),
                    System.Globalization.CultureInfo.GetCultureInfo(L.T("en-US", "es-ES"))) + " · ";
            detail = L.T("Resets ", "Reinicio ") + day + L.Time(reset);
        }
        Color baseColor = window.window_minutes >= 10080 ? Theme.Blue : Accent;
        Color color = used >= 90 ? Theme.Red : used >= 75 ? Theme.Amber : baseColor;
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
        var limits = quota;
        var nowUtc = DateTime.UtcNow;
        float headerEnd = Header(g, "KIMI");
        string model = s != null ? s.TopModel : "";
        if (!string.IsNullOrEmpty(model))
        {
            float room = 205 - headerEnd - 24;
            if (room >= 20)
            {
                string badge = FitText(g, model, fSmall, room);
                Badge(g, badge, Accent, 205, 11);
            }
        }
        else if (limits != null && quotaAsOf != DateTime.MinValue)
        {
            DateTime stamp = quotaAsOf.ToLocalTime();
            TR(g, L.Time(stamp), fSmall, Theme.Dim, 205, 14);
        }

        T(g, L.T("Kimi usage", "Consumo de Kimi"), fTitle, Theme.Text, x, 32);
        var next = Expression(limits, nowUtc);
        if (next != mood)
        {
            mood = next;
            phase = 0;
            if (frame < 0) frame = 0;
            SetPace();
        }
        Btn = Cat;
        DrawMascot(g);
        DrawLimits(g, limits, nowUtc);
        Line(g, x, 145, 268);
        Eyebrow(g, L.T("TOKENS TODAY · THIS PC", "TOKENS HOY · ESTE PC"), x, 158);
        if (s == null || !s.HasData)
        {
            T(g, failed ? L.T("Read error", "Error de lectura") :
                s == null ? L.T("Reading…", "Leyendo…") : L.T("No local usage", "Sin consumo local"), fTitle, Theme.Text, x, 185);
            T(g, L.T("Local Kimi sessions · last 30 days", "Sesiones locales de Kimi · últimos 30 días"), fSmall, Theme.Dim, x, 214);
            return;
        }
        string total = Tokens(s.Today.total_tokens);
        var totalFont = TW(g, total, fBig) > 112 ? fTitle : fBig;
        TR(g, total, totalFont, Accent, r, 153);
        Stat(g, L.T("Input", "Entrada"), Tokens(s.Today.input_tokens), Theme.Text, x, 183, 92);
        Stat(g, L.T("Cached input", "En caché"), Tokens(s.Today.cached_input_tokens), Theme.Text, 112, 183, 97);
        Stat(g, L.T("Output", "Salida"), Tokens(s.Today.output_tokens), Theme.Text, 213, 183, 71);
        long peak = Math.Max(1L, s.Days.Max());
        for (int i = 0; i < 14; i++)
        {
            float h = Math.Max(2, 34f * s.Days[i] / peak);
            Fill(g, new RectangleF(x + i * 19.5f, 260 - h, 14, h), Math.Min(2, h / 2),
                s.Days[i] == 0 ? Theme.Track : i == 13 ? Accent : Theme.Blue);
        }
        T(g, L.T("Last 14 days", "Últimos 14 días"), fSmall, Theme.Dim, x, 264);
        if (s.Partial || failed) TR(g, L.T("Partial data", "Datos parciales"), fSmall, Theme.Amber, r, 264);
        Stat(g, L.T("7 DAYS", "7 DÍAS"), Tokens(s.Week), Theme.Text, x, 287);
        Stat(g, L.T("30 DAYS", "30 DÍAS"), Tokens(s.Month), Theme.Text, 156, 287);
    }
}
