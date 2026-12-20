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
            foreach (var t in Enum.GetValues(typeof(Topic)).Cast<Topic>().Where(t => t != Topic.Saved))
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
                    string tag = dpi == 1 && (size.Width == 390 && size.Height > 800 || size.Width == 320 || size.Width == 844) ?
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
                    Click(panel, "back");
                    Click(panel, "sources");
                    Layout(panel, size.Width, size.Height, dpi, tag.Length > 0 ? tag + "sources" : "");
                    Click(panel, "back");
                }
            }
            data.Mail[0].State = MailState.OpenInbox;
            data.Mail[1].State = MailState.Unavailable;
            data.Mail[1].Messages = new MailHeader[0];
            data.Work = new WorkItem[0];
            data.News = new NewsReader.Edition();
            Layout(panel, 980, 754, 1, "offline-" + language);
            data.Mail = new MailSnapshot[0];
            Layout(panel, 844, 420, 1, "");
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

    public static string Run(string path, bool screenshots)
    {
        folder = path;
        save = screenshots;
        checks = 0;
        Accounts();
        Activity();
        Feeds();
        Render();
        return "OK - " + checks + " Today assertions";
    }
}
