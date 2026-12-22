using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using C = TodaySurface;

sealed partial class TodayPanel
{
    static Color Accent(Topic kind)
    {
        switch (kind)
        {
            case Topic.AI: return C.Purple;
            case Topic.SEO: return C.Green;
            case Topic.GEO: return C.Pink;
            case Topic.Web: return C.Blue;
            case Topic.Tools: return C.Gold;
            default: return C.Orange;
        }
    }

    static void Card(C c, Rectangle r, string icon, string label, Color accent, int reserve)
    {
        c.Box(r.X, r.Y, r.Width, r.Height, C.Card, 13, true);
        c.Icon(icon, r.Left + 18, r.Top + 17, 20, accent);
        c.Text(label, r.Left + 48, r.Top + 2, r.Width - 56 - reserve, 49, 18, C.White, true);
    }

    void Empty(C c, Rectangle r, string text)
    {
        c.Text(text, r.Left + 20, r.Top + Math.Max(0, (r.Height - 44) / 2), r.Width - 40, 44, 14, C.Muted, false, 1, true);
    }

    int Pager(C c, Rectangle r, string id, int count, int offset, int perPage, Action<int> set, out Action<int> scroll)
    {
        perPage = Math.Max(1, perPage);
        offset = Math.Max(0, Math.Min(offset, Math.Max(0, count - 1))) / perPage * perPage;
        int max = Math.Max(0, count - 1) / perPage * perPage;
        int y = r.Bottom - 42, right = r.Right - 12;
        if (count == 0) { scroll = null; return 0; }
        c.Rule(r.Left + 16, y, r.Width - 32);
        string label = (offset + 1) + "–" + Math.Min(count, offset + perPage) + L.T(" of ", " de ") + count;
        c.Text(label, r.X + 18, y, r.Width - 118, 40, 12, C.Muted);
        scroll = delta =>
        {
            int move = Math.Max(0, Math.Min(max, offset + perPage * delta));
            if (move == offset) return;
            set(move);
            Redraw();
        };
        var step = scroll;
        for (int i = 0; i < 2; i++)
        {
            bool next = i == 1, enabled = next ? offset < max : offset > 0;
            int x = right - 70 + 37 * i;
            c.Icon(next ? "next" : "previous", x + 7, y + 11, 18, enabled ? C.White : Color.FromArgb(86, 102, 123));
            if (enabled)
                Hit(id + (next ? "-next" : "-prev"), next ? L.T("Next page", "Página siguiente") :
                    L.T("Previous page", "Página anterior"), x, y + 4, 33, 32, () => step(next ? 1 : -1));
        }
        return offset;
    }

