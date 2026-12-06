using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Public self-service unsubscribe. The send token is the credential — no login. A GET only shows the
/// page (so an email client pre-fetching the link can't opt someone out by accident); the actual change is a POST,
/// which also satisfies RFC 8058 one-click (List-Unsubscribe-Post).</summary>
[Route("u")]
public class UnsubscribeController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISuppressions _suppress;
    private readonly IWebhookDispatcher _webhooks;
    public UnsubscribeController(AppDbContext db, ISuppressions suppress, IWebhookDispatcher webhooks) { _db = db; _suppress = suppress; _webhooks = webhooks; }

    private async Task<(int tenantId, string email, string org)?> ResolveAsync(string token)
    {
        var log = await _db.SendLogs.AsNoTracking().FirstOrDefaultAsync(s => s.Token == token);
        if (log == null) return null;
        var t = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == log.TenantId);
        var org = !string.IsNullOrWhiteSpace(t?.OrgName) ? t!.OrgName : (t?.Name ?? "this sender");
        return (log.TenantId, (log.ToEmail ?? "").Trim().ToLower(), org);
    }

    [HttpGet("{token}")]
    public async Task<IActionResult> Index(string token)
    {
        var r = await ResolveAsync(token);
        if (r == null) { ViewBag.Invalid = true; return View(); }
        ViewBag.Token = token;
        ViewBag.Email = r.Value.email;
        ViewBag.Org = r.Value.org;
        ViewBag.Unsubscribed = await _suppress.IsBlockedAsync(r.Value.tenantId, r.Value.email, marketing: true);
        ViewBag.SnoozedUntil = await SnoozedUntilAsync(r.Value.tenantId, r.Value.email);
        return View();
    }

    private async Task<DateTime?> SnoozedUntilAsync(int tenantId, string email)
    {
        var c = await _db.Contacts.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Email == email);
        if (c == null) return null;
        var attrs = ContactAttributes.Parse(c.AttributesJson);
        if (attrs.TryGetValue("_snooze_until", out var v) &&
            DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) && d > DateTime.UtcNow)
            return d;
        return null;
    }

    // Pause (snooze) marketing emails for a while instead of unsubscribing — reduces churn.
    [HttpPost("{token}/snooze")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Snooze(string token, int days)
    {
        var r = await ResolveAsync(token);
        if (r == null) { ViewBag.Invalid = true; return View("Index"); }
        days = Math.Clamp(days, 7, 180);
        var until = DateTime.UtcNow.AddDays(days);
        var contacts = await _db.Contacts.Where(c => c.TenantId == r.Value.tenantId && c.Email == r.Value.email).ToListAsync();
        foreach (var c in contacts)
        {
            var attrs = ContactAttributes.Parse(c.AttributesJson);
            attrs["_snooze_until"] = until.ToString("o");
            c.AttributesJson = ContactAttributes.Serialize(attrs);
        }
        await _db.SaveChangesAsync();
        ViewBag.Token = token; ViewBag.Email = r.Value.email; ViewBag.Org = r.Value.org;
        ViewBag.Unsubscribed = await _suppress.IsBlockedAsync(r.Value.tenantId, r.Value.email, marketing: true);
        ViewBag.SnoozedUntil = until; ViewBag.JustChanged = true; ViewBag.JustSnoozed = true;
        return View("Index");
    }

    // Clear a pause (resume marketing now).
    [HttpPost("{token}/resume")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Resume(string token)
    {
        var r = await ResolveAsync(token);
        if (r == null) { ViewBag.Invalid = true; return View("Index"); }
        var contacts = await _db.Contacts.Where(c => c.TenantId == r.Value.tenantId && c.Email == r.Value.email).ToListAsync();
        foreach (var c in contacts)
        {
            var attrs = ContactAttributes.Parse(c.AttributesJson);
            if (attrs.Remove("_snooze_until")) c.AttributesJson = ContactAttributes.Serialize(attrs);
        }
        await _db.SaveChangesAsync();
        ViewBag.Token = token; ViewBag.Email = r.Value.email; ViewBag.Org = r.Value.org;
        ViewBag.Unsubscribed = await _suppress.IsBlockedAsync(r.Value.tenantId, r.Value.email, marketing: true);
        ViewBag.SnoozedUntil = null; ViewBag.JustChanged = true; ViewBag.JustResumed = true;
        return View("Index");
    }

    // One-click + form unsubscribe. No antiforgery: mailbox providers POST this cross-site (List-Unsubscribe-Post).
    [HttpPost("{token}")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Confirm(string token)
    {
        var r = await ResolveAsync(token);
        if (r == null) { ViewBag.Invalid = true; return View("Index"); }
        await _suppress.UnsubscribeAsync(r.Value.tenantId, r.Value.email, "unsubscribe");
        await _webhooks.EnqueueAsync(r.Value.tenantId, "contact.unsubscribed", new { email = r.Value.email });
        ViewBag.Token = token; ViewBag.Email = r.Value.email; ViewBag.Org = r.Value.org;
        ViewBag.Unsubscribed = true; ViewBag.JustChanged = true;
        return View("Index");
    }

    [HttpPost("{token}/resubscribe")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Resubscribe(string token)
    {
        var r = await ResolveAsync(token);
        if (r == null) { ViewBag.Invalid = true; return View("Index"); }
        await _suppress.ResubscribeAsync(r.Value.tenantId, r.Value.email);
        ViewBag.Token = token; ViewBag.Email = r.Value.email; ViewBag.Org = r.Value.org;
        ViewBag.Unsubscribed = false; ViewBag.JustChanged = true; ViewBag.Resubscribed = true;
        return View("Index");
    }
}
