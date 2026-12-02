using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Data;
using Biblioteca.Models;

namespace Biblioteca.Controllers
{
    public class OrdersController : Controller
    {
        private readonly LibraryContext _context;

        public OrdersController(LibraryContext context)
        {
            _context = context;
        }

        // GET: Orders
        // Afișează cititorul și cartea (nu ID-uri), descrescător după dată, cu filtru după cititor.
        public async Task<IActionResult> Index(int? customerId)
        {
            var orders = _context.Order
                .Include(o => o.Book)
                .Include(o => o.Customer)
                .AsNoTracking();

            if (customerId != null)
                orders = orders.Where(o => o.CustomerID == customerId);

            ViewData["CustomerFilter"] = new SelectList(
                await _context.Customer.OrderBy(c => c.Name).ToListAsync(),
                "CustomerID", "Name", customerId);

            return View(await orders.OrderByDescending(o => o.OrderDate)
                                    .ThenByDescending(o => o.OrderID)
                                    .ToListAsync());
        }

        // GET: Orders/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var order = await _context.Order
                .Include(o => o.Book)
                .Include(o => o.Customer)
                .FirstOrDefaultAsync(m => m.OrderID == id);
            if (order == null)
            {
                return NotFound();
            }

            return View(order);
        }

        // GET: Orders/Create
        public IActionResult Create()
        {
            PopulateLists();
            return View(new Order { OrderDate = DateTime.Today });   // data implicită: azi
        }

        // POST: Orders/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        // Protecție la overposting: [Bind] (listă albă) – la Create proprietățile excluse rămân la valoarea implicită.
        public async Task<IActionResult> Create([Bind("CustomerID,BookID,OrderDate")] Order order)
        {
            if (ModelState.IsValid)
            {
                _context.Add(order);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            PopulateLists(order.CustomerID, order.BookID);
            return View(order);
        }

        // GET: Orders/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var order = await _context.Order.FindAsync(id);
            if (order == null)
            {
                return NotFound();
            }
            PopulateLists(order.CustomerID, order.BookID);
            return View(order);
        }

        // POST: Orders/Edit/5
        // Protecție la overposting: TryUpdateModelAsync – citim comanda și actualizăm doar câmpurile permise.
        [HttpPost, ActionName("Edit"), ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPost(int? id)
        {
            if (id == null) return NotFound();
            var orderToUpdate = await _context.Order.FirstOrDefaultAsync(o => o.OrderID == id);
            if (orderToUpdate == null) return NotFound();

            if (await TryUpdateModelAsync(orderToUpdate, "",
                    o => o.CustomerID, o => o.BookID, o => o.OrderDate))
            {
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            PopulateLists(orderToUpdate.CustomerID, orderToUpdate.BookID);
            return View(orderToUpdate);
        }

        // GET: Orders/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var order = await _context.Order
                .Include(o => o.Book)
                .Include(o => o.Customer)
                .FirstOrDefaultAsync(m => m.OrderID == id);
            if (order == null)
            {
                return NotFound();
            }

            return View(order);
        }

        // POST: Orders/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var order = await _context.Order.FindAsync(id);
            if (order != null)
            {
                _context.Order.Remove(order);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private void PopulateLists(int? customerId = null, int? bookId = null)
        {
            ViewData["CustomerID"] = new SelectList(_context.Customer.OrderBy(c => c.Name), "CustomerID", "Name", customerId);
            ViewData["BookID"] = new SelectList(_context.Book.OrderBy(b => b.Title), "ID", "Title", bookId);
        }

        private bool OrderExists(int id)
        {
            return _context.Order.Any(e => e.OrderID == id);
        }
    }
}
