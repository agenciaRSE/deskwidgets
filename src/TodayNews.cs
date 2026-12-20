using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;

enum Topic { All, AI, SEO, GEO, Web, Tools, Projects, Custom, Saved }

sealed class Headline
{
    public Topic Topic { get; set; }
    public string Title { get; set; }
    public string Source { get; set; }
    public string Url { get; set; }
    public DateTime Published { get; set; }
}

static class TodayText
{
    public static string Clean(string value, int limit)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = new StringBuilder();
        bool space = false;
        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c)) { space = text.Length > 0; continue; }
            if (char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;
            if (space) text.Append(' ');
            text.Append(c);
            if (text.Length >= limit) break;
            space = false;
        }
        if (text.Length > 0 && char.IsHighSurrogate(text[text.Length - 1])) text.Length--;
        return text.ToString();
    }

    public static string Ago(DateTime utc)
    {
        if (utc == DateTime.MinValue) return "";
        var age = DateTime.UtcNow - utc;
        if (age.TotalMinutes < 1) return L.T("now", "ahora");
        if (age.TotalHours < 1) return (int)age.TotalMinutes + " min";
        if (age.TotalDays < 1) return (int)age.TotalHours + " h";
        return utc.ToLocalTime().ToString("d MMM", CultureInfo.GetCultureInfo(L.Es ? "es-ES" : "en-US")).TrimEnd('.');
    }

    public static string Label(Topic topic)
    {
        switch (topic)
        {
            case Topic.All: return L.T("All", "Todo");
            case Topic.AI: return L.T("AI", "IA");
            case Topic.SEO: return "SEO";
            case Topic.GEO: return "GEO";
            case Topic.Web: return "Web";
            case Topic.Tools: return L.T("Tools", "Herramientas");
            case Topic.Projects: return L.T("Projects", "Proyectos");
            case Topic.Custom: return L.T("My feeds", "Mis RSS");
            default: return L.T("Saved", "Guardados");
        }
    }

    // Only open ordinary public HTTPS links after a user click. No shell protocols,
    // paths, fragments masquerading as links, credentials, local hosts or IP literals.
    public static bool WebLink(string url)
    {
        Uri u;
        return !string.IsNullOrEmpty(url) && url.Length <= 2048 &&
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            url.IndexOfAny(new[] { '\\', '\r', '\n', '"', '\0' }) < 0 &&
            Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps &&
            u.UserInfo.Length == 0 && u.HostNameType == UriHostNameType.Dns &&
            u.IsDefaultPort && !u.IsLoopback && u.Host.Contains(".") &&
            !u.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }
}

// Only public headlines, their original links and publication dates can reach this cache.
// Mail and local session titles always stay in memory.
static class NewsReader
{
    internal sealed class Feed
    {
        internal readonly string Name, Address;
        internal readonly Topic Topic;
        public Feed(string name, Topic topic, string address) { Name = name; Topic = topic; Address = address; }
    }

    internal static readonly Feed[] Sources = {
        new Feed("Xataka", Topic.AI, "https://www.xataka.com/categoria/robotica-e-ia/rss2.xml"),
        new Feed("OpenAI", Topic.AI, "https://openai.com/news/rss.xml"),
        new Feed("Hugging Face", Topic.AI, "https://huggingface.co/blog/feed.xml"),
        new Feed("Ahrefs", Topic.SEO, "https://ahrefs.com/es/blog/feed/"),
        new Feed("Search Engine Journal", Topic.SEO, "https://www.searchenginejournal.com/feed/"),
        new Feed("Search Engine Journal", Topic.GEO, "https://www.searchenginejournal.com/category/generative-ai/feed/"),
        new Feed("web.dev", Topic.Web, "https://web.dev/static/blog/feed.xml"),
        new Feed("Chrome Developers", Topic.Web, "https://developer.chrome.com/blog/feed.xml"),
        new Feed("WordPress", Topic.Web, "https://make.wordpress.org/core/feed/"),
        new Feed("GitHub Changelog", Topic.Tools, "https://blog.github.com/changelog/feed/"),
        new Feed("Product Hunt", Topic.Tools, "https://www.producthunt.com/feed"),
        new Feed("Show HN", Topic.Projects, "https://hnrss.org/show"),
        new Feed("GitHub Blog", Topic.Tools, "https://blog.github.com/feed/")
    };

    internal sealed class Batch
    {
        public string Address { get; set; }
        public string Tag { get; set; }
        public DateTime Checked { get; set; }
        public Headline[] Items { get; set; }
        // Never serialized. This refers to the current attempt only.
        internal bool Online;
    }

    internal sealed class Edition
    {
        public Headline[] Items = new Headline[0];
        public Batch[] Batches = new Batch[0];
        public DateTime Updated;
        public int Online;
    }

