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
        // Patru implementări comparate la Lab Î2 (măsurători pe 40 de cărți, 300 de comenzi):
        //   A · fără Include        -> 1 interogare, dar Author = null și Orders goale (date greșite)
        //   B · Include              -> 1 interogare cu LEFT JOIN, date corecte
        //   C · Load în buclă        -> 78 de interogări (N+1), date corecte
        //   D · proiecție Select     -> 1 interogare, doar coloanele necesare + COUNT(*) (varianta păstrată)
        public async Task<IActionResult> Index()
        {
            var sw = Stopwatch.StartNew();

            // ---------- A · fără Include ----------
            // var books = await _context.Book.ToListAsync();
            // var rows = books.Select(b => new BookRow(b.Title,
            //         b.Author?.LastName ?? "(gol)", b.Orders.Count)).ToList();

            // ---------- B · eager loading ----------
            // var books = await _context.Book
            //     .Include(b => b.Author).Include(b => b.Orders)
            //     .ToListAsync();
            // + același Select ca la A

            // ---------- C · încărcare explicită în buclă ----------
            // var books = await _context.Book.ToListAsync();
            // foreach (var b in books)
            // {
            //     var e = _context.Entry(b);
            //     await e.Reference(x => x.Author).LoadAsync();
            //     await e.Collection(x => x.Orders).LoadAsync();
            // }
            // + același Select ca la A

            // ---------- D · proiecție ----------
            var rows = await _context.Book
                .Select(b => new BookRow(b.Title,
                    b.Author!.FirstName + " " + b.Author.LastName,
                    b.Orders.Count))
                .ToListAsync();

            _logger.LogInformation("Index: {Ms} ms", sw.ElapsedMilliseconds);
            return View(rows);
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
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID");
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID");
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
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID", book.GenreID);
            return View(book);
        }

        // GET: Books/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book.FindAsync(id);
            if (book == null)
            {
                return NotFound();
            }
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID", book.GenreID);
            return View(book);
        }

        // POST: Books/Edit/5
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("ID,Title,Year,Price,Description,AuthorID,GenreID")] Book book)
        {
            if (id != book.ID)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(book);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!BookExists(book.ID))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID", book.GenreID);
            return View(book);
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

        private bool BookExists(int id)
        {
            return _context.Book.Any(e => e.ID == id);
        }
    }
}
