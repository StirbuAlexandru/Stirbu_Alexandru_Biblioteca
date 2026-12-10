using Microsoft.AspNetCore.Mvc;
using Biblioteca.Services;

namespace Biblioteca.Controllers;

// Proiect · pagina „Întreabă”: comutator clasic / agentic.
// Varianta implicită = câștigătoarea experimentului (C2: RAG clasic, top-5).
public class AskController(AskService ask) : Controller
{
    public const string DefaultMode = "clasic";
    public const int DefaultTop = 5;

    [HttpGet]
    public IActionResult Index() =>
        View(new AskPage("", DefaultMode, DefaultTop, null));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(string question, string mode = DefaultMode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(question))
            return View(new AskPage("", mode, DefaultTop, null));
        var result = await ask.AskAsync(question, mode, DefaultTop, ct);
        return View(new AskPage(question, mode, DefaultTop, result));
    }
}

public record AskPage(string Question, string Mode, int Top, AskResult? Result);