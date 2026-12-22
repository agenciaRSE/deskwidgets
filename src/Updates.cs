using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

[assembly: System.Reflection.AssemblyVersion("1.10.0.0")]

static class Updates
{
    const string Api = "https://api.github.com/repos/agenciaRSE/deskwidgets/releases/latest";
    const string Download = "https://github.com/agenciaRSE/deskwidgets/releases/download/";
    const string AssetName = "DeskWidgets.dll";
    const int MaxSize = 8 * 1024 * 1024;
    public static readonly Version Current = typeof(Updates).Assembly.GetName().Version;
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "DeskWidgets");
    static readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    static bool checking;
    static int generation;
    static SynchronizationContext ui;
    static Action restart;
    static Action<string> log;

    public static bool Installed
    {
        get { return string.Equals(AppDomain.CurrentDomain.GetData("DeskWidgets.Home") as string,
            Folder, StringComparison.OrdinalIgnoreCase); }
    }

    public static bool Enabled { get { return Installed && Settings.Bool("updates.auto", false); } }

    public static void Start(SynchronizationContext context, Action onRestart, Action<string> onError)
    {
        if (!Installed) return;
        ui = context;
        restart = onRestart;
        log = onError;
        timer.Tick += (s, e) => Check();
        Schedule();
    }

    public static void Toggle()
    {
        if (!Installed) return;
        Settings.SetBool("updates.auto", !Enabled);
        Settings.Save();
        Schedule();
    }

    static void Schedule()
    {
        generation++;
        timer.Stop();
        if (!Enabled) return;
        timer.Interval = 30000;
        timer.Start();
    }

    // Only the fixed public release endpoint and the official asset are eligible.
    public sealed class Release
    {
        public string tag_name { get; set; }
        public bool prerelease { get; set; }
        public bool draft { get; set; }
        public Asset[] assets { get; set; }
    }

    public sealed class Asset
    {
        public string name { get; set; }
        public string digest { get; set; }
        public int size { get; set; }
    }

    internal static Version Candidate(Release release, Version current)
    {
        Version version;
        if (release == null || release.draft || release.prerelease ||
            !Regex.IsMatch(release.tag_name ?? "", @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(release.tag_name.Substring(1) + ".0", out version) || version <= current)
            return null;
        return version;
    }

    static byte[] Fetch(string url, int limit)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "DeskWidgets/" + Current.ToString(3);
        request.Timeout = request.ReadWriteTimeout = 20000;
        request.MaximumAutomaticRedirections = 4;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var input = response.GetResponseStream())
        using (var output = new MemoryStream())
        {
            if (response.ResponseUri.Scheme != "https" || response.ContentLength > limit)
                throw new InvalidDataException("Unexpected release response");
            byte[] buffer = new byte[16384];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > limit) throw new InvalidDataException("Download too large");
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }
    }

    internal static void Verify(byte[] data, Asset asset)
    {
        using (var hash = SHA256.Create())
        {
            string digest = "sha256:" + BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            if (data.Length != asset.size || data.Length == 0 || data.Length > MaxSize || digest != asset.digest)
                throw new InvalidDataException("Release checksum or size mismatch");
        }
    }

    internal static void Replace(string folder, byte[] data, Asset asset, Version version)
    {
        Verify(data, asset);
        string file = Path.Combine(folder, AssetName);
        string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temp, data);
            var info = System.Reflection.AssemblyName.GetAssemblyName(temp);
            if (info.Name != "DeskWidgets" || info.Version != version)
                throw new InvalidDataException("Wrong application or version");
            File.Replace(temp, file, file + ".previous");
        }
        finally { File.Delete(temp); }
    }

    static void Check()
    {
        timer.Interval = 3600000;
        if (checking || !Enabled) return;
        checking = true;
        int ticket = generation;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var json = System.Text.Encoding.UTF8.GetString(Fetch(Api, 1024 * 1024));
                var release = new JavaScriptSerializer().Deserialize<Release>(json);
                Version version = Candidate(release, Current);
                if (version == null) return;
                string failed = Path.Combine(Folder, "failed.version");
                if (File.Exists(failed) && File.ReadAllText(failed).Trim() == version.ToString()) return;
                var asset = Array.Find(release.assets ?? new Asset[0], a => a.name == AssetName);
                if (asset == null || asset.size <= 0 || asset.size > MaxSize || string.IsNullOrEmpty(asset.digest))
                    throw new InvalidDataException("Missing release asset or digest");
                var data = Fetch(Download + release.tag_name + "/" + AssetName, asset.size);
                ui.Post(state =>
                {
                    if (ticket != generation || !Enabled) return;
                    // Defer while the user is in a dialog, the advisor or a memory panel.
                    foreach (System.Windows.Forms.Form f in System.Windows.Forms.Application.OpenForms)
                        if (f.Visible && (!(f is Widget) || !f.Enabled)) return;
                    try
                    {
                        Replace(Folder, data, asset, version);
                        timer.Stop();
                        restart();
                    }
                    catch (Exception ex) { log("Update install: " + ex.Message); }
                }, null);
            }
            catch (Exception ex) { log("Update check: " + ex.Message); }
            finally { ui.Post(state => checking = false, null); }
        });
    }
}