    void DrawMail(C c, Rectangle r)
    {
        if (mailIndex >= 0 && mailIndex < data.Mail.Length && data.Mail[mailIndex].Messages.Length > 0)
        {
            DrawMessages(c, r, data.Mail[mailIndex]);
            return;
        }
        mailIndex = -1;
        Card(c, r, "mail", L.T("Mail", "Correo"), C.Blue, 112);
        string label = L.T("Unread", "Sin leer");
        c.Text(label, r.Right - 128, r.Top + 2, 109, 49, 12, C.Muted, false, 2);
        if (data.CanClean) DrawCleanup(c, r.Right - 19 - (int)c.Width(label, 12, false) - 14, r.Top + 9);
        if (data.Mail.Length == 0)
        {
            Empty(c, Rectangle.FromLTRB(r.Left, r.Top + 42, r.Right, r.Bottom - 32), data.InvalidAccounts ?
                L.T("Check the local accounts file.", "Revisa el archivo local de cuentas.") :
                L.T("No inboxes configured on this PC.", "No hay cuentas en este equipo."));
            c.Text(L.T("Set up mail", "Configurar correo"), r.Left + 4, r.Bottom - 44, r.Width - 8, 36, 13, C.Blue, true, 1);
            Hit("help", L.T("Set up mail", "Configurar correo"), r.Left + 12, r.Bottom - 44, r.Width - 24, 36, () => Configure(Page.Accounts));
            return;
        }
        int perPage = data.Mail.Length;
        bool paged = 50 + perPage * 54 > r.Height;
        if (paged) perPage = Math.Max(1, (r.Height - 94) / 54);
        mailOffset = paged ? Pager(c, r, "mail", data.Mail.Length, mailOffset, perPage, n => mailOffset = n, out wheelMail) : 0;
        int step = Math.Min(79, (r.Height - (paged ? 92 : 59)) / perPage);
        for (int i = 0; i < perPage && i + mailOffset < data.Mail.Length; i++)
        {
            int index = i + mailOffset;
            var box = data.Mail[index];
            bool gmail = box.Account.Type == "gmail";
            var tint = gmail ? C.Pink : C.Blue;
            int top = r.Y + 50 + i * step, cy = top + step / 2;
            if (i > 0) c.Rule(r.Left + 18, top, r.Width - 36);
            c.Box(r.Left + 18, cy - 17, 34, 34, Color.FromArgb(28, tint), 10);
            c.Text(box.Account.Name.Substring(0, 1).ToUpperInvariant(), r.Left + 18, cy - 18, 34, 35, 17, tint, true, 1);
            string sub = gmail ? "Gmail" : "IMAP";
            switch (box.State)
            {
                case MailState.Ready:
                    sub += "  ·  " + L.Time(box.Checked.ToLocalTime());
                    break;
                case MailState.OpenInbox: sub = L.T("Open Gmail inbox", "Abrir Recibidos en Gmail"); break;
                case MailState.Unavailable: sub = L.T("Could not check mail", "No se pudo consultar"); break;
                case MailState.MissingConnector: sub = L.T("Missing connector", "Falta el conector"); break;
                default: sub = L.T("Checking…", "Consultando…"); break;
            }
            bool preview = box.Messages.Length > 0;
            if (preview) sub = box.Messages[0].from + "  ·  " + box.Messages[0].subject;
            int x = r.Left + 63;
            int numberWidth = Math.Max(46, (int)c.Width(box.Count, 21, true) + 10);
            int available = r.Right - 50 - numberWidth - x;
            c.Text(box.Account.Name, x, cy - 21, available, 22, 15, C.White, true);
            c.Text(sub, x, cy + 1, available, 20, 12, box.State == MailState.Unavailable ? C.Gold : C.Muted);
            c.Text(box.Count, r.Right - numberWidth - 44, cy - 17, numberWidth, 34, 21, box.Unread > 0 ? C.White : C.Muted, true, 2);
            c.Icon("external", r.Right - 33, cy - 8, 16, C.Muted);
            string open = L.T("Open ", "Abrir ") + box.Account.Name;
            string detail = box.Account.Name + " · " + box.Count + " " + label + " · " + sub;
            if (preview)
            {
                Hit("mail-" + index, detail, r.X + 9, top + 1, r.Width - 54, step - 2,
                    () => { mailIndex = index; mailOffset = 0; Redraw(); });
                Hit("go-" + index, open, r.Right - 42, top + 1, 34, step - 2, () => OpenLink(box.Account.OpenUrl));
            }
            else
            {
                string hint = gmail ? L.T("Count from the Gmail inbox tab", "Contador de la pestaña Recibidos de Gmail") : sub;
                Hit("mail-" + index, open + " · " + box.Count + " " + label + "\n" + hint, r.X + 9, top + 1,
                    r.Width - 18, step - 2, () => OpenLink(box.Account.OpenUrl));
            }
        }
    }

    void DrawCleanup(C c, int right, int y)
    {
        bool active = DateTime.UtcNow < data.CleanedUntil;
        string text = data.Cleaning ? L.T("Starting…", "Lanzando…") : active ? L.T("Running", "En marcha") : L.T("Clean up", "Limpiar");
        var ink = active ? C.Green : data.Cleaning ? C.Muted : C.Blue;
        int width = (int)c.Width(text, 12, true) + 36, x = right - width;
        c.Box(x, y + 4, width, 28, Color.FromArgb(26, ink), 9);
        c.Icon(active ? "check" : "clean", x + 9, y + 11, 14, ink);
        c.Text(text, x + 27, y + 3, width - 27, 30, 12, ink, true);
        if (!active && !data.Cleaning)
            Hit("clean", L.T("Clean up the Gmail inbox now", "Limpiar ahora la bandeja de Gmail"), x - 1, y, width + 2, 36, data.CleanInbox);
    }

    static void MailHelp()
    {
        try { Process.Start("https://github.com/agenciaRSE/deskwidgets/blob/main/docs/today.md"); } catch { }
    }

