using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Biblioteca.Data;
using Biblioteca.Api;
using Microsoft.Extensions.ML;
using Biblioteca.Models;
using Scalar.AspNetCore;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Biblioteca.Services;
using Biblioteca.Rag;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<LibraryContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("LibraryContext") ?? throw new InvalidOperationException("Connection string 'LibraryContext' not found.")));

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddValidation();   // validare automată pentru Minimal API
builder.Services.AddOpenApi();      // documentul OpenAPI: /openapi/v1.json

// Î3 · Misiunea 3: clientul de chat către modelul local din Ollama
// Ollama ascultă local, pe portul 11434; numele modelului este cel din ollama list
IChatClient chat = new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2");
builder.Services.AddChatClient(chat);

builder.Services
    .AddPredictionEnginePool<BookRating, BookRatingPrediction>()
    .FromFile(modelName: "BookRecommender",
              filePath: "MLModels/BookRecommender.zip",
              watchForChanges: true);

// Î5 · M4: al doilea pool, pentru modelul care sugerează genul
builder.Services.AddPredictionEnginePool<BookText, GenrePrediction>()
    .FromFile(modelName: "GenreClassifier",
              filePath: "MLModels/GenreClassifier.zip", watchForChanges: true);

// Î5 · M2: serviciul care reantrenează modelul de recomandare din baza de date
builder.Services.AddScoped<RecommenderTrainer>();

// Î6 · M2: serviciul gRPC și logica de recomandare comună (folosită de REST și de gRPC)
builder.Services.AddGrpc();
builder.Services.AddScoped<RecommendationService>();

// Î7 · M1: Biblioteca devine server MCP (tool-urile din Mcp/LibraryTools.cs)
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// Î8 · M2: modelul de embeddings (Misiunea 3 · Partea C: "nomic-embed-text") și indexul RAG
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
    new OllamaApiClient(new Uri("http://localhost:11434"), "embeddinggemma"));
builder.Services.AddSingleton<DocumentIndex>();


// Proiect · RAG clasic vs. agentic: serviciul de întrebări (folosit de /api/ask și de pagina „Întreabă”)
builder.Services.AddScoped<AskService>();

var app = builder.Build();

app.MapLibraryApi();   // Î3 · Minimal API: /api/v2/books


// Proiect · /api/ask?q=...&mode=clasic|agentic&top=3 → răspunsul, fragmentele folosite și timpul
app.MapGet("/api/ask", async (string q, string? mode, int? top, AskService ask, CancellationToken ct) =>
        Results.Ok(await ask.AskAsync(q, mode ?? "clasic", Math.Clamp(top ?? 3, 1, 8), ct)))
    .WithTags("Întreabă");

app.MapGrpcService<RecommenderGrpcService>();

app.MapMcp("/mcp");   // Î7 · M1: endpoint-ul MCP   // Î6 · gRPC: serviciul Recommender din Protos/recommender.proto

// Î3 · Misiunea 3: două endpoint-uri care folosesc LLM-ul local
app.MapPost("/api/v2/books/{id:int}/pitch", async (int id, LibraryContext db, IChatClient ai) =>
{
    var b = await db.Book.Include(x => x.Author).Include(x => x.Genre)
                         .FirstOrDefaultAsync(x => x.ID == id);
    if (b is null) return Results.NotFound();

    List<ChatMessage> messages =
    [
        new(ChatRole.System, "Ești bibliotecar. Răspunde în română, în cel mult 2 propoziții."),
        new(ChatRole.User, $"Recomandă „{b.Title}” de {b.Author?.FullName} " +
                           $"({b.Genre?.Name}). Descriere: {b.Description}")
    ];
    ChatResponse r = await ai.GetResponseAsync(messages);
    return Results.Ok(new { b.Title, Pitch = r.Text });
});

app.MapGet("/api/v2/ask", async (string q, IChatClient ai) =>
    (await ai.GetResponseAsync(q)).Text);

// Î5 · M3 / Î6 · M2: recomandări pentru un cititor, cu regulă de rezervă pentru cold start.
// Logica este în RecommendationService, folosită de acest endpoint REST și de serviciul gRPC.
// Regula de rezervă păstrată la Î5: R3 = cea mai mare medie, cu minimum N = 20 evaluări
// (R1 = cele mai multe evaluări și R2 = cea mai mare medie fără prag au fost testate și respinse).
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, RecommendationService recs) =>
        TypedResults.Ok((await recs.RecommendAsync(id, top ?? 5))
            .Select(r => new RecommendationDto(r.BookId, r.Title, r.Score, r.Fallback))
            .ToList()))
.WithTags("Recomandări");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();               // /openapi/v1.json
    app.MapScalarApiReference();    // /scalar
}

// Aplică migrările și inițializează baza de date cu datele din LibrarySeed
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    db.Database.Migrate();          // aplică migrările (înlocuiește Update-Database)
    LibrarySeed.Seed(db);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

// Ruta convențională "start": /start -> Home/Index (definită înaintea rutei default)
app.MapControllerRoute(
    name: "start",
    pattern: "start",
    defaults: new { controller = "Home", action = "Index" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


// Î8 · M2: construim indexul RAG o singură dată, la pornire (regulamentul + descrierile cărților)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    var index = app.Services.GetRequiredService<DocumentIndex>();
    await index.BuildAsync(db, Path.Combine(app.Environment.ContentRootPath, "Docs", "regulament.md"));
}

app.Run();
