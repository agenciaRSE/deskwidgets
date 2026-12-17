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

    // Idle animation sleeps between blinks. Only the small robot repaints during a jump.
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
            ticks = frame = 0;
            animation.Interval = 4000;
            animation.Enabled = Visible && motion;
        };
        animation.Tick += (sender, args) =>
        {
            if (frame == 0) frame = -1;
            else if (frame < 0 || frame >= 10) frame = 0;
            else frame++;
            animation.Interval = frame == 0 ? 4000 : frame < 0 ? 150 : 45;
            Invalidate(BotClip);
        };
        Disposed += (sender, args) => animation.Dispose();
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
        g.TranslateTransform(213, 14 - lift);
        g.ScaleTransform(2, 2);
        using (var shell = new SolidBrush(BtnHot ? Color.FromArgb(179, 255, 227) : Color.FromArgb(112, 240, 197)))
        using (var shade = new SolidBrush(Color.FromArgb(31, 166, 141)))
        using (var visor = new SolidBrush(Color.FromArgb(9, 43, 47)))
        using (var light = new SolidBrush(Color.FromArgb(226, 255, 246)))
        using (var led = new SolidBrush(scanning ? Theme.Amber : Theme.Blue))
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
            // Eyes, cheeks and a tiny smile.
            int eye = frame < 0 ? 1 : 3;
            g.FillRectangle(light, 7, 11 - eye, 2, eye);
            g.FillRectangle(light, 13, 11 - eye, 2, eye);
            g.FillRectangle(shell, 10, 11, 2, 1);
            g.FillRectangle(shade, 6, 11, 2, 1);
            g.FillRectangle(shade, 14, 11, 2, 1);
            // Terminal prompt on the chest and articulated hands.
            g.FillRectangle(shell, 6, 16, 10, 4);
            g.FillRectangle(visor, 8, 16, 1, 1);
            g.FillRectangle(visor, 9, 17, 1, 1);
            g.FillRectangle(visor, 8, 18, 1, 1);
            g.FillRectangle(visor, 11, 18, 3, 1);
            g.FillRectangle(shade, 6, 20, 3, 2);
            g.FillRectangle(shade, 13, 20, 3, 2);
            g.FillRectangle(shell, 2, 16, 3, 3);
            int hand = frame > 0 ? 13 + frame % 2 : BtnHot ? 14 : 16;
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

    void QuotaBar(Graphics g, float y, CodexUsage.Window window, string label, Color accent)
    {
        const float x = 16, w = 268;
        double used = double.NaN;
        string detail = L.T("No data", "Sin datos");
        if (window != null && window.Valid)
        {
            var reset = DateTimeOffset.FromUnixTimeSeconds(window.resets_at).LocalDateTime;
            if (window.window_minutes > 0)
            {
                int mins = window.window_minutes;
                label = mins == 10080 ? L.T("Weekly", "Semanal") :
                    mins % 60 == 0 ? mins / 60 + " h" : mins + " min";
            }
            if (reset > DateTime.Now)
            {
                used = Math.Max(0, Math.Min(100, window.used_percent.Value));
                detail = L.T("Resets ", "Reinicio ") + (reset.Date == DateTime.Today ? "" : L.Day(reset) + " ") + L.Time(reset);
            }
            else detail = L.T("Awaiting new reading", "Pendiente de lectura");
        }
        Color color = used >= 90 ? Theme.Red : used >= 75 ? Theme.Amber : accent;
        T(g, label, fText, Theme.Text, x, y);
        if (!double.IsNaN(used)) T(g, L.Pct(used), fText, color, x + TW(g, label, fText) + 8, y);
        TR(g, detail, fSmall, Theme.Dim, 284, y + 1);
        Bar(g, x, y + 21, w, 5, used / 100, color);
    }

    protected override void Draw(Graphics g)
    {
        const float x = 16, r = 284;
        var s = data;
        var quota = s == null ? null : s.Quota;
        Eyebrow(g, "CHATGPT", x, 14);
        if (quota != null)
        {
            DateTime stamp = s.AsOf.ToLocalTime();
            string time = (stamp.Date == DateTime.Today ? "" : stamp.ToString("dd/MM") + " ") + L.Time(stamp);
            TR(g, time, fSmall, Theme.Dim, 205, 14);
            if (!string.IsNullOrEmpty(quota.plan_type))
            {
                float room = Math.Min(90, 205 - TW(g, time, fSmall) - 96);
                if (room >= 16)
                {
                    string plan = FitText(g, quota.plan_type.ToUpperInvariant(), fSmall, room);
                    Badge(g, plan, Theme.Green, 88 + TW(g, plan, fSmall), 12);
                }
            }
        }
        T(g, L.T("Codex usage", "Consumo de Codex"), fTitle, Theme.Text, x, 32);
        Btn = Bot;
        DrawBot(g);
        QuotaBar(g, 65, quota == null ? null : quota.primary, "5 h", Theme.Green);
        QuotaBar(g, 103, quota == null ? null : quota.secondary, L.T("Weekly", "Semanal"), Theme.Blue);
        Line(g, x, 145, 268);
        Eyebrow(g, L.T("TOKENS TODAY · THIS PC", "TOKENS HOY · ESTE PC"), x, 158);
        if (s == null || !s.HasData)
        {
            T(g, failed ? L.T("Read error", "Error de lectura") :
                s == null ? L.T("Reading…", "Leyendo…") : L.T("No local usage", "Sin consumo local"), fTitle, Theme.Text, x, 185);
            T(g, L.T("Local Codex sessions · last 30 days", "Sesiones locales de Codex · últimos 30 días"), fSmall, Theme.Dim, x, 214);
            return;
        }
        TR(g, Tokens(s.Today.total_tokens), fBig, Theme.Green, r, 151);
        Stat(g, L.T("Input", "Entrada"), Tokens(s.Today.input_tokens), Theme.Text, x, 183);
        Stat(g, L.T("Cached input", "En caché"), Tokens(s.Today.cached_input_tokens), Theme.Dim, 112, 183);
        Stat(g, L.T("Output", "Salida"), Tokens(s.Today.output_tokens), Theme.Text, 213, 183);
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
