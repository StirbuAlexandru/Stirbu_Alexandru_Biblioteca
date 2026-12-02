using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Biblioteca.Models;

public class Order                            // n-n CU date proprii
{
    public int OrderID { get; set; }
    public int CustomerID { get; set; }
    public int BookID { get; set; }
    public DateTime OrderDate { get; set; }
    // Navigațiile nu vin din formular (doar CustomerID/BookID), deci nu se validează
    [ValidateNever] public Customer Customer { get; set; } = null!;
    [ValidateNever] public Book Book { get; set; } = null!;
}
