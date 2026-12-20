using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class ProviderTests
{
    static int checks;
    static void Check(bool success, string message)
    {
        checks++;
        if (!success) throw new InvalidOperationException(message);
    }

    static void Validate(Card card, string id, bool live)
    {
        var template = JsonDocument.Parse(card.Template).RootElement;
        var data = JsonDocument.Parse(card.Data).RootElement;
        Check(template.GetProperty("type").GetString() == "AdaptiveCard", id);
        Check(template.GetProperty("body")[0].GetProperty("$when").GetString()!.Contains("$host.isUserContextAuthenticated"), "Lock screen condition");
        Check(!card.Template.Contains("Example agency") && !card.Template.Contains("![") && !card.Data.Contains("!["), "Template separation");
        foreach (Match m in Regex.Matches(template.ToString(), @"\$\{(line\d+)\}"))
            Check(data.GetProperty(m.Groups[1].Value).ValueKind == JsonValueKind.String, "Missing binding");
        Check(!card.Template.Contains("http") && !card.Template.Contains("Action.OpenUrl") && card.Template.Contains("open-today"), "Only local action");
        if (live) Check(!card.Data.Contains("@"), "No address in card");
    }

    public static int Main(string[] args)
    {
        if (args is ["--preview", var folder])
        {
            Directory.CreateDirectory(folder);
            foreach (bool es in new[] { true, false })
            {
                var sample = new Summary(es, new DateTimeOffset(new DateTime(2026, 1, 23, 9, 41, 0, DateTimeKind.Local)).ToUnixTimeSeconds(),
                    [new Box(es ? "Estudio Norte" : "North Studio", "12"), new Box("Personal", "2")],
                    true, [new Agent("Codex", 2, 1, 4), new Agent("Claude", 1, 0, 3)], true, [
                        new News(es ? "IA" : "AI", es ? "Un modelo de voz que funciona en el propio dispositivo" :
                            "A speech model that runs on your own device", "Hugging Face", "14 min"),
                        new News("Web", es ? "Nuevas funciones de CSS para crear formularios accesibles" :
                            "New CSS tools for building accessible forms", "web.dev", "35 min"),
                        new News("SEO", es ? "Cómo medir el impacto de una actualización del buscador" :
                            "How to measure the impact of an update to search", "Search Central", "1 h"),
                        new News("GEO", es ? "Qué páginas citan los asistentes al comparar productos" :
                            "Which sources assistants cite for product comparisons", "Search Engine Land", "2 h")
                    ]);
                foreach (string id in new[] { "TodayMail", "TodaySessions", "TodayNews" })
                foreach (string size in new[] { "Medium", "Large" })
                {
                    var sampleCard = Cards.Build(id, size, sample);
                    var file = Path.Combine(folder, (es ? "es" : "en") + "-" + size + "-" + id + ".json");
                    File.WriteAllText(file, JsonSerializer.Serialize(sampleCard));
                }
            }
        }
        bool live = args.Contains("--live");
        var news = Enumerable.Range(1, 6).Select(i => new News("SEO", "News " + i + " ![link](anything)", "Demo", "1 h")).ToArray();
        var example = new Summary(true, 0, [new Box("Example agency", "104"), new Box("Example", "—")], true,
            [new Agent("Codex", 1, 2, 0), new Agent("Claude", 1, 0, 3)], true, news);
        Summary? actual = null;
        if (live)
        {
            actual = Program.Request();
            Check(actual != null, "Launch DeskWidgets and open Today once");
            for (int i = 0; i < 10 && actual!.Headlines.Length == 0; i++)
            {
                Thread.Sleep(500);
                actual = Program.Request();
            }
            Check(actual != null && actual.Agents.Length == 2, "Desktop handshake");
            Console.WriteLine("Live bridge: {0} inboxes, {1} reading(s), {2} session sources, {3} headlines",
                actual!.Mail.Length, actual.Mail.Count(m => m.Count != "—"), actual.Agents.Length, actual.Headlines.Length);
        }
        foreach (string id in new[] { "TodayMail", "TodaySessions", "TodayNews" })
        {
            Check(Cards.Known(id), "Definition");
            foreach (string size in new[] { "Medium", "Large" })
            {
                foreach (var model in new Summary?[] { null, example, example with { Spanish = false },
                    example with { Mail = [], Headlines = [], WorkReady = false }, example with { Enabled = false } })
                    Validate(Cards.Build(id, size, model), id, false);
                if (live) Validate(Cards.Build(id, size, actual), id, id == "TodayMail");
            }
        }
        Check(Program.Parse("other") == null && Program.Parse("--widget-call=!") == null, "Reject malformed activation");
        var request = new { WidgetCall = "OnActionInvoked", Args = new { Verb = "open-today" }, WidgetContext = new { Id = "123", DefinitionId = "TodayMail", Size = "Medium" } };
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))).Replace('+','-').Replace('/','_').TrimEnd('=');
        var call = Program.Parse("--widget-call=" + encoded);
        Check(call?.Args?.Verb == "open-today" && call?.WidgetContext?.Id == "123", "Activation round-trip");
        Console.WriteLine("OK - {0} Windows card checks", checks);
        return 0;
    }
}
