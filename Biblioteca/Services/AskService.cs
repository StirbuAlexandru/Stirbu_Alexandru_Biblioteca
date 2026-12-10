using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.AI;
using Biblioteca.Rag;

namespace Biblioteca.Services;

// Proiect · RAG clasic vs. RAG agentic
// Un fragment folosit pentru răspuns (din regulament) și scorul lui de similaritate
public record AskSource(string Title, string Text, double Score);

// Rezultatul unei întrebări: răspunsul, fragmentele pe care s-a sprijinit și urma tool-urilor (la agentic)
public record AskResult(string Mode, int Top, string Question, string Answer,
                        List<AskSource> Sources, List<string> ToolCalls, long Ms);

public class AskService(DocumentIndex index, IChatClient chat)
{
    private const string Reguli =
        "Ești asistentul Bibliotecii FSEGA. Răspunzi în limba română, scurt (1–3 propoziții). " +
        "Răspunzi DOAR pe baza fragmentelor din regulament pe care le primești și menționezi secțiunea. " +
        "Dacă fragmentele nu conțin răspunsul, spui: „Regulamentul nu precizează.” Nu inventa nimic.";

    public Task<AskResult> AskAsync(string question, string mode, int top, CancellationToken ct = default) =>
        mode == "agentic" ? AgenticAsync(question, top, ct) : ClassicAsync(question, top, ct);

    // C1 / C2 · RAG clasic: codul alege fragmentele (top-k), modelul doar formulează răspunsul
    private async Task<AskResult> ClassicAsync(string question, int top, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var hits = await index.SearchAsync(question, top, "regulament", ct);
        var context = string.Join("\n\n", hits.Select((h, i) => $"[{i + 1}] {h.Text}"));

        List<ChatMessage> messages =
        [
            new(ChatRole.System, Reguli),
            new(ChatRole.User, $"Fragmente din regulament:\n{context}\n\nÎntrebare: {question}")
        ];
        var r = await chat.GetResponseAsync(messages, new ChatOptions { Temperature = 0 }, ct);

        return new AskResult("clasic", top, question, r.Text,
            hits.Select(h => new AskSource(h.Title, h.Text, h.Score)).ToList(), [], sw.ElapsedMilliseconds);
    }

    // C3 · RAG agentic: modelul primește tool-ul de căutare și decide singur când și ce caută
    private async Task<AskResult> AgenticAsync(string question, int top, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var sources = new List<AskSource>();
        var calls = new List<string>();

        var search = AIFunctionFactory.Create(
            async ([Description("Ce cauți, în cuvintele tale.")] string query,
                   [Description("Câte fragmente (1–8). Implicit 3.")] int top = 3) =>
            {
                calls.Add($"search_regulament(query={query}, top={top})");
                var hits = await index.SearchAsync(query, Math.Clamp(top, 1, 8), "regulament", ct);
                foreach (var h in hits.Where(h => sources.All(s => s.Title != h.Title)))
                    sources.Add(new AskSource(h.Title, h.Text, h.Score));
                return hits;
            },
            "search_regulament",
            "Caută după sens în regulamentul Bibliotecii (împrumut, permis, termene, penalități, program, sala de lectură). " +
            "Întoarce fragmentele cele mai apropiate de întrebare, cu titlul secțiunii și scorul.");

        var agent = new ChatClientBuilder(chat).UseFunctionInvocation().Build();
        List<ChatMessage> messages =
        [
            new(ChatRole.System, Reguli + " Pentru orice întrebare despre reguli folosește întâi tool-ul search_regulament."),
            new(ChatRole.User, question)
        ];
        var r = await agent.GetResponseAsync(messages, new ChatOptions { Tools = [search], Temperature = 0 }, ct);

        return new AskResult("agentic", top, question, r.Text, sources, calls, sw.ElapsedMilliseconds);
    }
}