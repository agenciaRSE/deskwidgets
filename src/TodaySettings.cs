using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Accounts and interests never travel with the source, DLL, shortcuts or updates.
// Write only the file the user edited. Don't replace a concurrently changed file.
static class TodayFiles
{
    internal static string Read(string path, int limit)
    {
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > limit) throw new InvalidDataException();
        return File.ReadAllText(path);
    }

    internal static bool Save(string path, object value, int limit, ref string original)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string json = new JavaScriptSerializer().Serialize(value);
            if (System.Text.Encoding.UTF8.GetByteCount(json) > limit) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(temp, json);
            if (original != Read(path, limit)) return false;
            if (original == null) File.Move(temp, path);
            else File.Replace(temp, path, null);
            original = json;
            return true;
        }
        catch { return false; }
        finally { try { File.Delete(temp); } catch { } }
    }
}

sealed class Interests
{
    public sealed class Channel
    {
        public string Name { get; set; }
        public string Url { get; set; }
    }

    public static readonly Topic[] Categories = { Topic.AI, Topic.SEO, Topic.GEO, Topic.Web, Topic.Tools, Topic.Projects };
    public Topic[] Selected { get; set; }
    public Channel[] Channels { get; set; }

    public Interests()
    {
        Selected = Categories.ToArray();
        Channels = new Channel[0];
    }

    public bool Includes(Topic topic)
    {
        return topic == Topic.Custom ? Channels.Length > 0 : Selected.Contains(topic);
    }

    internal IEnumerable<Topic> Tabs()
    {
        yield return Topic.All;
        foreach (var topic in Categories) if (Includes(topic)) yield return topic;
        if (Channels.Length > 0) yield return Topic.Custom;
    }

    internal NewsReader.Feed[] Feeds()
    {
        return NewsReader.Sources.Where(f => Includes(f.Topic))
            .Concat(Channels.Select(c => new NewsReader.Feed(c.Name, Topic.Custom, c.Url))).ToArray();
    }

    internal Interests Toggle(Topic topic)
    {
        return new Interests { Selected = Categories.Where(t => t == topic ? !Includes(t) : Includes(t)).ToArray(), Channels = Channels };
    }

    internal bool Valid()
    {
        if (Selected == null || Channels == null || Selected.Length > Categories.Length ||
            Selected.Any(t => !Categories.Contains(t)) || Selected.Distinct().Count() != Selected.Length ||
            Channels.Length > 8) return false;
        var urls = new HashSet<string>(NewsReader.Sources.Select(f => f.Address), StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(NewsReader.Sources.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var channel in Channels)
        {
            if (channel == null || string.IsNullOrWhiteSpace(channel.Name) || channel.Name != TodayText.Clean(channel.Name, 36) ||
                !TodayText.WebLink(channel.Url) || !string.IsNullOrEmpty(new Uri(channel.Url).Fragment) ||
                !urls.Add(channel.Url) || !names.Add(channel.Name)) return false;
        }
        return true;
    }

    internal static readonly string PathName = Path.Combine(NewsReader.Folder, "interests.json");

    internal static Interests Load(string path, out string raw, out bool invalid)
    {
        invalid = false;
        raw = null;
        try
        {
            raw = TodayFiles.Read(path, 32768);
            if (raw == null) return new Interests();
            var value = new JavaScriptSerializer().Deserialize<Interests>(raw);
            if (value != null && value.Valid()) return value;
        }
        catch { }
        invalid = true;
        return new Interests { Selected = new Topic[0] };
    }
}
