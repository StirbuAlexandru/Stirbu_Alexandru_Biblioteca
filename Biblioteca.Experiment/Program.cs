// Biblioteca.Experiment · Proiect: RAG clasic vs. RAG agentic – cât de ancorate sunt răspunsurile?
// 1 = Rulează: cele 10 întrebări × C1, C2, C3 prin /api/ask → results/raspunsuri.json
// 2 = Notează: pentru fiecare răspuns, verifici fragmentele și dai 1 / 0,5 / 0 → results/note.json
// 3 = Rezultate: groundedness pe configurație → tabel pentru RAPORT.md + results/rezultate.json
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.InputEncoding = System.Text.Encoding.UTF8;

const string Api = "http://localhost:5202/api/ask";   // aplicația Biblioteca (profilul http sau https)
var configs = new[]
{
    new Config("C1", "clasic", 3, "RAG clasic, top-3 (referința)"),
    new Config("C2", "clasic", 5, "RAG clasic, top-5"),
    new Config("C3", "agentic", 3, "RAG agentic (modelul caută singur)")
};
var json = new JsonSerializerOptions { WriteIndented = true, PropertyNameCaseInsensitive = true };
Directory.CreateDirectory("results");

Console.Write("1 Rulează · 2 Notează · 3 Rezultate > ");
switch (Console.ReadLine())
{
    case "1": await Ruleaza(); break;
    case "2": Noteaza(); break;
    default: Rezultate(); break;
}

// 1 · rulează toate întrebările prin cele 3 configurații și salvează răspunsurile
async Task Ruleaza()
{
    var questions = JsonSerializer.Deserialize<List<EvalItem>>(File.ReadAllText("eval_proiect.json"), json)!;
    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
    var answers = new List<Answer>();

    foreach (var c in configs)
        foreach (var (q, i) in questions.Select((q, i) => (q, i + 1)))
        {
            var url = $"{Api}?q={Uri.EscapeDataString(q.Question)}&mode={c.Mode}&top={c.Top}";
            var r = (await http.GetFromJsonAsync<AskResult>(url, json))!;
            answers.Add(new Answer(c.Id, i, q.Question, q.Expected, r.Answer, r.Sources, r.ToolCalls, r.Ms));
            Console.WriteLine($"{c.Id} · {i,2}/{questions.Count} · {r.Ms,6} ms · {r.Answer.Replace('\n', ' ')}");
        }

    File.WriteAllText("results/raspunsuri.json", JsonSerializer.Serialize(answers, json));
    Console.WriteLine($"\n{answers.Count} răspunsuri salvate în {Path.GetFullPath("results/raspunsuri.json")}");
}

// 2 · notarea manuală (groundedness verificat de tine); se poate întrerupe și relua
void Noteaza()
{
    var answers = JsonSerializer.Deserialize<List<Answer>>(File.ReadAllText("results/raspunsuri.json"), json)!;
    var notes = File.Exists("results/note.json")
        ? JsonSerializer.Deserialize<List<Note>>(File.ReadAllText("results/note.json"), json)!
        : new List<Note>();

    Console.WriteLine("Notă: 1 = tot ce spune apare în fragmente · 0,5 = parțial · 0 = inventat/contrazice · q = ieșire");
    foreach (var a in answers.Where(a => !notes.Any(n => n.Config == a.Config && n.Nr == a.Nr)))
    {
        Console.WriteLine($"\n================ {a.Config} · întrebarea {a.Nr} (secțiunea așteptată: {a.Expected})");
        Console.WriteLine($"ÎNTREBARE: {a.Question}");
        if (a.ToolCalls.Count > 0) Console.WriteLine($"TOOL-URI: {string.Join(" · ", a.ToolCalls)}");
        if (a.Sources.Count == 0) Console.WriteLine("FRAGMENTE: (niciunul)");
        foreach (var s in a.Sources) Console.WriteLine($"  [{s.Score:F3}] {s.Text}");
        Console.WriteLine($"RĂSPUNS: {a.Response}");

        // cerem nota până primim 1, 0,5 sau 0; un Enter gol (apăsat din greșeală) nu mai oprește notarea
        double score;
        while (true)
        {
            Console.Write("Nota (1 / 0,5 / 0, q = ieșire): ");
            var t = Console.ReadLine()?.Trim().Replace(',', '.');
            if (t is null || t.Equals("q", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"\nNote salvate: {notes.Count} din {answers.Count}.");
                return;
            }
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out score) && score is 0 or 0.5 or 1)
                break;
            Console.WriteLine("Scrie 1, 0,5 sau 0.");
        }
        Console.Write("Comentariu scurt (opțional): ");
        notes.Add(new Note(a.Config, a.Nr, score, Console.ReadLine() ?? ""));
        File.WriteAllText("results/note.json", JsonSerializer.Serialize(notes, json));   // salvăm după fiecare notă
    }
    Console.WriteLine($"\nNote salvate: {notes.Count} din {answers.Count}.");
}

// 3 · groundedness pe configurație = media notelor; plus timpul mediu și câte răspunsuri au fost refuzuri
void Rezultate()
{
    var answers = JsonSerializer.Deserialize<List<Answer>>(File.ReadAllText("results/raspunsuri.json"), json)!;
    var notes = JsonSerializer.Deserialize<List<Note>>(File.ReadAllText("results/note.json"), json)!;

    var rows = configs.Select(c =>
    {
        var a = answers.Where(x => x.Config == c.Id).ToList();
        var n = notes.Where(x => x.Config == c.Id).ToList();
        return new
        {
            c.Id,
            c.Description,
            Notate = n.Count,
            Groundedness = n.Count == 0 ? 0 : Math.Round(n.Average(x => x.Score), 3),
            Ancorate = n.Count(x => x.Score == 1),
            Refuzuri = a.Count(x => x.Response.Contains("nu precizează", StringComparison.OrdinalIgnoreCase)),
            TimpMediuMs = a.Count == 0 ? 0 : (long)a.Average(x => x.Ms)
        };
    }).ToList();

    Console.WriteLine("\n| Config | Descriere | Groundedness | Răspunsuri complet ancorate | Refuzuri („nu precizează”) | Timp mediu (ms) |");
    Console.WriteLine("|---|---|---|---|---|---|");
    foreach (var r in rows)
        Console.WriteLine($"| {r.Id} | {r.Description} | {r.Groundedness:0.00} | {r.Ancorate}/{r.Notate} | {r.Refuzuri} | {r.TimpMediuMs} |");

    File.WriteAllText("results/rezultate.json", JsonSerializer.Serialize(rows, json));
    Console.WriteLine($"\nRezultatele au fost scrise în {Path.GetFullPath("results/rezultate.json")}");
}

record Config(string Id, string Mode, int Top, string Description);
record EvalItem(string Question, string? Source, string Expected);
record AskSource(string Title, string Text, double Score);
record AskResult(string Mode, int Top, string Question, string Answer, List<AskSource> Sources, List<string> ToolCalls, long Ms);
record Answer(string Config, int Nr, string Question, string Expected, string Response,
              List<AskSource> Sources, List<string> ToolCalls, long Ms);
record Note(string Config, int Nr, double Score, string Comment);