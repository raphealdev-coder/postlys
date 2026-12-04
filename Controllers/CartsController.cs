using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Live Carts: in-progress, recovered and lost carts the store reports via POST /api/v1/events/cart.
/// Recovery happens through an "cart.abandoned" automation; this is the visibility + results view.</summary>
public class CartsController : AppBaseController
{
    public CartsController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Live Carts";

        ViewBag.OpenCount = await Db.Carts.CountAsync(c => c.TenantId == TenantId && c.Status == CartStatus.Open);
        ViewBag.RecoveredCount = await Db.Carts.CountAsync(c => c.TenantId == TenantId && c.Status == CartStatus.Recovered);

        var open = await Db.Carts.Where(c => c.TenantId == TenantId && c.Status == CartStatus.Open).SumAsync(c => (long?)c.TotalMinor) ?? 0;
        ViewBag.OpenValueMinor = open;
        // Recovered revenue = value of carts that were recovered AFTER a recovery email actually fired
        // (RecoveryEnqueuedAt set) — i.e. wins credited to the recovery flow, independent of open/click tracking.
        ViewBag.RecoveredRevenueMinor = await Db.Carts
            .Where(c => c.TenantId == TenantId && c.Status == CartStatus.Recovered && c.RecoveryEnqueuedAt != null)
            .SumAsync(c => (long?)c.TotalMinor) ?? 0;

        // Display currency for the aggregate tiles: the workspace's most common cart currency.
        ViewBag.DisplayCurrency = await Db.Carts.Where(c => c.TenantId == TenantId)
            .GroupBy(c => c.Currency).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefaultAsync() ?? "USD";

        ViewBag.HasRecoveryFlow = await Db.Automations.AnyAsync(a => a.TenantId == TenantId && a.TriggerType == "cart.abandoned" && a.Status == AutomationStatus.Active);

        ViewBag.Carts = await Db.Carts.Where(c => c.TenantId == TenantId)
            .OrderByDescending(c => c.LastActivityAt).Take(300).ToListAsync();
        return View();
    }
}