    void DrawMessages(C c, Rectangle r, MailSnapshot box)
    {
        Card(c, r, "previous", box.Account.Name, C.Blue, 48);
        Hit("back-mail", L.T("All inboxes", "Todas las cuentas"), r.Left + 9, r.Top + 7, r.Width - 66, 38,
            () => { mailIndex = -1; mailOffset = 0; Redraw(); });
        c.Icon("external", r.Right - 36, r.Top + 17, 18, C.Muted);
        Hit("open-mail", L.T("Open inbox", "Abrir bandeja"), r.Right - 46, r.Top + 7, 37, 38, () => OpenLink(box.Account.OpenUrl));
        int per = Math.Max(1, (r.Height - 94) / 48);
        mailOffset = Pager(c, r, "messages", box.Messages.Length, mailOffset, per, n => mailOffset = n, out wheelMail);
        for (int i = 0; i < per && i + mailOffset < box.Messages.Length; i++)
        {
            var row = box.Messages[mailOffset + i];
            int y = r.Top + 50 + i * 48;
            c.Text(row.from, r.Left + 18, y, r.Width - 103, 20, 13, C.White, true);
            c.Text(TodayText.Ago(row.Time), r.Right - 88, y, 70, 20, 12, C.Muted, false, 2);
            c.Text(row.subject, r.Left + 18, y + 20, r.Width - 36, 20, 13, C.Muted);
            Hit("msg-" + row.uid, row.from + "\n" + row.subject + "\n" + L.T("Open inbox", "Abrir bandeja"),
                r.Left + 8, y, r.Width - 16, 44, () => OpenLink(box.Account.OpenUrl));
        }
    }

    void DrawActivity(C c, Rectangle r)
    {
        Card(c, r, "activity", L.T("Sessions", "Sesiones"), C.Green, 119);
        var active = data.Work.Where(x => x.State == WorkState.Running || x.State == WorkState.Waiting).ToArray();
        var rows = activeOnly ? active : data.Work;
        string badge = active.Length + L.T(" active", active.Length == 1 ? " activa" : " activas");
        int badgeWidth = Math.Max(78, (int)c.Width(badge, 12, true) + 26);
        int start = r.Right - badgeWidth - 15;
        if (activeOnly) c.Box(start, r.Top + 13, badgeWidth, 28, Color.FromArgb(26, C.Green), 9);
        c.Dot(start + 11, r.Top + 27, 3.2f, active.Length > 0 ? C.Green : C.Muted);
        c.Text(badge, start + 21, r.Top + 12, badgeWidth - 20, 30, 12, C.Green, true);
        Hit("active", activeOnly ? L.T("All sessions", "Ver todas las sesiones") :
            L.T("Only active sessions", "Solo sesiones activas"), start - 1, r.Top + 8, badgeWidth + 4, 36,
            () => { activeOnly = !activeOnly; workOffset = 0; Redraw(); });

        if (rows.Length == 0)
        {
            Empty(c, Rectangle.FromLTRB(r.Left, r.Y + 50, r.Right, r.Bottom), !data.WorkReady ? L.T("Looking for sessions…", "Buscando sesiones…") :
                activeOnly ? L.T("No active sessions.", "No hay sesiones en curso.") :
                L.T("No recent Codex or Claude sessions.", "Sin sesiones recientes de Codex o Claude."));
            return;
        }
        int per = Math.Max(1, (r.Height - 96) / 54);
        int step = Math.Min(69, (r.Height - 96) / per);
        workOffset = Pager(c, r, "work", rows.Length, workOffset, per, n => workOffset = n, out wheelWork);
        for (int i = 0; i < per && i + workOffset < rows.Length; i++)
        {
            var row = rows[i + workOffset];
            int y = r.Top + 50 + i * step, cy = y + step / 2;
            var ink = row.Agent == "Claude" ? C.Orange : C.Green;
            if (i > 0) c.Rule(r.X + 18, y, r.Width - 36);
            c.Box(r.X + 18, cy - 15, 30, 30, Color.FromArgb(25, ink), 9);
            c.Icon(row.Agent, r.X + 25, cy - 8, 16, ink);
            var state = row.State == WorkState.Waiting ? C.Gold : row.State == WorkState.Running ? C.Green :
                row.State == WorkState.Stopped ? C.Orange : C.Muted;
            c.Text(row.Title, r.X + 60, cy - 21, r.Width - 80, 23, 14, C.White, true);
            c.Text(row.Agent + "  ·  " + TodayText.Ago(row.Updated), r.X + 60, cy, r.Width - 182, 21, 12, C.Muted);
            int sw = (int)c.Width(row.Label, 12, false);
            c.Dot(r.Right - 27 - sw, cy + 11, 2.7f, state);
            c.Text(row.Label, r.Right - 112, cy, 94, 21, 12, state, false, 2);
            string hint = row.Agent == "Codex" ? L.T("Open thread", "Abrir conversación") : L.T("Copy session ID", "Copiar ID de sesión");
            Hit("work-" + row.Id, row.Agent + " · " + row.Title + "\n" + row.Label + " · " + hint, r.X + 8, y + 1, r.Width - 16, step - 2,
                () =>
                {
                    if (row.Agent == "Codex") { OpenLink("codex://threads/" + row.Id); return; }
                    try { Clipboard.SetText(row.Id); Flash(L.T("Session ID copied", "ID de sesión copiado")); }
                    catch { Flash(L.T("Clipboard unavailable", "Portapapeles no disponible")); }
                });
        }
    }

