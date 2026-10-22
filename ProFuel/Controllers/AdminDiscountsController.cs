using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminDiscountsController : AdminBaseController
    {
        private readonly ApplicationDbContext _db;

        public AdminDiscountsController(ApplicationDbContext db)
        {
            _db = db;
        }

        [HttpGet("Admin/Discounts")]
        public async Task<IActionResult> Index()
        {
            var codes = await _db.DiscountCodes.AsNoTracking().OrderByDescending(d => d.CreatedAt).ToListAsync();

            // how many orders used each code (cancelled orders don't count)
            var usage = await _db.Orders.AsNoTracking()
                .Where(o => o.DiscountCodeId != null && o.Status != OrderStatus.Cancelled)
                .GroupBy(o => o.DiscountCodeId)
                .Select(g => new { Id = g.Key, Count = g.Count() })
                .ToListAsync();

            var rows = codes.Select(c => new DiscountRow
            {
                Code = c,
                Used = usage.FirstOrDefault(u => u.Id == c.Id)?.Count ?? 0
            }).ToList();

            return View(rows);
        }

        [HttpGet("Admin/Discounts/Create")]
        public IActionResult Create() => View("Edit", new DiscountEditViewModel());

        [HttpGet("Admin/Discounts/Edit/{id:int}")]
        public async Task<IActionResult> Edit(int id)
        {
            var code = await _db.DiscountCodes.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            if (code == null) return NotFound();

            return View(new DiscountEditViewModel
            {
                Id = code.Id,
                Code = code.Code,
                PercentOff = code.PercentOff,
                IsActive = code.IsActive,
                FirstOrderOnly = code.FirstOrderOnly,
                OneUsePerCustomer = code.OneUsePerCustomer,
                IsPublic = code.IsPublic,
                ExpiresAt = code.ExpiresAt?.Date
            });
        }

        [HttpPost("Admin/Discounts/Save"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(DiscountEditViewModel vm)
        {
            vm.Code = (vm.Code ?? "").Trim().ToUpperInvariant();

            if (!Regex.IsMatch(vm.Code, "^[A-Z0-9_-]{3,40}$"))
                ModelState.AddModelError(nameof(vm.Code), "Use 3 to 40 letters, numbers, dashes or underscores (no spaces).");
            else if (await _db.DiscountCodes.AnyAsync(d => d.Code == vm.Code && d.Id != vm.Id))
                ModelState.AddModelError(nameof(vm.Code), "This code already exists.");

            if (!ModelState.IsValid) return View("Edit", vm);

            DiscountCode entity;
            if (vm.Id == 0)
            {
                entity = new DiscountCode { CreatedAt = DateTime.UtcNow };
                _db.DiscountCodes.Add(entity);
            }
            else
            {
                var existing = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == vm.Id);
                if (existing == null) return NotFound();
                entity = existing;
            }

            entity.Code = vm.Code;
            entity.PercentOff = vm.PercentOff;
            entity.IsActive = vm.IsActive;
            entity.FirstOrderOnly = vm.FirstOrderOnly;
            entity.OneUsePerCustomer = vm.OneUsePerCustomer;
            entity.IsPublic = vm.IsPublic;
            // valid until the END of the chosen day (UAE time)
            entity.ExpiresAt = vm.ExpiresAt.HasValue ? vm.ExpiresAt.Value.Date.AddDays(1).AddHours(-4) : null;

            await _db.SaveChangesAsync();
            TempData["AdminSuccess"] = $"Code {entity.Code} saved.";
            return Redirect("/Admin/Discounts");
        }

        [HttpPost("Admin/Discounts/Toggle/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Toggle(int id)
        {
            var code = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == id);
            if (code == null) return NotFound();

            code.IsActive = !code.IsActive;
            await _db.SaveChangesAsync();
            TempData["AdminSuccess"] = code.IsActive ? $"{code.Code} is on." : $"{code.Code} is off.";
            return Redirect("/Admin/Discounts");
        }

        [HttpPost("Admin/Discounts/Delete/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var code = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == id);
            if (code == null) return NotFound();

            if (await _db.Orders.AnyAsync(o => o.DiscountCodeId == id))
            {
                code.IsActive = false;
                await _db.SaveChangesAsync();
                TempData["AdminWarning"] = $"{code.Code} was used in past orders, so it can't be deleted. It was switched off instead.";
            }
            else
            {
                _db.DiscountCodes.Remove(code);
                await _db.SaveChangesAsync();
                TempData["AdminSuccess"] = $"{code.Code} was deleted.";
            }
            return Redirect("/Admin/Discounts");
        }
    }
}