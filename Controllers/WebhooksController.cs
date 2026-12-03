using System.Security.Cryptography;
using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Manage outbound webhooks — endpoints that receive a signed POST when events fire.</summary>
public class WebhooksController : AppBaseController
{
    public static readonly string[] EventTypes =
        { "email.opened", "email.clicked", "contact.subscribed", "contact.unsubscribed", "purchase.created" };

    public WebhooksController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Webhooks";
        ViewBag.Webhooks = await Db.Webhooks.Where(w => w.TenantId == TenantId).OrderByDescending(w => w.CreatedAt).ToListAsync();
        ViewBag.Deliveries = await Db.WebhookDeliveries.Where(d => d.TenantId == TenantId)
            .OrderByDescending(d => d.CreatedAt).Take(20).ToListAsync();
        ViewBag.Events = EventTypes;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string url, string[] events)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        { TempData["Err"] = "Enter a valid https URL."; return RedirectToAction(nameof(Index)); }

        var picked = (events ?? Array.Empty<string>()).Where(e => EventTypes.Contains(e)).ToArray();
        var evCsv = picked.Length == 0 || picked.Length == EventTypes.Length ? "*" : string.Join(",", picked);
        Db.Webhooks.Add(new Webhook
        {
            TenantId = TenantId, Url = uri.ToString(), Events = evCsv,
            Secret = "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()
        });
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Webhook added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var w = await Db.Webhooks.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (w != null) { w.Active = !w.Active; if (w.Active) w.Failures = 0; await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var w = await Db.Webhooks.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (w != null) { Db.Webhooks.Remove(w); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }
}
