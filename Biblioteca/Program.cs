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

var app = builder.Build();

app.MapLibraryApi();   // Î3 · Minimal API: /api/v2/books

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

// Î5 · M3: recomandări pentru un cititor, cu regulă de rezervă pentru cold start
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, LibraryContext db,
           PredictionEnginePool<BookRating, BookRatingPrediction> pool) =>
{
    var n = Math.Clamp(top ?? 5, 1, 20);

    var rated = await db.Rating.Where(r => r.ReaderId == id)
                               .Select(r => r.BookID).ToListAsync();
    var candidates = await db.Book.AsNoTracking()
        .Where(b => !rated.Contains(b.ID))
        .Select(b => new { b.ID, b.Title }).ToListAsync();

    var recs = candidates
        .Select(b => new RecommendationDto(b.ID, b.Title,
            pool.Predict("BookRecommender",
                new BookRating { UserId = id, BookId = b.ID }).Score, false))
        .Where(r => !float.IsNaN(r.Score))
        .OrderByDescending(r => r.Score)
        .Take(n).ToList();

    if (recs.Count == 0)        // cold start: modelul nu știe nimic despre acest cititor
    {
        // Regulile testate (vezi fișa): R1 = cele mai multe evaluări,
        // R2 = cea mai mare medie fără prag, R3 = cea mai mare medie cu minimum N evaluări.
        // Păstrăm R3 cu N = 20: o medie mare are sens doar dacă vine de la destui cititori.
        const string rule = "R3";
        const int minRatings = 20;

        var stats = db.Rating
            .Where(r => !rated.Contains(r.BookID))
            .GroupBy(r => new { r.BookID, r.Book.Title })
            .Select(g => new { g.Key.BookID, g.Key.Title, Count = g.Count(), Avg = g.Average(r => (double)r.Stars) });

        var ordered = rule switch
        {
            "R1" => stats.OrderByDescending(s => s.Count).ThenByDescending(s => s.Avg),
            "R2" => stats.OrderByDescending(s => s.Avg).ThenByDescending(s => s.Count),
            _    => stats.Where(s => s.Count >= minRatings)
                         .OrderByDescending(s => s.Avg).ThenByDescending(s => s.Count)
        };

        recs = (await ordered.Take(n).ToListAsync())
            .Select(s => new RecommendationDto(s.BookID, s.Title, (float)s.Avg, true))
            .ToList();
    }

    return TypedResults.Ok(recs);
})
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


app.Run();
