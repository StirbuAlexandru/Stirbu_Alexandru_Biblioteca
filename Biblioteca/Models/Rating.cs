using System.ComponentModel.DataAnnotations;

namespace Biblioteca.Models;

// Î5 · M1: o evaluare (1–5 stele) dată de un cititor unei cărți
public class Rating
{
    public int ID { get; set; }
    public int ReaderId { get; set; }          // cititorul din book-ratings.csv
    public int BookID { get; set; }
    public Book Book { get; set; } = null!;
    [Range(1, 5)]
    public int Stars { get; set; }
    public DateTime CreatedAt { get; set; }
}
