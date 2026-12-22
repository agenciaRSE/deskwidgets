using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Xml;

public static class TodayTests
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    static int checks;
    static readonly DateTime Now = DateTime.UtcNow;
    static string folder;
    static bool save;

    static void Check(bool condition, string description)
    {
        checks++;
        if (!condition) throw new Exception(description);
    }

    static void Set(TodayPanel panel, string field, object value)
    {
        typeof(TodayPanel).GetField(field, Instance).SetValue(panel, value);
    }

    static T Get<T>(TodayPanel panel, string field)
    {
        return (T)typeof(TodayPanel).GetField(field, Instance).GetValue(panel);
    }

    static MailSnapshot Account(string name, bool gmail, int unread)
    {
        return new MailSnapshot {
            Account = new Inbox { Name = name, Address = name.Replace(" ", "") + "@example.org", Type = gmail ? "gmail" : "imap" },
            Unread = unread, Checked = Now, State = MailState.Ready
        };
    }

    static TodayController Example()
    {
        var t = new TodayController();
        var boxes = new[] { Account("Estudio Norte", true, 12), Account("Agencia Sur", false, 2) };
        boxes[1].Messages = Enumerable.Range(1, 2).Select(i => new MailHeader { uid = i, unread = true,
            from = i == 1 ? "Clara Torres" : "Pablo Martí",
            subject = i == 1 ? L.T("January editorial plan", "Calendario editorial de enero") : L.T("Design review", "Revisión de diseño"),
            date = Now.AddMinutes(-14 * i).ToString("r") }).ToArray();
        t.Mail = boxes;
        t.Cleaner = typeof(object).Assembly.Location; // Any existing file shows the action. Tests never run it.
        var titles = L.Es ? new[] { "Mejorar el panel de noticias", "Revisar el despliegue de la web", "Preparar la nueva versión",
            "Diseño para varias pantallas", "Optimizar las imágenes del catálogo", "Analizar los cambios de tráfico orgánico" } :
            new[] { "Improve the news panel", "Review the website deployment", "Prepare a new release",
            "Support multiple displays", "Optimize catalog images", "Check organic traffic changes" };
        t.Work = Enumerable.Range(0, 12).Select(i => new WorkItem { Agent = i % 2 == 0 ? "Codex" : "Claude",
            Id = Guid.NewGuid().ToString(), State = i < 2 ? WorkState.Running : i == 3 ? WorkState.Idle : WorkState.Done,
            Title = i < 6 ? titles[i] : new string('W', 108), Updated = Now.AddMinutes(-i * i * 4 - 1) }).ToArray();
        t.WorkReady = true;
        var stories = L.Es ? new[] {
            "Un modelo de voz que funciona en el propio dispositivo",
            "Cómo medir el impacto de una actualización del buscador",
            "Qué páginas citan los asistentes al comparar productos",
            "Nuevas herramientas de CSS para diseñar formularios accesibles",
            "Un depurador visual para las acciones de GitHub",
            "Un lector RSS de código abierto para organizar tus fuentes"
        } : new[] {
            "A speech model that runs entirely on your device",
            "Measuring the impact of a search update",
            "The pages AI assistants cite in product comparisons",
            "CSS tools for more accessible forms",
            "A visual debugger for GitHub Actions",
            "An open source RSS reader for organizing your feeds"
        };
        var sources = new[] { "Hugging Face", "Ahrefs", "Search Engine Journal", "web.dev", "GitHub Changelog", "Show HN" };
        t.News.Items = Enumerable.Range(0, 36).Select(i => new Headline { Title = stories[i % 6], Topic = (Topic)(i % 6 + 1),
            Source = sources[i % 6], Url = "https://example.org/item/" + i, Published = Now.AddMinutes(-i * 51 - 14) }).ToArray();
        t.News.Online = NewsReader.Sources.Length;
        t.News.Batches = NewsReader.Sources.Select(f => new NewsReader.Batch { Address = f.Address, Online = true, Checked = Now,
            Items = new Headline[0] }).ToArray();
        t.News.Updated = Now;
        t.Saved = new List<Headline> { t.News.Items[2] };
        return t;
    }

    static void Layout(TodayPanel panel, int w, int h, float scale, string file)
    {
        Set(panel, "scale", scale);
        panel.ClientSize = new Size((int)Math.Round(w * scale), (int)Math.Round(h * scale));
        panel.Redraw();
        var frame = Get<Bitmap>(panel, "frame");
        Check(frame != null && frame.Size == panel.ClientSize, "No frame " + file);
        var buttons = panel.Controls.OfType<TodayButton>().ToArray();
        Check(buttons.Length >= 4, "Missing buttons " + file);
        for (int i = 0; i < buttons.Length; i++)
        {
            var b = buttons[i];
            Check(panel.ClientRectangle.Contains(b.Bounds), file + " outside " + b.Name + " " + b.Bounds);
            Check(!string.IsNullOrEmpty(b.AccessibleName) && b.TabStop && b.Run != null, "Button accessibility");
            Check(b.Height >= 25 * scale && b.Width > 19 * scale, "Small target " + b.Name + " " + b.Bounds);
            for (int j = 0; j < i; j++)
                Check(!buttons[j].Bounds.IntersectsWith(b.Bounds), file + " overlap " + buttons[j].Name + " " + b.Name);
        }
        if (save && file.Length > 0) frame.Save(Path.Combine(folder, file + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    static void Click(TodayPanel panel, string name)
    {
        var button = panel.Controls.OfType<TodayButton>().Single(b => b.Name == name);
        button.Run();
    }

    static void Render()
    {
        foreach (bool es in new[] { true, false })
        using (var data = ExampleFor(es))
        using (var panel = new TodayPanel(data))
        {
            var language = es ? "es" : "en";
            typeof(TodayPanel).GetProperty("HasShortcut").SetValue(panel, true, null);
            Layout(panel, 980, 754, 1, "today-" + language);
            Check(panel.Controls.OfType<TodayButton>().Any(b => b.Name == "clean"), "Inbox cleanup action");
            data.CleanedUntil = Now.AddHours(1);
            Layout(panel, 320, 406, 1, "cleaning-" + language);
            Check(!panel.Controls.OfType<TodayButton>().Any(b => b.Name == "clean"), "No second cleanup while one is running");
            data.CleanedUntil = DateTime.MinValue;
            string cleaner = data.Cleaner;
            data.Cleaner = "";
            Layout(panel, 980, 754, 1, "");
            Check(!panel.Controls.OfType<TodayButton>().Any(b => b.Name == "clean"), "No cleanup without a script");
            data.Cleaner = cleaner;
            Layout(panel, 980, 754, 1, "");
            Click(panel, "news-next");
            Check(Get<int>(panel, "newsOffset") > 0, "Next news");
            Click(panel, "news-prev");
            Check(Get<int>(panel, "newsOffset") == 0, "Previous news");
            Click(panel, "work-next");
            Check(Get<int>(panel, "workOffset") > 0, "Next work");
            Click(panel, "active");
            Check(Get<int>(panel, "workOffset") == 0 && Get<bool>(panel, "activeOnly"), "Active filter");
            Click(panel, "active");
            Click(panel, "mail-1");
            Layout(panel, 980, 754, 1.25f, "messages-" + language);
            Click(panel, "back-mail");
            foreach (var t in data.Choices.Tabs())
            {
                Click(panel, "tab-" + t);
                Check(Get<Topic>(panel, "topic") == t, "Topic " + t);
                Layout(panel, 832, 530, 1.25f, "");
            }
            Click(panel, "tab-All");
            Click(panel, "saved");
            Check(Get<Topic>(panel, "topic") == Topic.Saved, "Bookmarks");
            Click(panel, "saved");
            foreach (var size in new[] { new Size(980, 754), new Size(960, 620), new Size(844, 430), new Size(832, 406),
                new Size(740, 670), new Size(390, 844), new Size(390, 664), new Size(358, 582), new Size(320, 406) })
            {
                foreach (float dpi in new[] { 1f, 1.25f, 1.5f, 2f })
                {
                    bool mobile = size.Width < 832;
                    string tag = dpi == 1 && (size.Width == 390 && size.Height > 800 || size.Width == 320 || size.Width == 844 || size.Width == 980) ?
                        language + "-" + size.Width + "-" : "";
                    Set(panel, "section", 0);
                    Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "activity" : "");
                    if (mobile)
                    {
                        if (size.Height < 572)
                        {
                            Click(panel, "section1");
                            Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "work" : "");
                        }
                        Click(panel, size.Height < 572 ? "section2" : "section1");
                        Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "news" : "");
                    }
                    Click(panel, "settings");
                    Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "settings" : "");
                    foreach (var page in new[] { "accounts", "interests" })
                    {
                        Click(panel, page);
                        Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + page : "");
                        if (page == "interests")
                        {
                            Click(panel, "channels");
                            Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "channels" : "");
                            Click(panel, "back");
                        }
                        Click(panel, "back");
                    }
                    Click(panel, "back");
                    Click(panel, "sources");
                    Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "sources" : "");
                    Click(panel, "back");
                }
            }
            data.Choices = new Interests { Selected = new Topic[0] };
            foreach (var t in new[] { Topic.Web, Topic.Tools, Topic.Projects, Topic.AI, Topic.GEO, Topic.SEO })
            {
                Layout(panel, 320, 406, 1, "");
                data.Choices = data.Choices.Toggle(t);
            }
            data.Choices.Channels = new[] { new Interests.Channel { Name = "Photo", Url = "https://example.org/feed" } };
            Layout(panel, 390, 844, 1, "");
            Layout(panel, 980, 754, 1, "");
            Click(panel, "tab-Custom");
            Check(Get<Topic>(panel, "topic") == Topic.Custom, "Personal feed");
            Click(panel, "tab-All");
            data.Choices = new Interests();
            data.Mail[0].State = MailState.OpenInbox;
            data.Mail[1].State = MailState.Unavailable;
            data.Mail[1].Messages = new MailHeader[0];
            data.Work = new WorkItem[0];
            data.News = new NewsReader.Edition();
            Layout(panel, 980, 754, 1, "offline-" + language);
            data.Mail = new MailSnapshot[0];
            Layout(panel, 844, 420, 1, "");
            Click(panel, "help");
            Check(Get<object>(panel, "preferences").ToString() == "Accounts", "A new user can add an account in the panel");
            Set(panel, "configuring", false);
            data.Choices = new Interests { Selected = new Topic[0] };
            Layout(panel, 980, 754, 1, language + "-980-empty");
            Click(panel, "pick-topics");
            Check(Get<object>(panel, "preferences").ToString() == "Interests", "Choose news when all categories are off");
            Set(panel, "configuring", false);
            Set(panel, "section", 2);
            Layout(panel, 390, 844, 1, language + "-390-empty");
            foreach (var bounds in new[] { new Rectangle(-3840, -180, 1536, 912), new Rectangle(0, 0, 3440, 1392), new Rectangle(0, 0, 800, 600) })
                Check(bounds.Contains(TodayPanel.Placement(bounds, 1.5f)), "Placement outside monitor");
        }
    }

    static TodayController ExampleFor(bool es) { L.Es = es; return Example(); }

    static void Feeds()
    {
        var rss = new NewsReader.Feed("Example", Topic.SEO, "https://example.org/feed");
        string date = Now.AddHours(-2).ToString("r");
        string good = "<item><title><![CDATA[AI Overviews &amp; search]]></title><link>https://example.org/path?utm_source=feed</link><pubDate>" + date + "</pubDate></item>";
        string bad = "<item><title>Unsafe item</title><link>file:///C:/bad</link><pubDate>" + date + "</pubDate></item>";
        var items = Parse("<rss><channel>" + good + bad + good.Replace(date, Now.AddDays(-40).ToString("r")) +
            good.Replace(date, Now.AddDays(1).ToString("r")) + good.Replace(date, "unknown") + "</channel></rss>", rss);
        Check(items.Length == 1, "Discard unsafe, stale or unknown publications");
        Check(items[0].Url == "https://example.org/path" && items[0].Topic == Topic.GEO &&
            items[0].Title == "AI Overviews & search", "Titles, tracking and GEO");
        string atom = "<feed xmlns='http://www.w3.org/2005/Atom'><entry><title>CSS: grid</title><updated>" +
            Now.ToString("o") + "</updated><link href='https://example.org/self' rel='self'/><link rel='alternate' href='https://example.org/web'/></entry></feed>";
        var web = Parse(atom, new NewsReader.Feed("Web", Topic.Web, "https://example.org/feed"));
        Check(web.Length == 1 && web[0].Url == "https://example.org/web", "Atom article link");
        var balanced = NewsReader.Select(new[] { items[0], items[0], web[0] }, Topic.All).ToArray();
        Check(balanced[1].Topic == Topic.Web, "First page variety");
        Check(NewsReader.Select(balanced, Topic.Web).Count() == 1, "Filter");
        bool blocked = false;
        try { Parse("<!DOCTYPE x [<!ENTITY x 'test'>]><rss>&x;</rss>", rss); } catch (XmlException) { blocked = true; }
        Check(blocked, "XML DTD must not run");
        foreach (string input in new[] { null, "", "javascript:alert(1)", "file:///tmp", "ms-outlook://", "http://example.org/",
            "https://localhost/", "https://127.0.0.1/", "https://user:pass@example.org", "https://example.org:444/",
            "https://a.org/\nfoo", "https://example.org\\file", "https://intranet.local/a" })
            Check(!TodayText.WebLink(input), "Unsafe link accepted");
        Check(TodayText.WebLink("https://example.org/á?b=1"), "Allow HTTPS");
        var hn = new NewsReader.Feed("Show HN", Topic.Projects, "https://hnrss.org/show");
        string comment = "https://news.ycombinator.com/item?id=1234";
        var project = Parse("<rss>" + good.Replace("</item>", "<comments>" + comment + "</comments></item>") + "</rss>", hn);
        Check(project.Length == 1 && project[0].Url == comment, "Community link points to discussion");
    }

    static Headline[] Parse(string xml, NewsReader.Feed source)
    {
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml))) return NewsReader.Parse(stream, source, Now);
    }

    static void Accounts()
    {
        var cleanup = InboxCleanup.Parse("{\"estado\":\"lanzada\",\"mensaje\":\"Limpieza \\u00abya\\u00bb\",\"url\":\"\"}\r\n");
        Check(cleanup.Active && cleanup.mensaje == "Limpieza «ya»", "Cleanup result");
        Check(!InboxCleanup.Parse("{\"estado\":\"error\",\"mensaje\":\"x\"}").Active, "Cleanup failure");
        const string address = "work@example.org";
        Check(GmailTab.Parse("Recibidos (1.234) - work@example.org - Correo de Example", address) == 1234, "ES count");
        Check(GmailTab.Parse("Inbox (18) - work@example.org - Gmail - Google Chrome", address) == 18, "EN count");
        Check(GmailTab.Parse("Inbox - work@example.org - Gmail", address) == 0, "Empty count");
        Check(GmailTab.Parse("Inbox (22) - other@example.org - Gmail", address) == null, "Another account");
        Check(GmailTab.Parse("Inbox (22) - work@exampleXorg - Gmail", address) == null, "Account regex metacharacters");
        Check(GmailTab.Parse("Sent - work@example.org - Gmail", address) == null, "Wrong folder");
        Check(GmailTab.Parse("Invoice (3) - work@example.org - Gmail", address) == null, "Message view");
        var gmail = Account("Example", true, 12);
        var counter = new MailSnapshot.Tracker();
        Check(counter.Observe(gmail) == 0, "No mail flood at startup");
        gmail.Unread = 11;
        Check(counter.Observe(gmail) == 0, "No alert on decrease");
        gmail.Unread = 13;
        Check(counter.Observe(gmail) == 2 && counter.Observe(gmail) == 0, "A single alert for each increase");
        gmail.State = MailState.OpenInbox;
        Check(counter.Observe(gmail) == 0 && gmail.Count == "—", "Hidden tab not an empty inbox");
        gmail.State = MailState.Ready;
        gmail.Unread = 22;
        Check(counter.Observe(gmail) == 0, "No replay when tab returns");

        var json = new System.Web.Script.Serialization.JavaScriptSerializer();
        var rows = new[] { new MailHeader { uid = 314, unread = true, subject = "One\r\nTwo\u202e", from = "Example <someone@example.org>", date = Now.ToString("r") } };
        string envelope = json.Serialize(new { id = 2, result = new { content = new[] { new { text = json.Serialize(rows) } } } });
        var parsed = InboxReader.Parse(envelope);
        Check(parsed.Length == 1 && parsed[0].from == "Example" && parsed[0].subject == "One Two", "Clean header metadata");
        bool failed = false;
        try { InboxReader.Parse(@"{""id"":2,""result"":{""isError"":true}}"); } catch (InvalidDataException) { failed = true; }
        Check(failed, "Mailbox failure must not look like zero");
        var imap = Account("Example", false, 1);
        imap.Messages = parsed;
        var ids = new MailSnapshot.Tracker();
        Check(ids.Observe(imap) == 0, "Initial IMAP state");
        imap.Messages = new[] { new MailHeader { uid = 320, unread = true } };
        Check(ids.Observe(imap) == 1, "New UID, unchanged total");
        imap.Messages = parsed;
        Check(ids.Observe(imap) == 0, "Older message marked unread");
        imap.Unread = 100;
        Check(imap.Count == "100+", "Cap disclosed");
    }

    static void Notifications()
    {
        bool language = L.Es;
        string id = "77777777-7777-7777-7777-777777abcdef";
        long stamp = new DateTimeOffset(Now).ToUnixTimeMilliseconds();
        string packet = "{\"kind\":\"terminal\",\"id\":\"" + id + "\",\"at\":" + stamp +
            ",\"provider\":\"codex\",\"role\":\"shell\",\"state\":\"ok\",\"slot\":1,\"title\":\"Plan\\n final\\u202e\"}";
        foreach (bool es in new[] { true, false })
        {
            L.Es = es;
            var queue = new SessionQueue();
            var direct = SessionNotice.Parse(packet, Now);
            var first = new WorkItem { Id = id, Title = "Plan final", Agent = "Codex", State = WorkState.Done, Updated = Now };
            var other = new WorkItem { Id = "123456", Title = "Otro trabajo", Agent = "Claude", State = WorkState.Idle, Updated = Now };
            queue.Add(SessionNotice.FromWork(first), Now);
            queue.Add(SessionNotice.FromWork(other), Now);
            queue.Add(direct, Now);
            queue.Add(SessionNotice.Parse(packet, Now), Now);
            Check(queue.Count == 2, "Two concurrent completions, no duplicate from the scanner");
            Check(queue.Take(false) == null && queue.Count == 2, "No session labels on the lock screen");
            var a = queue.Take(true);
            var b = queue.Take(true);
            Check(a == direct && a.Heading.Contains("Nexo · Codex") && a.Body == "Plan final · abcdef", "Named and sanitised Codex notice");
            Check(b.Heading.Contains("Claude Code") && b.Body.Contains("Otro trabajo"), "Named Claude notice");
            Check(a.Heading.Contains(es ? "terminado" : "finished"), "Localised completion");
            string compare = packet.Replace("terminal", "compare").Replace(id, "9").Replace("shell", "code");
            var retry = SessionNotice.Parse(compare, Now);
            Check(retry.Body.Contains(es ? "Sesión B · Código" : "Session B · Code"), "Keep original compare slot on retry");
            var ask = SessionNotice.Parse(compare.Replace("compare", "assistant").Replace("\"ok\"", "\"error\""), Now);
            Check(ask.Body.Contains(es ? "Consulta 9" : "Request 9") && ask.Heading.Contains(es ? "fallado" : "Failed"), "Assistant failure");
            var again = SessionNotice.Parse(packet.Replace(stamp.ToString(), (stamp + 400).ToString()), Now);
            queue.Add(again, Now);
            first.Updated = Now.AddMilliseconds(400);
            queue.Add(SessionNotice.FromWork(first), Now);
            Check(queue.Count == 1, "A new turn in the same session is not suppressed");
            queue.Clear();
            Check(queue.Count == 0 && queue.Take(true) == null, "Muting clears pending notices");
            other.State = WorkState.Waiting;
            Check(SessionNotice.FromWork(other).Waiting, "Waiting is separate from finished");
        }
        L.Es = language;
        Check(SessionNotice.Parse(packet.Replace("codex", "other"), Now) == null &&
            SessionNotice.Parse(packet.Replace(id, "bad"), Now) == null &&
            SessionNotice.Parse(packet, Now.AddMinutes(6)) == null &&
            SessionNotice.Parse("{", Now) == null &&
            SessionNotice.Parse(new string('x', 2050), Now) == null, "Reject malformed or stale notifications");
        Check(TodaySessions.Rollout.Auxiliary("{\"type\":\"session_meta\",\"payload\":{\"source\":\"exec\"}}") &&
            TodaySessions.Rollout.Auxiliary("{\"type\":\"session_meta\",\"payload\":{\"source\":{\"subagent\":{}}}}") &&
            !TodaySessions.Rollout.Auxiliary("{\"type\":\"session_meta\",\"payload\":{\"source\":\"cli\"}}"), "Exclude nested agents and headless tasks");
        var tracker = new WorkItem.Tracker();
        tracker.Observe(new WorkItem[0], Now.AddSeconds(-20));
        tracker.Observe(new WorkItem[0], Now.AddSeconds(-4));
        var quick = new WorkItem { Id = "short", Agent = "Codex", State = WorkState.Done, Updated = Now.AddSeconds(-10) };
        Check(tracker.Observe(new[] { quick }, Now).Count == 1, "Detect short sessions discovered late");
    }

    static void Activity()
    {
        var before = new WorkItem { Agent = "Codex", Id = "a", Updated = Now.AddSeconds(-10), State = WorkState.Running };
        var finish = new WorkItem { Agent = "Codex", Id = "a", Updated = Now, State = WorkState.Done };
        var idle = new WorkItem { Agent = "Claude", Id = "b", Updated = Now, State = WorkState.Idle };
        var busy = new WorkItem { Agent = "Claude", Id = "b", Updated = Now.AddSeconds(-5), State = WorkState.Running };
        var waiting = new WorkItem { Agent = "Claude", Id = "b", Updated = Now.AddSeconds(-3), State = WorkState.Waiting };
        var tracker = new WorkItem.Tracker();
        Check(tracker.Observe(new[] { finish, idle }, Now).Count == 0, "No stale notices on startup");
        tracker = new WorkItem.Tracker();
        tracker.Observe(new[] { before, busy }, Now.AddSeconds(-5));
        Check(tracker.Observe(new[] { before, waiting }, Now.AddSeconds(-3)).Single() == waiting, "Attention notification");
        Check(tracker.Observe(new[] { finish, idle }, Now).Count == 2, "Two completions");
        Check(tracker.Observe(new[] { finish, idle }, Now.AddSeconds(10)).Count == 0, "No duplicates");
        tracker.Observe(new WorkItem[0], Now.AddSeconds(15));
        Check(tracker.Observe(new[] { finish, idle }, Now.AddSeconds(20)).Count == 0, "No replay on file lock");
        Check(TodaySessions.ClaudeState("busy") == WorkState.Running && TodaySessions.ClaudeState("idle") == WorkState.Idle &&
            TodaySessions.ClaudeState("waiting_for_user") == WorkState.Waiting && TodaySessions.ClaudeState("unknown") == WorkState.Quiet, "Claude states");
        string line = "{\"timestamp\":\"" + Now.ToString("o") + "\",\"ordinal\":12,\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}\n";
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".jsonl");
        try
        {
            var state = new TodaySessions.Rollout();
            var reader = new TodaySessions();
            File.WriteAllText(path, line + line.Replace("event_msg","user_message").Replace("task_started","turn_aborted"));
            reader.Update(new FileInfo(path), state);
            Check(state.State == WorkState.Running, "Ignore embedded event lookalike");
            string done = line.Replace("task_started", "task_complete");
            File.AppendAllText(path, done.TrimEnd('\n'));
            reader.Update(new FileInfo(path), state);
            Check(state.State == WorkState.Running, "Incomplete final record");
            File.AppendAllText(path, "\n" + line.Replace("task_started","token_count"));
            reader.Update(new FileInfo(path), state);
            Check(state.State == WorkState.Done, "Completion and a trailing token event");
            File.WriteAllText(path, line.Replace("task_started", "turn_aborted"));
            reader.Update(new FileInfo(path), state);
            Check(state.State == WorkState.Stopped, "Reset on truncation");
            File.AppendAllText(path, new string('a', 1500000) + "\n" + line);
            reader.Update(new FileInfo(path), state);
            Check(state.State == WorkState.Running, "Bounded scan after giant record");
        }
        finally { File.Delete(path); }
    }


    static void CheckButton()
    {
        foreach (float dpi in new[] { 1f, 1.25f, 1.5f, 2f, 2.5f })
        {
            var screen = new Rectangle(-3840, -180, 1536, 960);
            int h = (int)(48 * dpi);
            var bar = new Rectangle(screen.Left, screen.Bottom - h, screen.Width, h);
            var target = TodayBar.Placement(screen, bar, 620, dpi);
            Check(bar.Contains(target) && target.Height == 40 * dpi && target.Width == 144 * dpi, "Button scale / secondary monitor");
            var compact = TodayBar.Placement(screen, bar, (int)(90 * dpi), dpi);
            Check(bar.Contains(compact) && compact.Height == compact.Width, "Compact button");
            Check(TodayBar.Placement(screen, bar, (int)(50 * dpi), dpi).IsEmpty, "Do not cover Start");
            bar.Offset(0, 5);
            Check(TodayBar.Placement(screen, bar, 620, dpi).IsEmpty, "Wait for taskbar animation");
        }
        foreach (bool es in new[] { true, false })
        using (var data = ExampleFor(es))
        using (var menu = new ContextMenuStrip())
        using (var form = new TodayBarWindow(data, menu))
        {
            var lang = es ? "es" : "en";
            foreach (bool light in new[] { false, true })
            foreach (int width in new[] { 144, 40 })
            {
                form.ClientSize = new Size(width, 40);
                form.UpdateContent(light, 1);
                var b = (TodayButton)form.Controls[0];
                Check(b.AccessibleName.Contains("14") && b.AccessibleName.Contains("2"), "Mail and session summary");
                Check(!b.AccessibleName.Contains("Estudio") && !b.AccessibleName.Contains("@"), "No account names on taskbar");
                Check(b.Page.Size == form.ClientSize && !form.ShowInTaskbar && b.Run != null, "Button interaction");
                if (save) b.Page.Save(Path.Combine(folder, "button-" + lang + (light ? "-light-" : "-dark-") + width + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            data.Mail[0].Unread = 101;
            Check(data.Unread == "99+" && data.Badge.Contains("99+"), "Capped count");
            data.Mail[0].State = MailState.OpenInbox;
            Check(data.Unread == null && data.Badge == "", "Incomplete mail readings");
            data.Mail[0].State = MailState.Ready;
            data.Mail[0].Unread = data.Mail[1].Unread = 0;
            Check(data.Unread == "0" && data.Badge == "", "Zero count vs unknown");
            data.WorkReady = false;
            form.ClientSize = new Size(144, 40);
            form.UpdateContent(false, 1);
            Check(form.Controls[0].AccessibleName.Contains(es ? "Al día" : "Up to date"), "No false unread label");
            data.WorkReady = true;
            data.Work[0].State = WorkState.Waiting;
            form.ClientSize = new Size(216, 60);
            form.UpdateContent(false, 1.5f);
            var button = (TodayButton)form.Controls[0];
            Check(button.AccessibleName.Contains(es ? "en espera" : "waiting"), "Waiting sessions take precedence");
            if (save) button.Page.Save(Path.Combine(folder, "button-" + lang + "-waiting.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static void SettingsAndPrivacy()
    {
        using (var data = ExampleFor(true))
        {
            data.Mail[0].Account.Name = data.Mail[0].Account.Address;
            string json = TodayBridge.Describe(data);
            Check(json.Contains("Gmail") && json.Contains("Agencia Sur") && json.Contains("Codex"), "Windows card fields");
            Check(!json.Contains("@") && !json.Contains("://") && !json.Contains("example.org"), "No addresses or links on the bridge");
            foreach (var m in data.Mail.SelectMany(x => x.Messages ?? new MailHeader[0]))
                Check(!json.Contains(m.from) && !json.Contains(m.subject), "No email headers on the bridge");
            foreach (var w in data.Work)
                Check(!json.Contains(w.Id) && !json.Contains(w.Title), "No project names or session IDs on the bridge");
        }
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        bool invalid;
        string original;
        var mail = new[] { Account("Demo", true, 0).Account };
        try
        {
            Check(Inbox.Load(path, out original, out invalid).Length == 0 && !invalid && original == null, "No mail without opt-in");
            Check(!Inbox.Valid(new[] { mail[0], mail[0] }) && !Inbox.Valid(Enumerable.Repeat(mail[0], 5).ToArray()), "Reject duplicates and excess inboxes");
            Check(!Inbox.Valid(new[] { new Inbox { Name = " ", Type = "gmail", Address = "a@example.org" } }), "Reject empty names");
            Check(TodayFiles.Save(path, mail, 16384, ref original), "Save local account");
            Check(!File.ReadAllText(path).ToLowerInvariant().Contains("password"), "No password storage");
            Check(Inbox.Load(path, out original, out invalid).Single().Address == mail[0].Address && !invalid, "Account round trip");
            File.WriteAllText(path, "external change");
            Check(!TodayFiles.Save(path, mail, 16384, ref original) && File.ReadAllText(path) == "external change", "Do not overwrite other edits");
            Check(Inbox.Load(path, out original, out invalid).Length == 0 && invalid, "Invalid local file");
            var bad = Interests.Load(path, out original, out invalid);
            Check(invalid && bad.Feeds().Length == 0, "Invalid profile makes no network requests");
            File.Delete(path);
            var choices = Interests.Load(path, out original, out invalid);
            Check(!invalid && choices.Feeds().Length == NewsReader.Sources.Length, "New user defaults");
            choices = choices.Toggle(Topic.SEO).Toggle(Topic.Projects);
            Check(!choices.Tabs().Contains(Topic.Projects) && choices.Feeds().All(f => f.Topic != Topic.SEO && f.Topic != Topic.Projects),
                "Disabled topics skip network and tabs");
            var feed = new Interests.Channel { Name = "Music", Url = "https://example.org/music.xml" };
            choices.Channels = new[] { feed };
            Check(choices.Valid() && choices.Tabs().Contains(Topic.Custom) && choices.Feeds().Last().Address == feed.Url, "Other interests");
            Check(TodayFiles.Save(path, choices, 32768, ref original), "Save preferences");
            var roundtrip = Interests.Load(path, out original, out invalid);
            Check(!invalid && roundtrip.Feeds().Length == choices.Feeds().Length && !roundtrip.Includes(Topic.SEO), "Interests round trip");
            var batch = new NewsReader.Batch { Items = new[] {
                new Headline { Topic = Topic.Projects, Url = "https://example.org/a", Title = "A" },
                new Headline { Topic = Topic.Custom, Url = "https://example.org/b", Title = "B" } } };
            Check(NewsReader.BuildEdition(new[] { batch }, choices).Items.Single().Title == "B", "Filter reclassified stories");
            foreach (string value in new[] { "https://127.0.0.1/blog", "file:///test", "http://example.org", "https://user:test@example.org", "https://localhost/", "https://example.org/#rss" })
            { feed.Url = value; Check(!choices.Valid(), "Reject private or malformed feed"); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // Exercise the real editor callbacks without touching a Windows profile or the network.
    static void EditProfile(bool feed)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        string other = path + ".other";
        string original = null, second;
        bool bad;
        try
        {
            for (int step = 0; step < 3; step++)
            {
                Inbox inbox = feed ? null : Inbox.Load(path, out original, out bad).SingleOrDefault();
                var channel = feed ? Interests.Load(path, out original, out bad).Channels.SingleOrDefault() : null;
                using (var form = new TodayEditor(inbox, channel, feed, 390, 844))
                {
                    int commits = 0;
                    form.Save = remove =>
                    {
                        commits++;
                        Check(remove == (step == 2), "Only remove on request");
                        object value = feed ? (object)new Interests { Selected = new Topic[0],
                            Channels = remove ? new Interests.Channel[0] : new[] { form.Channel } } :
                            remove ? new Inbox[0] : new[] { form.Account };
                        Check(TodayFiles.Save(path, value, 16384, ref original), "Persist editor callback");
                        return null;
                    };
                    var name = form.Controls.Find("label", true).Single();
                    var address = form.Controls.Find("address", true).Single();
                    if (step > 0) Check(name.Text == "Demo " + (step - 1), "Read previous editor value");
                    if (step == 2)
                    {
                        var delete = typeof(TodayEditor).GetMethod("Delete", Instance);
                        delete.Invoke(form, null);
                        Check(commits == 0, "One click does not remove a profile item");
                        delete.Invoke(form, null);
                    }
                    else
                    {
                        var submit = typeof(TodayEditor).GetMethod("Submit", Instance);
                        name.Text = "Demo " + step;
                        address.Text = feed ? "http://localhost" : "bad-address";
                        submit.Invoke(form, null);
                        Check(commits == 0, "Do not submit invalid input");
                        address.Text = feed ? "https://example.org/stories" : "reader@example.org";
                        submit.Invoke(form, null);
                    }
                    Check(commits == 1 && form.DialogResult == DialogResult.OK, "Successful editor action");
                }
                Check(Inbox.Load(other, out second, out bad).Length == 0 && !bad, "No mail in a second profile");
                var separate = Interests.Load(other, out second, out bad);
                Check(separate.Channels.Length == 0 && separate.Selected.Length == 6 && !bad, "Other profile keeps its defaults");
            }
            if (feed) Check(Interests.Load(path, out original, out bad).Feeds().Length == 0 && !bad, "No feeds after removal");
            else Check(Inbox.Load(path, out original, out bad).Length == 0 && !bad, "No inboxes after removal");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    static void Editors()
    {
        EditProfile(false);
        EditProfile(true);
        foreach (bool es in new[] { true, false })
        foreach (int w in new[] { 390, 980 })
        foreach (string mode in new[] { "gmail", "imap", "rss" })
        {
            L.Es = es;
            var account = mode == "rss" ? null : Account("Demo", mode == "gmail", 0).Account;
            var channel = mode != "rss" ? null : new Interests.Channel { Name = "Blog", Url = "https://example.org/feed/" };
            using (var form = new TodayEditor(account, channel, mode == "rss", w, w == 390 ? 844 : 754))
            {
                var h = form.Handle;
                Check(form.Width <= w && form.Height <= (w == 390 ? 844 : 754), "Editor on screen");
                foreach (Control element in form.Controls)
                    Check(form.ClientRectangle.Contains(element.Bounds), "Form layout " + mode + " " + element.Name);
                Check(form.Controls.OfType<Button>().All(b => !string.IsNullOrEmpty(b.AccessibleName)), "Editor actions");
                Check(!form.Controls.Find("password", true).Any(), "No password fields");
                if (save)
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.Opacity = 0;
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-26000, -26000);
                    form.Show();
                    form.PerformLayout();
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    form.Hide();
                    Check(bmp.GetPixel(bmp.Width / 2, 60).ToArgb() != TodaySurface.Canvas.ToArgb(), "Missing editor fields");
                    bmp.Save(Path.Combine(folder, (es ? "es" : "en") + "-" + w + "-" + mode + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
    }

    public static string Run(string path, bool screenshots)
    {
        folder = path;
        save = screenshots;
        checks = 0;
        Accounts();
        SettingsAndPrivacy();
        CheckButton();
        Editors();
        Activity();
        Notifications();
        Feeds();
        Render();
        return "OK - " + checks + " Today assertions";
    }
}
