using AngelesPizza.Data;
using AngelesPizza.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AngelesPizza.Controllers
{
    public class CategoryController : Controller
    {
        private readonly ApplicationDbContext _context;

        public CategoryController(ApplicationDbContext context)
        {
            _context = context;
        }

        // ===========================
        // INDEX
        // ===========================
        public async Task<IActionResult> Index(string? search, bool showAll = false)
        {
            // Primera vez que entra al módulo
            if (string.IsNullOrWhiteSpace(search) && !showAll)
            {
                return View(null);
            }

            IQueryable<Category> query = _context.Categories;

            if (!showAll)
            {
                query = query.Where(c =>
                    c.Name.Contains(search!) ||
                    (c.Description != null && c.Description.Contains(search)));
            }

            var categories = await query
                .OrderBy(c => c.Name)
                .ToListAsync();

            return View(categories);
        }

        // ===========================
        // CREATE
        // ===========================
        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Category model, IFormFile? ImageFile)
        {
            if (!ModelState.IsValid)
                return View(model);

            if (ImageFile != null && ImageFile.Length > 0)
            {
                using var ms = new MemoryStream();
                await ImageFile.CopyToAsync(ms);
                model.ImageData = ms.ToArray();
            }

            _context.Categories.Add(model);
            await _context.SaveChangesAsync();

            TempData["Success"] = "La categoría fue creada correctamente.";

            return RedirectToAction(nameof(Index));
        }

        // ===========================
        // EDIT
        // ===========================
        public async Task<IActionResult> Edit(int id)
        {
            var category = await _context.Categories.FindAsync(id);

            if (category == null)
                return NotFound();

            return View(category);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(Category model, IFormFile? ImageFile)
        {
            if (!ModelState.IsValid)
            {
                model.ImageData = await _context.Categories
                    .Where(c => c.Id == model.Id)
                    .Select(c => c.ImageData)
                    .FirstOrDefaultAsync();
                return View(model);
            }

            var category = await _context.Categories.FindAsync(model.Id);
            if (category == null)
                return NotFound();

            category.Name = model.Name;
            category.Description = model.Description;
            category.IsActive = model.IsActive;

            if (ImageFile != null && ImageFile.Length > 0)
            {
                using var ms = new MemoryStream();
                await ImageFile.CopyToAsync(ms);
                category.ImageData = ms.ToArray();
            }

            await _context.SaveChangesAsync();

            TempData["Success"] = "La categoría fue actualizada correctamente.";

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> GetImage(int id)
        {
            var category = await _context.Categories.FindAsync(id);

            if (category == null || category.ImageData == null)
                return NotFound();

            return File(category.ImageData, "image/jpeg");
        }
    }
}