    int TopicTabs(C c, Rectangle r)
    {
        int line = r.Top + 52;
        int fontSize = r.Width < 490 ? 12 : 13;
        var tabs = data.Choices.Tabs().ToArray();
        bool wrap = tabs.Length > 4 && (r.Width < 440 || tabs.Sum(t => c.Width(TodayText.Label(t), fontSize, true) + 10) > r.Width - 22);
        for (int j = 0; j < (wrap ? 2 : 1); j++)
        {
            var group = !wrap ? tabs : j == 0 ? tabs.Take(4).ToArray() : tabs.Skip(4).ToArray();
            int gap = (r.Width - 22 - group.Sum(t => (int)c.Width(TodayText.Label(t), fontSize, true))) / group.Length;
            int x = r.Left + 11;
            foreach (var t in group)
            {
                string name = TodayText.Label(t);
                int w = (int)c.Width(name, fontSize, true) + gap;
                bool selected = topic == t;
                var color = t == Topic.All ? C.Blue : Accent(t);
                if (selected) c.Box(x + 1, line + 1, w - 2, 29, Color.FromArgb(34, color), 8);
                c.Text(name, x, line, w, 30, fontSize, selected ? color : C.Muted, true, 1);
                string hint = t == Topic.GEO ? L.T("Generative engine optimization", "Visibilidad en buscadores de IA") :
                    t == Topic.Web ? L.T("Web development", "Desarrollo web") : name;
                Hit("tab-" + t, hint, x, line, w, 31, () => Choose(t));
                x += w;
            }
            line += 33;
        }
        return line + 7;
    }

