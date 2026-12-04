namespace Biblioteca.Models;

// Î5 · M3: o recomandare returnată de API; Fallback = true când vine din regula de rezervă (cold start)
public record RecommendationDto(int BookId, string Title, float Score, bool Fallback);
