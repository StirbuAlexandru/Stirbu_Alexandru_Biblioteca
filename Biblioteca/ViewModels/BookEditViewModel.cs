using System.ComponentModel.DataAnnotations;

namespace Biblioteca.ViewModels;

// Doar câmpurile pe care formularul Edit are voie să le modifice.
// IsFeatured, Orders, Publishers lipsesc intenționat: nu pot fi completate prin model binding.
// Year și Description sunt incluse ca să rămână editabile și să nu se piardă la salvare.
public class BookEditViewModel
{
    public int ID { get; set; }

    [Required, StringLength(200)]
    public string Title { get; set; } = "";

    [Range(1450, 2100)]
    public int Year { get; set; }

    [Range(1.0, 10000.0)]
    public decimal Price { get; set; }

    public string? Description { get; set; }
    public int? AuthorID { get; set; }
    public int? GenreID { get; set; }
}