    void DrawNews(C c, Rectangle r)
    {
        Card(c, r, "news", L.T("News", "Actualidad"), C.Purple, 120);
        bool saved = topic == Topic.Saved;
        Color ink = saved ? C.Gold : C.Muted;
        string label = TodayText.Label(Topic.Saved) + (data.Saved.Count == 0 ? "" : " " + data.Saved.Count);
        int start = r.Right - 43 - (int)c.Width(label, 12, true);
        c.Icon("save", start, r.Top + 18, 17, ink, saved);
        c.Text(label, start + 22, r.Top + 10, r.Right - start - 26, 33, 12, ink, true);
        Hit("saved", label + " · Ctrl+S", start - 8, r.Y + 9, r.Right - start, 35, () => Choose(saved ? Topic.All : Topic.Saved));
        int top = TopicTabs(c, r);
        c.Rule(r.X + 18, top, r.Width - 36);
        var stories = saved ? data.Saved.ToArray() : NewsReader.Select(data.News.Items, topic).ToArray();
        if (stories.Length == 0)
        {
            string empty = saved ? L.T("Use the bookmark beside a headline to save it here.", "Pulsa el marcador de una noticia para guardarla aquí.") :
                data.InvalidInterests ? L.T("Check interests.json on this PC.", "Revisa interests.json en este equipo.") :
                data.Choices.Feeds().Length == 0 ? L.T("Choose interests in Preferences.", "Elige temas en Preferencias.") :
                !data.Headlines ? L.T("Enable news in Preferences.", "Activa las noticias en Preferencias.") :
                data.LoadingNews ? L.T("Checking news sources…", "Consultando fuentes…") :
                data.News.Items.Length == 0 ? L.T("No connection. Try again with F5.", "Sin conexión. Pulsa F5 para volver a intentarlo.") :
                    L.T("No recent headlines on this topic.", "No hay noticias recientes sobre este tema.");
            Empty(c, Rectangle.FromLTRB(r.Left, top, r.Right, r.Bottom - 30), empty);
            if (!saved && !data.InvalidInterests && data.Choices.Feeds().Length == 0)
                SettingsButton(c, "pick-topics", L.T("Choose interests", "Elegir temas"), r.Left + 16,
                    r.Bottom - 50, r.Width - 32, () => Configure(Page.Interests));
            return;
        }

        int space = r.Bottom - 42 - top;
        int per = Math.Max(1, space / 77);
        int step = Math.Min(96, space / per);
        newsOffset = Pager(c, r, "news", stories.Length, newsOffset, per, n => newsOffset = n, out wheelNews);
        int titleSize = r.Width < 430 ? 14 : 15;
        for (int i = 0; i < per && i + newsOffset < stories.Length; i++)
        {
            var story = stories[i + newsOffset];
            int y = top + i * step;
            if (i > 0) c.Rule(r.X + 18, y, r.Width - 36);
            int x = r.X + 18;
            int groupHeight = c.Width(story.Title, titleSize, true) < r.Width - 72 ? 46 : 62;
            int meta = y + Math.Max(4, (step - groupHeight) / 2);
            var accent = Accent(story.Topic);
            string category = TodayText.Label(story.Topic);
            int tag = (int)c.Width(category, 12, true) + 1;
            c.Text(category, x, meta, tag, 18, 12, accent, true);
            c.Dot(x + tag + 8, meta + 10, 1.5f, C.Muted);
            string time = TodayText.Ago(story.Published);
            int timeWidth = (int)c.Width(time, 12, false) + 4;
            int catalog = x + tag + 17;
            c.Text(story.Source, catalog, meta, r.Right - 59 - catalog - timeWidth, 18, 12, C.Muted);
            c.Text(time, r.Right - 53 - timeWidth, meta, timeWidth, 18, 12, C.Muted, false, 2);
            c.Text(story.Title, x, meta + 21, r.Width - 71, step - (meta - y) - 24, titleSize, C.White, true, 0, true);
            bool marked = data.Saved.Any(s => s.Url == story.Url);
            c.Icon("save", r.Right - 35, y + (step - 18) / 2, 18, marked ? C.Gold : C.Muted, marked);
            Hit("read-" + story.Url, story.Title + "\n" + story.Source + "  ·  " + story.Published.ToLocalTime().ToString("g"),
                r.Left + 8, y + 1, r.Width - 55, step - 2, () => OpenLink(story.Url));
            string action = marked ? L.T("Remove bookmark", "Quitar de guardados") : L.T("Save", "Guardar");
            Hit("save-" + story.Url, action + " · " + story.Title, r.Right - 45, y + (step - 40) / 2, 37, 40,
                () =>
                {
                    if (!data.Bookmark(story))
                        Flash(data.Saved.Count >= 100 ? L.T("100 saved items. Remove one first.", "Ya hay 100 guardados. Quita uno primero.") :
                            L.T("Could not save this change.", "No se pudo guardar el cambio."));
                });
        }
    }

    void ReturnButton(C c, Rectangle r)
    {
        c.Icon("previous", r.Right - 88, r.Top + 19, 16, C.Blue);
        string label = L.T("Back", "Volver");
        c.Text(label, r.Right - 69, r.Top + 8, 60, 36, 13, C.Blue, true);
        Hit("back", label, r.Right - 94, r.Top + 8, 84, 36, GoBack);
    }

