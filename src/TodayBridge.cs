using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

// A short-lived snapshot for the optional Windows 11 provider. No HTTP listener,
// file export, account paths, browser handles or credentials cross this boundary.
sealed class TodayBridge : IDisposable
{
    const int Capacity = 32768;
    MemoryMappedFile map;
    MemoryMappedViewAccessor view;
    EventWaitHandle request;
    RegisteredWaitHandle subscription;
    const string Key = @"Local\DeskWidgets.Today.v1.";
    ulong expires;
    int serial;
    bool disposed;

    public bool Active { get { return expires > Native.GetTickCount64(); } }

    public void Start(SynchronizationContext ui, Action onRequest)
    {
        try
        {
            request = new EventWaitHandle(false, EventResetMode.AutoReset, Key + "Request");
            subscription = ThreadPool.RegisterWaitForSingleObject(request, (o, timeout) =>
            {
                try
                {
                    ui.Post(_ =>
                    {
                        if (disposed) return;
                        expires = Native.GetTickCount64() + 45000UL;
                        onRequest();
                    }, null);
                }
                catch (InvalidOperationException) { }
            }, null, -1, false);
        }
        catch (UnauthorizedAccessException) { }
        catch (WaitHandleCannotBeOpenedException) { }
    }

    internal static string Describe(TodayController model)
    {
        var summary = new
        {
            Spanish = L.Es,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Mail = model.Mail.Take(4).Select(m => new {
                Name = m.Account.Name.Contains("@") ? (m.Account.Type == "gmail" ? "Gmail" : "IMAP") : m.Account.Name,
                Count = m.Count
            }).ToArray(),
            model.WorkReady,
            Agents = new[] { "Codex", "Claude" }.Select(agent => new {
                Name = agent,
                Active = model.Work.Count(w => w.Agent == agent && w.State == WorkState.Running),
                Waiting = model.Work.Count(w => w.Agent == agent && w.State == WorkState.Waiting),
                Done = model.Work.Count(w => w.Agent == agent && w.State == WorkState.Done)
            }).ToArray(),
            Enabled = model.Headlines,
            Headlines = NewsReader.Select(model.News.Items, Topic.All).Take(6).Select(n => new {
                Topic = TodayText.Label(n.Topic), n.Title, n.Source, Age = TodayText.Ago(n.Published)
            }).ToArray()
        };
        return new JavaScriptSerializer().Serialize(summary);
    }

    public void Publish(TodayController model)
    {
        if (!Active || disposed) { CloseMap(); return; }
        try
        {
            if (map == null)
            {
                var policy = new MemoryMappedFileSecurity();
                using (var user = WindowsIdentity.GetCurrent())
                    policy.AddAccessRule(new AccessRule<MemoryMappedFileRights>(user.User,
                        MemoryMappedFileRights.FullControl, AccessControlType.Allow));
                map = MemoryMappedFile.CreateNew(Key + "Summary", Capacity, MemoryMappedFileAccess.ReadWrite,
                    MemoryMappedFileOptions.None, policy, HandleInheritability.None);
                view = map.CreateViewAccessor();
            }
            var bytes = Encoding.UTF8.GetBytes(Describe(model));
            if (bytes.Length > Capacity - 8) { CloseMap(); return; }
            // Odd = being written. The reader must see the same even number twice.
            view.Write(0, ++serial);
            Thread.MemoryBarrier();
            view.Write(4, bytes.Length);
            view.WriteArray(8, bytes, 0, bytes.Length);
            Thread.MemoryBarrier();
            view.Write(0, ++serial);
        }
        catch { CloseMap(); }
    }

    public void Expire() { if (!Active && map != null) CloseMap(); }

    void CloseMap()
    {
        if (view != null) { view.Dispose(); view = null; }
        if (map != null) { map.Dispose(); map = null; }
    }

    public void Dispose()
    {
        disposed = true;
        if (subscription != null) subscription.Unregister(null);
        if (request != null) request.Dispose();
        CloseMap();
    }
}
