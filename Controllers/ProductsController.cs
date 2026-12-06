using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Product catalogue — pushed from the store via the API or added by hand. The email editor's Product
/// block drops these into campaigns.</summary>
public class ProductsController : AppBaseController
{
    public ProductsController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Products";
        ViewBag.ApiKey = await Db.ApiKeys.Where(k => k.TenantId == TenantId && !k.Revoked).Select(k => k.Key).FirstOrDefaultAsync();
        ViewBag.CanEdit = Perm.CanEdit(Role);
        var products = await Db.Products.Where(p => p.TenantId == TenantId).OrderByDescending(p => p.UpdatedAt).ToListAsync();
        return View(products);
    }

    /// <summary>Catalogue for the email editor's Product block picker.</summary>
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var products = await Db.Products.Where(p => p.TenantId == TenantId)
            .OrderByDescending(p => p.UpdatedAt).Take(500)
            .Select(p => new { p.Id, p.Title, image = p.ImageUrl, p.Price, p.Url }).ToListAsync();
        return Json(products);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string title, string? price, string? url, string? imageUrl)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(title)) { TempData["Err"] = "A product needs a title."; return RedirectToAction(nameof(Index)); }
        Db.Products.Add(new Product
        {
            TenantId = TenantId, Title = title.Trim(), Price = (price ?? "").Trim(),
            Url = (url ?? "").Trim(), ImageUrl = (imageUrl ?? "").Trim()
        });
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Product added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var p = await Db.Products.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (p != null) { Db.Products.Remove(p); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }
}
