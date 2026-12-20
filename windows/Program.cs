using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Text.Json;
using Microsoft.Windows.Widgets.Providers;

// Activation comes through Windows' documented --widget-call protocol. No
// command, URL, file path or other action is ever taken from activation data.
internal static class Program
{
    const string Key = @"Local\DeskWidgets.Today.v1.";
    const string Prefix = "--widget-call=";

    static bool Signal(string name)
    {
        try
        {
            using var evt = EventWaitHandle.OpenExisting(name);
            return evt.Set();
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    static void OpenToday()
    {
        if (Signal("DeskWidgets.Today")) return;
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        foreach (var name in new[] { "DeskWidgets - Hoy.lnk", "DeskWidgets - Today.lnk" })
        {
            var shortcut = Path.Combine(programs, name);
            if (!File.Exists(shortcut)) continue;
            Process.Start(new ProcessStartInfo(shortcut) { UseShellExecute = true });
            break;
        }
    }

    internal static Summary? Read()
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting(Key + "Summary", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            int start = view.ReadInt32(0);
            if (start == 0 || (start & 1) != 0) return null;
            Thread.MemoryBarrier();
            int length = view.ReadInt32(4);
            if (length <= 0 || length > 32760 || length + 8 > view.Capacity) return null;
            var bytes = new byte[length];
            view.ReadArray(8, bytes, 0, bytes.Length);
            Thread.MemoryBarrier();
            if (view.ReadInt32(0) != start) return null;
            var result = JsonSerializer.Deserialize<Summary>(bytes);
            if (result == null || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - result.Timestamp) > 60) return null;
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or OverflowException) { return null; }
    }

    internal static Summary? Request()
    {
        if (!Signal(Key + "Request")) return null;
        for (int i = 0; i < 10; i++)
        {
            var data = Read();
            if (data != null) return data;
            Thread.Sleep(60);
        }
        return null;
    }

    internal static Call? Parse(string arg)
    {
        if (!arg.StartsWith(Prefix, StringComparison.Ordinal) || arg.Length > 16384) return null;
        string encoded = arg.Substring(Prefix.Length).Replace('-', '+').Replace('_', '/');
        try { return JsonSerializer.Deserialize<Call>(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '='))); }
        catch (Exception ex) when (ex is FormatException or JsonException) { return null; }
    }

    [MTAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) { OpenToday(); return 0; }
            if (args.Length != 1) return 1;
            var call = Parse(args[0]);
            if (call == null) return 1;
            if (call.WidgetCall is "DeleteWidget" or "Deactivate") return 0;
            if (call.WidgetCall == "OnActionInvoked" && call.Args?.Verb == "open-today") { OpenToday(); return 0; }
            if (call.WidgetCall is not ("CreateWidget" or "Activate" or "OnWidgetContextChanged" or "OnActionInvoked")) return 1;

            var manager = WidgetManager.GetDefault();
            if (manager == null) return 2; // The OS has not made this app a provider.
            var updates = new Dictionary<string, Card>();
            var snapshot = Request();
            // The first CreateWidget may precede enumeration in GetWidgetInfos.
            if ((call.WidgetContext ?? call.Args?.WidgetContext) is { } ctx && !string.IsNullOrEmpty(ctx.Id)
                && (ctx.DefinitionId ?? ctx.DefinitionName) is { } kind && Cards.Known(kind))
                Update(manager, updates, ctx.Id, kind, ctx.Size, snapshot);

            using var notifier = new EventWaitHandle(false, EventResetMode.AutoReset, Key + "Update");
            using var primary = new Mutex(true, Key + "Provider", out var owns);
            if (!owns) { notifier.Set(); return 0; }
            // One short-lived worker for all visible cards, including while
            // Windows is creating or resizing a second card.
            int idle = 0;
            for (;;)
            {
                bool active = false;
                var infos = manager.GetWidgetInfos() ?? Array.Empty<WidgetInfo>();
                foreach (var info in infos)
                {
                    var context = info.WidgetContext;
                    if (!Cards.Known(context.DefinitionId)) continue;
                    active |= context.IsActive;
                    Update(manager, updates, context.Id, context.DefinitionId, context.Size.ToString(), snapshot);
                }
                idle = active ? 0 : idle + 1;
                if (idle >= 2) return 0;
                notifier.WaitOne(active ? 10000 : 1300);
                snapshot = Request();
            }
        }
        catch (Exception ex)
        {
            // Diagnostics must not log activation payloads or the actual cards.
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskWidgets");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "provider-error.txt"),
                    $"{DateTime.UtcNow:O} {ex.GetType().Name} 0x{ex.HResult:X8}");
            }
            catch { }
            return 1;
        }
    }

    static void Update(WidgetManager manager, Dictionary<string, Card> sent, string id, string kind, string size, Summary? data)
    {
        var card = Cards.Build(kind, size, data);
        if (sent.TryGetValue(id, out var previous) && previous == card) return;
        manager.UpdateWidget(new WidgetUpdateRequestOptions(id) { Template = card.Template, Data = card.Data });
        sent[id] = card;
    }
}

internal record Call(string WidgetCall, CallContext? WidgetContext, ActionArgs? Args);
internal record CallContext(string Id, string? DefinitionId, string Size, string? DefinitionName);
internal record ActionArgs(string? Verb, CallContext? WidgetContext);
internal record Box(string Name, string Count);
internal record Agent(string Name, int Active, int Waiting, int Done);
internal record News(string Topic, string Title, string Source, string Age);
internal record Summary(bool Spanish, long Timestamp, Box[] Mail, bool WorkReady, Agent[] Agents, bool Enabled, News[] Headlines);