    void Preferences(C c, Rectangle r)
    {
        Card(c, r, "settings", L.T("Preferences", "Preferencias"), C.Blue, 90);
        ReturnButton(c, r);
        bool compact = r.Height < 400 || (r.Width < 438 && r.Height < 590);
        int rowHeight = Math.Min(84, (r.Height - 112) / 4);
        string[] labels = { L.T("Mail notifications", "Avisos de correo"), L.T("Session notifications", "Avisos de sesiones"),
            L.T("Refresh news", "Actualizar noticias"), L.T("Keep open", "Mantener abierto") };
        string[] details = {
            L.T("Show increases in the unread count. No subjects in notifications.", "Avisa si aumentan los mensajes sin leer. Oculta los asuntos."),
            L.T("Show the agent and session name when a turn ends or needs you.", "Muestra el agente y la sesión al terminar o pedirte ayuda."),
            L.T("Check public feeds every 30 minutes while open.", "Consulta las fuentes cada 30 minutos con el panel abierto."),
            L.T("Stay on top when another window has focus.", "Sigue visible al pasar a otra ventana.")
        };
        bool[] on = { data.MailAlerts, data.SessionAlerts, data.Headlines, pinned };
        string[] keys = { "mail", "sessions", "news", "keep" };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i, y = r.Y + 53 + i * rowHeight;
            c.Rule(r.Left + 18, y, r.Width - 36);
            c.Text(labels[i], r.X + 18, y + (compact ? 0 : rowHeight / 2 - 25), r.Width - 99, compact ? rowHeight : 25, 14, C.White, true);
            if (!compact) c.Text(details[i], r.X + 18, y + rowHeight / 2 + 1, r.Width - 95, 38, 12, C.Muted, false, 0, true);
            int cx = r.Right - 59, cy = y + rowHeight / 2;
            c.Box(cx, cy - 11, 40, 22, on[i] ? C.Green : C.Edge, 11);
            c.Dot(cx + (on[i] ? 29 : 11), cy, 8, on[i] ? C.Canvas : C.Muted);
            Hit("switch-" + keys[i], labels[i] + " · " + (on[i] ? L.T("On", "Activado") : L.T("Off", "Desactivado")) + "\n" + details[i],
                r.X + 10, y + 1, r.Width - 20, rowHeight - 2, () =>
                {
                    if (index == 3) pinned = !pinned;
                    data.Change(keys[index], !on[index]);
                });
        }
        int end = r.Top + 54 + rowHeight * 4;
        if (r.Bottom - end >= 156)
        {
            c.Text(L.T("Mail privacy", "Privacidad del correo"), r.Left + 18, end + 12, r.Width - 36, 22, 14, C.White, true);
            c.Text(L.T("Gmail shows the open inbox tab count. IMAP checks unread headers. Neither source marks mail as read.",
                "Gmail muestra el contador de la pestaña Recibidos. IMAP consulta cabeceras sin marcar los mensajes como leídos."),
                r.Left + 18, end + 40, r.Width - 36, 61, 13, C.Muted, false, 0, true);
        }
        int w = (r.Width - 42) / 2;
        SettingsButton(c, "accounts", L.T("My accounts", "Mis cuentas"), r.Left + 16, r.Bottom - 50, w, () => Configure(Page.Accounts));
        SettingsButton(c, "interests", L.T("Interests", "Mis temas"), r.Right - w - 16, r.Bottom - 50, w, () => Configure(Page.Interests));
    }

    void DrawSources(C c, Rectangle r)
    {
        Card(c, r, "news", L.T("Sources", "Fuentes"), C.Purple, 90);
        ReturnButton(c, r);
        var list = data.Choices.Feeds();
        if (list.Length == 0) Empty(c, r, L.T("Choose interests in Preferences.", "Elige temas en Preferencias."));
        int perPage = Math.Max(1, (r.Height - 98) / 49);
        sourceOffset = Pager(c, r, "source", list.Length, sourceOffset, perPage, n => sourceOffset = n, out wheelSources);
        for (int i = 0; i < perPage && i + sourceOffset < list.Length; i++)
        {
            int index = i + sourceOffset, y = r.Y + 53 + 49 * i;
            var feed = list[index];
            var batch = index < data.News.Batches.Length ? data.News.Batches[index] : null;
            bool live = batch != null && batch.Online;
            string status = live ? L.T("Updated", "Al día") :
                batch != null && batch.Items.Length > 0 ? L.T("Cached", "Copia local") :
                data.LoadingNews ? L.T("Checking…", "Consultando…") : L.T("Unavailable", "Sin datos");
            string stamp = batch != null && batch.Checked > DateTime.MinValue ? "  ·  " + TodayText.Ago(batch.Checked) : "";
            c.Rule(r.X + 17, y, r.Width - 34);
            c.Dot(r.X + 22, y + 24, 3.5f, Accent(feed.Topic));
            c.Text(feed.Name, r.X + 34, y + 4, r.Width - 148, 21, 14, C.White, true);
            c.Text(TodayText.Label(feed.Topic) + stamp, r.X + 34, y + 25, r.Width - 75, 18, 12, C.Muted);
            c.Text(status, r.Right - 123, y, 105, 46, 12, live ? C.Green : C.Gold, true, 2);
            Hit("src" + index, feed.Address, r.Left + 9, y + 1, r.Width - 18, 47, () => OpenLink(feed.Address));
        }
    }
}
