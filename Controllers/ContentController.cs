using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>The Content library — reusable email designs saved from the editor and used to start new campaigns.</summary>
public class ContentController : AppBaseController
{
    public ContentController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Content";
        return View(await Db.ContentTemplates.Where(t => t.TenantId == TenantId).OrderByDescending(t => t.CreatedAt).ToListAsync());
    }

    /// <summary>Save the current editor design to the library (AJAX from the campaign editor).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string name, string? designJson, string? bodyHtml)
    {
        if (!Perm.CanEdit(Role)) return Json(new { ok = false, error = "You don't have permission." });
        name = (name ?? "").Trim();
        if (name.Length == 0) name = "Untitled template";
        if (string.IsNullOrWhiteSpace(designJson) || designJson == "null")
            return Json(new { ok = false, error = "Add some content before saving a template." });
        var t = new ContentTemplate { TenantId = TenantId, Name = name, DesignJson = designJson, BodyHtml = bodyHtml ?? "" };
        Db.ContentTemplates.Add(t);
        await Db.SaveChangesAsync();
        return Json(new { ok = true, id = t.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Rename(int id, string name)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var t = await Db.ContentTemplates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (t != null && !string.IsNullOrWhiteSpace(name)) { t.Name = name.Trim(); await Db.SaveChangesAsync(); TempData["Ok"] = "Renamed."; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var t = await Db.ContentTemplates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (t != null) { Db.ContentTemplates.Remove(t); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Start a new draft campaign from a saved template, then open it in the editor.</summary>
    public async Task<IActionResult> Use(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var t = await Db.ContentTemplates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (t == null) return NotFound();
        var c = new Campaign { TenantId = TenantId, Name = t.Name, FromName = TenantName, DesignJson = t.DesignJson, BodyHtml = t.BodyHtml };
        Db.Campaigns.Add(c);
        await Db.SaveChangesAsync();
        return RedirectToAction("Edit", "Campaigns", new { id = c.Id });
    }
}
