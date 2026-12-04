using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Data;
using Biblioteca.Models;
using Biblioteca.ViewModels;
using Microsoft.Extensions.ML;

namespace Biblioteca.Controllers
{
    public class BooksController : Controller
    {
        private readonly LibraryContext _context;
        private readonly ILogger<BooksController> _logger;

        public BooksController(LibraryContext context, ILogger<BooksController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: Books
        // La Lab Î2 · M1 au fost comparate patru implementări pentru lista de cărți
        // (A fără Include, B Include, C Load în buclă = N+1, D proiecție); s-a păstrat proiecția.
        public async Task<IActionResult> Index(string? sortOrder, string? currentFilter,
                                               string? searchString, int? yearFrom, int? yearTo,
                                               int? pageNumber)
        {
            var sw = Stopwatch.StartNew();
            ViewData["CurrentSort"] = sortOrder;
            ViewData["TitleSortParm"] = sortOrder == "title" ? "title_desc" : "title";
            ViewData["PriceSortParm"] = sortOrder == "price" ? "price_desc" : "price";
            ViewData["AuthorSortParm"] = sortOrder == "author" ? "author_desc" : "author";
            if (searchString != null) pageNumber = 1;
            else searchString = currentFilter;
            ViewData["CurrentFilter"] = searchString;
            ViewData["YearFrom"] = yearFrom;   // [V3] A2: filtru an de la – până la
            ViewData["YearTo"] = yearTo;

            var books = _context.Book.AsQueryable();

            if (!string.IsNullOrEmpty(searchString))
                books = books.Where(b => b.Title.Contains(searchString));
            if (yearFrom != null)
                books = books.Where(b => b.Year >= yearFrom);
            if (yearTo != null)
                books = books.Where(b => b.Year <= yearTo);

            books = sortOrder switch
            {
                "title"      => books.OrderBy(b => b.Title),
                "title_desc" => books.OrderByDescending(b => b.Title),
                "price"      => books.OrderBy(b => b.Price),
                "price_desc" => books.OrderByDescending(b => b.Price),
                // FullName nu se poate traduce în SQL -> sortăm după LastName, apoi FirstName
                "author"      => books.OrderBy(b => b.Author!.LastName).ThenBy(b => b.Author!.FirstName),
                "author_desc" => books.OrderByDescending(b => b.Author!.LastName).ThenByDescending(b => b.Author!.FirstName),
                _            => books.OrderByDescending(b => b.Orders.Count()).ThenBy(b => b.Title)   // [V2] B2: nr. de comenzi, descrescător
            };

            var rows = books
                .Select(b => new BookListItem(b.ID, b.Title,
                    b.Author != null ? b.Author.FirstName + " " + b.Author.LastName : "",
                    b.Genre != null ? b.Genre.Name : "",
                    b.Price, b.Orders.Count));

            const int pageSize = 7;   // [V1] A2: 7 cărți pe pagină
            var page = await PaginatedList<BookListItem>.CreateAsync(rows, pageNumber ?? 1, pageSize);
            _logger.LogInformation("Index: {Ms} ms", sw.ElapsedMilliseconds);
            return View(page);
        }

        // GET: Books/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book
                .Include(b => b.Author)
                .Include(b => b.Genre)
                .Include(b => b.Orders).ThenInclude(o => o.Customer)
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ID == id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // GET: Books/Create
        public IActionResult Create()
        {
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName), "ID", "FullName");
            ViewData["GenreID"]  = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name");
            return View();
        }

        // POST: Books/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("ID,Title,Year,Price,Description,AuthorID,GenreID")] Book book)
        {
            if (ModelState.IsValid)
            {
                _context.Add(book);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName), "ID", "FullName", book.AuthorID);
            ViewData["GenreID"]  = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name", book.GenreID);
            return View(book);
        }

        // GET: Books/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var book = await _context.Book.FindAsync(id);
            if (book == null) return NotFound();

            var vm = new BookEditViewModel
            {
                ID = book.ID,
                Title = book.Title,
                Year = book.Year,
                Price = book.Price,
                Description = book.Description,
                AuthorID = book.AuthorID,
                GenreID = book.GenreID
            };
            PopulateEditLists(vm);
            return View(vm);
        }

        // POST: Books/Edit/5
        // Protecție la overposting (Lab Î2 · M2). Au fost testate pe rând:
        //   Apărarea 1 · TryUpdateModelAsync(bookToUpdate, "", b => b.Title, b => b.Price, b => b.AuthorID, b => b.GenreID)
        //                -> IsFeatured blocat, Description păstrată, UPDATE doar pe coloanele modificate
        //   Apărarea 3 · [Bind("ID,Title,Price,AuthorID,GenreID")] Book book + _context.Update(book)
        //                -> IsFeatured blocat, DAR Description = NULL și Year = 0 (pierdere de date)
        //   Apărarea 2 · ViewModel (varianta păstrată, mai jos)
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, BookEditViewModel vm)
        {
            if (id != vm.ID) return NotFound();
            if (!ModelState.IsValid)
            {
                PopulateEditLists(vm);
                return View(vm);      // view-ul Edit: @model BookEditViewModel
            }

            var book = await _context.Book.FindAsync(id);
            if (book is null) return NotFound();

            // maparea: copiem explicit doar câmpurile permise
            book.Title = vm.Title;
            book.Year = vm.Year;
            book.Price = vm.Price;
            book.Description = vm.Description;
            book.AuthorID = vm.AuthorID;
            book.GenreID = vm.GenreID;
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private void PopulateEditLists(BookEditViewModel vm)
        {
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName), "ID", "FullName", vm.AuthorID);
            ViewData["GenreID"]  = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name", vm.GenreID);
        }

        // GET: Books/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book
                .Include(b => b.Author)
                .Include(b => b.Genre)
                .FirstOrDefaultAsync(m => m.ID == id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // POST: Books/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var book = await _context.Book.FindAsync(id);
            if (book != null)
            {
                _context.Book.Remove(book);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        // Î5 · M4: sugerează genul unei cărți noi din descriere (modelul GenreClassifier din Î4)
        public record SuggestGenreRequest(string Description);

        [HttpPost]
        public IActionResult SuggestGenre([FromBody] SuggestGenreRequest req,
            [FromServices] PredictionEnginePool<BookText, GenrePrediction> pool)
        {
            if (string.IsNullOrWhiteSpace(req.Description))
                return BadRequest("Descrierea este goală.");
            var p = pool.Predict("GenreClassifier", new BookText { Description = req.Description });
            return Json(new { genre = p.Genre, confidence = p.Score.Max() });
        }

        private bool BookExists(int id)
        {
            return _context.Book.Any(e => e.ID == id);
        }
    }
}
