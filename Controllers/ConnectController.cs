using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Customer workspace: API keys + connection recipes. (Public marketing lives at /integrations.)</summary>
public class ConnectController : AppBaseController
{
    public ConnectController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Integrations";
        ViewBag.Keys = await Db.ApiKeys.Where(k => k.TenantId == TenantId).OrderByDescending(k => k.CreatedAt).ToListAsync();
        ViewBag.BaseUrl = $"{Request.Scheme}://{Request.Host}";
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateKey(string label)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        Db.ApiKeys.Add(new ApiKey { TenantId = TenantId, Key = ApiKeyGen.New(), Label = string.IsNullOrWhiteSpace(label) ? "Key" : label.Trim() });
        await Db.SaveChangesAsync();
        TempData["Ok"] = "New API key created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeKey(int id)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var k = await Db.ApiKeys.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (k != null) { k.Revoked = true; await Db.SaveChangesAsync(); TempData["Ok"] = "Key revoked."; }
        return RedirectToAction(nameof(Index));
    }
}
