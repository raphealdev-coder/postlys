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

    /// <summary>The "Set up web tracking" wizard (onsite pixel). Ensures the workspace has a PUBLIC PixelKey,
    /// shows the install snippet + platform picker, and reports whether we've received a ping yet.</summary>
    public async Task<IActionResult> WebTracking()
    {
        ViewData["Title"] = "Set up web tracking";
        var tenant = await Db.Tenants.FindAsync(TenantId);
        if (tenant != null && string.IsNullOrWhiteSpace(tenant.PixelKey) && Perm.CanManageKeys(Role))
        {
            tenant.PixelKey = "pk_" + Guid.NewGuid().ToString("N");
            await Db.SaveChangesAsync();
        }
        ViewBag.PixelKey = tenant?.PixelKey ?? "";
        ViewBag.BaseUrl = $"{Request.Scheme}://{Request.Host}";
        var last = await Db.SiteEvents.Where(e => e.TenantId == TenantId)
            .OrderByDescending(e => e.OccurredAt).Select(e => (DateTime?)e.OccurredAt).FirstOrDefaultAsync();
        ViewBag.LastSeen = last;
        ViewBag.Detected = last != null;
        ViewBag.EventCount = await Db.SiteEvents.CountAsync(e => e.TenantId == TenantId);
        return View();
    }

    /// <summary>Live detection poll for the wizard's "Confirm"/"Run test" step (AJAX).</summary>
    public async Task<IActionResult> TrackingStatus()
    {
        var last = await Db.SiteEvents.Where(e => e.TenantId == TenantId)
            .OrderByDescending(e => e.OccurredAt).Select(e => (DateTime?)e.OccurredAt).FirstOrDefaultAsync();
        int count = await Db.SiteEvents.CountAsync(e => e.TenantId == TenantId);
        return Json(new { detected = last != null, lastSeenUtc = last, count });
    }
}
