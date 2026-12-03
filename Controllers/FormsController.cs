using System.Text.Json;
using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Manage signup forms / landing pages. Each has a public page at /f/{slug} and an embeddable version.</summary>
public class FormsController : AppBaseController
{
    public FormsController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Signup forms";
        ViewBag.BaseUrl = $"{Request.Scheme}://{Request.Host}";
        return View(await Db.SignupForms.Where(f => f.TenantId == TenantId).OrderByDescending(f => f.CreatedAt).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Create() { await FillBuilder(); ViewData["Title"] = "New form"; return View("Builder", new SignupForm()); }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var f = await Db.SignupForms.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (f == null) return NotFound();
        await FillBuilder(); ViewData["Title"] = "Edit form";
        return View("Builder", f);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(SignupForm vm)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(vm.Name)) { TempData["Err"] = "Give the form a name."; await FillBuilder(); return View("Builder", vm); }

        // Which custom fields to collect (checkbox values) → JSON array of keys.
        var fieldKeys = Request.Form["fields"].Where(k => !string.IsNullOrWhiteSpace(k)).ToArray();
        var fieldsJson = JsonSerializer.Serialize(fieldKeys);

        SignupForm target;
        if (vm.Id > 0)
        {
            var f = await Db.SignupForms.FirstOrDefaultAsync(x => x.Id == vm.Id && x.TenantId == TenantId);
            if (f == null) return NotFound();
            target = f;
        }
        else
        {
            target = new SignupForm { TenantId = TenantId, Slug = await UniqueSlugAsync(vm.Name) };
            Db.SignupForms.Add(target);
        }
        target.Name = vm.Name.Trim();
        target.Headline = Clean(vm.Headline, "Join our list");
        target.SubText = Clean(vm.SubText, "");
        target.ButtonText = Clean(vm.ButtonText, "Subscribe");
        target.SuccessMessage = Clean(vm.SuccessMessage, "You're in! Thanks for subscribing.");
        target.ListId = vm.ListId;
        target.CollectName = vm.CollectName;
        target.FieldsJson = fieldsJson;
        target.Active = vm.Active;
        target.DoubleOptIn = vm.DoubleOptIn;
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Form saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var f = await Db.SignupForms.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (f != null) { Db.SignupForms.Remove(f); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    private async Task FillBuilder()
    {
        ViewBag.Lists = await Db.ContactLists.Where(l => l.TenantId == TenantId).OrderBy(l => l.Name).ToListAsync();
        ViewBag.Fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).OrderBy(f => f.Label).ToListAsync();
    }

    private static string Clean(string? s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s.Trim();

    private async Task<string> UniqueSlugAsync(string name)
    {
        var baseSlug = new string((name ?? "").Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray())
            .Trim('-');
        while (baseSlug.Contains("--")) baseSlug = baseSlug.Replace("--", "-");
        if (string.IsNullOrWhiteSpace(baseSlug)) baseSlug = "form";
        var slug = baseSlug; var n = 1;
        while (await Db.SignupForms.AnyAsync(f => f.Slug == slug)) slug = $"{baseSlug}-{++n}";
        return slug;
    }
}