    static readonly Regex geo = new Regex(
        @"\b(GEO|AEO|LLMO|generative engine|answer engines?|AI (?:mode|overviews?|search|visibility|citations?|answers?|retrieval|referrals?|results?|optimization)|ChatGPT search|search in ChatGPT|búsqueda[s]? (?:generativa[s]?|con IA)|visibilidad en (?:la )?IA|motores generativos|respuestas de (?:la )?IA)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex advertising = new Regex(@"\b(PPC|paid search|google ads|sponsored|webinar|social media|meta ads)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskWidgets", "Today");

    static string Child(XmlNode parent, params string[] names)
    {
        foreach (string name in names)
            foreach (XmlNode child in parent.ChildNodes)
                if (child.LocalName == name && !string.IsNullOrWhiteSpace(child.InnerText))
                    return child.InnerText.Trim();
        return "";
    }

    static string Link(XmlNode item, Feed feed)
    {
        // For community submissions show the discussion first, not an arbitrary submitted site.
        if (feed.Name == "Show HN")
        {
            string comments = Child(item, "comments");
            if (Regex.IsMatch(comments, @"^https://news\.ycombinator\.com/item\?id=\d+$")) return comments;
            return "";
        }
        foreach (XmlNode child in item.ChildNodes)
        {
            if (child.LocalName != "link" || child.Attributes == null) continue;
            var rel = child.Attributes["rel"];
            if (rel != null && rel.Value != "alternate") continue;
            var href = child.Attributes["href"];
            var value = (href == null ? child.InnerText : href.Value).Trim();
            if (TodayText.WebLink(value)) return Regex.Replace(value, @"[?&]utm_[^#]*", "");
        }
        return "";
    }

    internal static Headline[] Parse(Stream input, Feed feed, DateTime now)
    {
        var settings = new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = 2400000, IgnoreComments = true, IgnoreProcessingInstructions = true };
        var articles = new List<Headline>();
        using (var reader = XmlReader.Create(input, settings))
        {
            var doc = new XmlDocument { XmlResolver = null };
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element || (reader.LocalName != "item" && reader.LocalName != "entry"))
                {
                    reader.Read();
                    continue;
                }
                XmlNode item = doc.ReadNode(reader);
                if (item == null) continue;
                DateTimeOffset date;
                if (!DateTimeOffset.TryParse(Child(item, "pubDate", "published", "date", "updated"),
                    CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out date)) continue;
                if (date.UtcDateTime < now.AddDays(-21) || date.UtcDateTime > now.AddMinutes(5)) continue;
                string url = Link(item, feed);
                if (!TodayText.WebLink(url)) continue;
                string title = WebUtility.HtmlDecode(Child(item, "title"));
                title = TodayText.Clean(Regex.Replace(title, @"<[^<>]{1,250}>", " "), 250);
                if (title.Length < 2) continue;
                Topic topic = feed.Topic;
                if (topic == Topic.SEO || topic == Topic.GEO)
                {
                    if (geo.IsMatch(title)) topic = Topic.GEO;
                    else if (topic == Topic.GEO || advertising.IsMatch(title)) continue;
                }
                if (feed.Name == "GitHub Blog" && Regex.IsMatch(title, @"open source|projects?|repositories|maintainers", RegexOptions.IgnoreCase)) topic = Topic.Projects;
                if (feed.Name == "Show HN") title = Regex.Replace(title, @"^Show HN:\s*", "", RegexOptions.IgnoreCase);
                if (feed.Name == "Product Hunt")
                {
                    // Atom contains a short tagline before links to comments and the product website.
                    string tagline = Regex.Replace(WebUtility.HtmlDecode(Child(item, "summary", "content")), @"<[^<>]{1,500}>", " ");
                    tagline = TodayText.Clean(Regex.Split(tagline, @"\s+(?:Discussion|Link)\s*($|\|)")[0], 115);
                    if (tagline.Length > 2) title += " — " + tagline;
                }
                articles.Add(new Headline { Topic = topic, Source = feed.Name, Title = title, Url = url, Published = date.UtcDateTime });
            }
        }
        return articles.OrderByDescending(x => x.Published).Take(20).ToArray();
    }

    // Enforce a wall-clock deadline as well as a per-read timeout, even on a slow trickle.
    static Batch Fetch(Feed feed, Batch prior)
    {
        var request = (HttpWebRequest)WebRequest.Create(feed.Address);
        request.UserAgent = "DeskWidgets/" + Updates.Current.ToString(3) + " (+https://github.com/agenciaRSE/deskwidgets)";
        request.Accept = "application/rss+xml, application/atom+xml, application/xml, text/xml, */*;q=0.1";
        request.Timeout = 11000;
        request.ReadWriteTimeout = 7000;
        request.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
        request.AllowAutoRedirect = false;
        if (prior != null && !string.IsNullOrEmpty(prior.Tag) && prior.Tag.Length < 200 && !prior.Tag.Any(char.IsControl))
            request.Headers[HttpRequestHeader.IfNoneMatch] = prior.Tag;
        using (var deadline = new System.Threading.Timer(_ => request.Abort(), null, 15000, -1))
        {
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (prior != null && response.StatusCode == HttpStatusCode.NotModified)
                        return new Batch { Address = feed.Address, Tag = prior.Tag, Checked = DateTime.UtcNow,
                            Online = true, Items = prior.Items };
                    if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > 3000000) return null;
                    using (var stream = response.GetResponseStream())
                    {
                        var items = Parse(stream, feed, DateTime.UtcNow);
                        if (items.Length == 0) return null;
                        return new Batch { Address = feed.Address, Tag = response.Headers[HttpResponseHeader.ETag],
                            Checked = DateTime.UtcNow, Online = true, Items = items };
                    }
                }
            }
            catch (WebException e)
            {
                using (var response = e.Response as HttpWebResponse)
                {
                    if (prior != null && response != null && response.StatusCode == HttpStatusCode.NotModified)
                        return new Batch { Address = feed.Address, Tag = prior.Tag, Checked = DateTime.UtcNow,
                            Online = true, Items = prior.Items };
                }
                return null;
            }
        }
    }

    static string PathFor(string file) { return Path.Combine(Folder, file + ".json"); }

    static T Read<T>(string file) where T : class
    {
        try
        {
            var info = new FileInfo(PathFor(file));
            if (info.Exists && info.Length < 1500000)
                return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(info.FullName));
        }
        catch { }
        return null;
    }

    static bool Write(string file, object data)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = PathFor(file);
            File.WriteAllText(path + ".tmp", new JavaScriptSerializer().Serialize(data));
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
            return true;
        }
        catch { return false; }
    }

    static bool Valid(Headline story)
    {
        return story != null && (int)story.Topic > 0 && (int)story.Topic < (int)Topic.Saved &&
            !string.IsNullOrWhiteSpace(story.Title) && story.Title.Length <= 400 && TodayText.WebLink(story.Url) &&
            (story.Topic == Topic.Custom ? !string.IsNullOrWhiteSpace(story.Source) && story.Source == TodayText.Clean(story.Source, 36) :
                Sources.Any(s => s.Name == story.Source)) && story.Published != DateTime.MinValue;
    }

    internal static List<Headline> Saved()
    {
        return (Read<Headline[]>("saved") ?? new Headline[0]).Where(Valid).Take(100).ToList();
    }

    internal static bool Save(List<Headline> articles) { return Write("saved", articles); }

    internal static Edition Load(bool online, Interests interests)
    {
        var sources = interests.Feeds();
        if (sources.Length == 0) return new Edition();
        var now = DateTime.UtcNow;
        var cached = Read<Batch[]>("feeds") ?? new Batch[0];
        var batches = new Batch[sources.Length];
        Parallel.For(0, sources.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            Feed feed = sources[i];
            var prior = cached.FirstOrDefault(b => b != null && b.Address == feed.Address && b.Items != null &&
                b.Checked <= now.AddMinutes(5) && b.Checked >= now.AddDays(-21));
            if (prior != null)
                prior.Items = prior.Items.Where(x => Valid(x) && x.Source == feed.Name && x.Published >= now.AddDays(-21)
                    && x.Published <= now.AddMinutes(5)).Take(20).ToArray();
            if (prior != null && prior.Items.Length == 0) prior = null;
            Batch fresh = null;
            if (online) try { fresh = Fetch(feed, prior); } catch { }
            batches[i] = fresh ?? prior ?? new Batch { Address = feed.Address, Items = new Headline[0] };
        });
        return BuildEdition(batches, interests);
    }

    internal static void Cache(Edition edition)
    {
        if (edition.Online > 0) Write("feeds", edition.Batches);
    }

    internal static Edition BuildEdition(Batch[] batches, Interests interests)
    {
        if (batches.Length == 0) return new Edition();
        var urls = new HashSet<string>(StringComparer.Ordinal);
        var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A feed's classification can differ from a story's (SEO/GEO, tools/projects).
        var items = batches.SelectMany(b => b.Items).Where(s => interests.Includes(s.Topic)).OrderByDescending(s => s.Published)
            .Where(s => urls.Add(s.Url) && titles.Add(s.Title)).ToArray();
        return new Edition { Batches = batches, Items = items, Updated = batches.Max(x => x.Checked), Online = batches.Count(x => x.Online) };
    }

    // The first page always includes one recent story per subject, even on a busy release day.
    internal static IEnumerable<Headline> Select(Headline[] items, Topic topic)
    {
        if (topic != Topic.All) return items.Where(a => a.Topic == topic);
        var first = items.GroupBy(a => a.Topic).Select(g => g.First()).ToList();
        return first.Concat(items.Except(first));
    }
}
