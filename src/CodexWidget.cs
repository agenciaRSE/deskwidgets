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

    public CodexWidget() : base("codex", 300, 330)
    {
        VisibleChanged += (sender, args) => ticks = 0;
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
        if (quota != null && !string.IsNullOrEmpty(quota.plan_type))
            Badge(g, FitText(g, quota.plan_type.ToUpperInvariant(), fSmall, 125), Theme.Green, HeaderRight, 12);
        T(g, L.T("Codex usage", "Consumo de Codex"), fTitle, Theme.Text, x, 32);
        if (quota != null)
        {
            DateTime stamp = s.AsOf.ToLocalTime();
            TR(g, (stamp.Date == DateTime.Today ? "" : stamp.ToString("dd/MM") + " ") + L.Time(stamp), fSmall, Theme.Dim, r, 35);
        }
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
