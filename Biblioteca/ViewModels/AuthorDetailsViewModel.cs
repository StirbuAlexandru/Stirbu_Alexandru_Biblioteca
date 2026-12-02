namespace Biblioteca.ViewModels;

public record AuthorBookRow(int ID, string Title, string Genre, decimal Price, int Orders);

public class AuthorDetailsViewModel
{
    public int ID { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string FullName => $"{FirstName} {LastName}";

    public List<AuthorBookRow> Books { get; set; } = [];

    // numărul total de comenzi pentru toate cărțile autorului
    public int TotalOrders { get; set; }

    // [V4] B2: anul primei și al ultimei cărți (calculat în SQL cu MIN/MAX)
    public int? FirstBookYear { get; set; }
    public int? LastBookYear { get; set; }
}
