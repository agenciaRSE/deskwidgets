using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// Optional: starts the user's own inbox cleanup script. DeskWidgets holds no mail rules or credentials,
// and only offers the action on a PC where the script exists.
sealed class InboxCleanup
{
    internal static readonly string Script = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        @".claude\skills\limpiar-bandeja\scripts\limpiar.ps1");

    public string estado { get; set; }
    public string mensaje { get; set; }
    internal bool Active { get { return estado == "lanzada" || estado == "en_marcha"; } }

    internal static InboxCleanup Parse(string output)
    {
        var result = new JavaScriptSerializer { MaxJsonLength = 8192 }.Deserialize<InboxCleanup>((output ?? "").Trim());
        if (result == null || string.IsNullOrEmpty(result.estado)) throw new InvalidDataException();
        result.mensaje = TodayText.Clean(result.mensaje, 200);
        return result;
    }

    internal static InboxCleanup Run(string script)
    {
        var start = new ProcessStartInfo {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script + "\" -Json",
            WorkingDirectory = Path.GetDirectoryName(script), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
        };
        using (var proc = Process.Start(start))
        {
            var response = proc.StandardOutput.ReadToEndAsync();
            proc.BeginErrorReadLine();
            // The script limits each of its two requests to one minute.
            if (!proc.WaitForExit(135000) || !response.Wait(1500))
            {
                try { proc.Kill(); } catch { }
                throw new IOException();
            }
            return Parse(response.Result);
        }
    }
}
