using System;
using System.Globalization;
using System.Runtime.InteropServices;

// Interface language: Spanish when Windows is shown in Spanish, Catalan, Galician or Basque, English otherwise
// (the same rule as the Token Usage app). "lang=en" or "lang=es" in settings.ini overrides it.
// Both texts sit together at the point of use: L.T("English", "Español"). Numbers follow the regional format of Windows.
static class L
{
    [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();

    public static bool Es;

    // Called once at startup, after Settings.Load and before any window exists.
    public static void Init()
    {
        string lang = (Settings.Get("lang") ?? "").Trim().ToLowerInvariant();
        if (lang != "en" && lang != "es")
            try { lang = CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).TwoLetterISOLanguageName; } catch { lang = "en"; }
        Es = lang == "es" || lang == "ca" || lang == "gl" || lang == "eu";
    }

    public static string T(string en, string es) { return Es ? es : en; }

    // "82 %" in Spanish, "82%" in English.
    public static string Pct(double v) { return v.ToString("0") + (Es ? " %" : "%"); }

    // Short time: 24 h in Spanish, the regional format of Windows in English (4:59 PM or 16:59).
    public static string Time(DateTime t) { return Es ? t.ToString("HH:mm") : t.ToString("t"); }

    public static string Day(DateTime t) { return t.ToString("ddd", CultureInfo.GetCultureInfo(Es ? "es-ES" : "en-US")); }
}
