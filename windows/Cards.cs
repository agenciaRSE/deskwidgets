using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed record Card(string Template, string Data);

internal static class Cards
{
    internal static bool Known(string id) => id is "TodayMail" or "TodaySessions" or "TodayNews";

    // Data goes in the bindings payload, never into the template or a command.
    // Avoid Markdown links/images in user-entered labels and RSS titles.
    static string Plain(string value, int limit)
    {
        var line = Regex.Replace(value, @"[\p{C}\s]+", " ").Trim();
        line = line.Replace('[', '［').Replace(']', '］').Replace('*', '∗').Replace((char)96, '’');
        if (line.Length <= limit) return line;
        int end = char.IsHighSurrogate(line[limit - 1]) ? limit - 1 : limit;
        return line[..end] + "…";
    }

    internal static Card Build(string id, string size, Summary? data)
    {
        if (!Known(id)) throw new ArgumentException("Unknown widget", nameof(id));
        bool es = data?.Spanish ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "es" or "ca" or "eu" or "gl";
        string T(string en, string sp) => es ? sp : en;
        bool large = string.Equals(size, "Large", StringComparison.OrdinalIgnoreCase);
        var items = new List<object>();
        var values = new Dictionary<string, string>();

        string Bind(string value)
        {
            string key = "line" + values.Count;
            values[key] = value;
            return "$" + "{" + key + "}";
        }

        object Line(string value, bool bold = false, string color = "Default", int maxLines = 1, bool subtle = false)
            => new { type = "TextBlock", text = Bind(value), size = bold ? "Medium" : "Small",
                color, weight = bold ? "Bolder" : "Default", isSubtle = subtle, spacing = "Small", wrap = true, maxLines };

        object Row(string label, string value, string color) => new
        {
            type = "ColumnSet", spacing = "Small",
            columns = new object[] {
                new { type = "Column", width = "stretch", items = new[] { Line(label, true) } },
                new { type = "Column", width = "auto", items = new[] { Line(value, true, color) } }
            }
        };

        if (data == null)
        {
            items.Add(Line(T("Open Today to connect this PC.", "Abre Hoy para conectar este equipo."), true, "Default", 2));
        }
        else if (id == "TodayMail")
        {
            if (data.Mail.Length == 0) items.Add(Line(T("Add an inbox in Today → Preferences.", "Añade una cuenta en Hoy → Preferencias."), false, "Default", 2));
            else
            {
                bool complete = data.Mail.All(m => int.TryParse(m.Count, out _));
                string total = complete ? data.Mail.Sum(m => (long)int.Parse(m.Count)) + " " : "";
                items.Add(Line(total + (complete ? T("unread", "sin leer") : T("Unread", "Sin leer")), true, "Accent"));
                foreach (var box in data.Mail.Take(4))
                    items.Add(Row(Plain(box.Name.Contains('@') ? T("Inbox", "Buzón") : box.Name, 26),
                        box.Count, box.Count == "—" ? "Warning" : "Accent"));
                if (data.Mail.Any(m => m.Count == "—"))
                    items.Add(Line(T("—  No current reading", "—  Sin lectura actual"), subtle: true));
                if (large) items.Add(Line(T("Manage your inboxes in Today under Preferences → My accounts.",
                    "Gestiona tus buzones en Hoy, en Preferencias → Mis cuentas."), maxLines: 3, subtle: true));
            }
        }
        else if (id == "TodaySessions")
        {
            if (!data.WorkReady) items.Add(Line(T("Reading sessions…", "Consultando sesiones…")));
            else
            {
                int waiting = data.Agents.Sum(a => a.Waiting);
                int active = data.Agents.Sum(a => a.Active);
                items.Add(Line(waiting > 0 ? waiting + T(" waiting", " en espera") : active + T(" running", " en curso"),
                    true, waiting > 0 ? "Warning" : "Good"));
                foreach (var a in data.Agents.Take(2))
                {
                    items.Add(Row(a.Name, a.Active + T(" active", " en curso"), "Accent"));
                    if (large)
                    {
                        items.Add(Line(a.Waiting + T(" waiting", " en espera"), color: a.Waiting > 0 ? "Warning" : "Default"));
                        items.Add(Line(a.Done + T(" done", " terminadas"), subtle: true));
                    }
                    else items.Add(Line(a.Waiting + T(" waiting   ·   ", " en espera   ·   ") + a.Done + T(" done", " terminadas"), subtle: true));
                }
            }
        }
        else
        {
            if (!data.Enabled) items.Add(Line(T("News paused", "Noticias en pausa")));
            else if (data.Headlines.Length == 0)
                items.Add(Line(T("No recent headlines. Check your interests in Today.", "Sin titulares recientes. Revisa tus temas en Hoy."), false, "Default", 3));
            else foreach (var story in data.Headlines.Take(large ? 4 : 2))
            {
                items.Add(Line(Plain(story.Topic, 14) + "  ·  " + Plain(story.Source, 22) + "  ·  " + story.Age, false, "Accent"));
                items.Add(Line(Plain(story.Title, 95), true, "Default", 2));
            }
        }

        if (data is { Timestamp: > 0 })
        {
            string time = DateTimeOffset.FromUnixTimeSeconds(data.Timestamp).ToLocalTime().ToString("HH:mm");
            items.Add(Line(T("Snapshot at ", "Resumen de las ") + time, subtle: true));
        }

        // Only offer the content and the Execute action in a signed-in context.
        items.Add(new { type = "ActionSet", actions = new[] { new { type = "Action.Execute",
            title = T("Open Today", "Abrir Hoy"), verb = "open-today" } } });
        var body = new object[] {
            new Dictionary<string, object> { ["type"] = "Container", ["$when"] = "$" + "{$host.isUserContextAuthenticated}", ["items"] = items },
            new Dictionary<string, object> { ["type"] = "Container", ["$when"] = "$" + "{!$host.isUserContextAuthenticated}",
                ["items"] = new[] { Line(T("Unlock to view Today.", "Desbloquea para ver Hoy."), false, "Default", 2) } }
        };
        return new Card(JsonSerializer.Serialize(new { type = "AdaptiveCard", version = "1.5", body }), JsonSerializer.Serialize(values));
    }
}
