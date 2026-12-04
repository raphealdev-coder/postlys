using MailFlows.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Public open/click endpoints hit by tracked emails. No auth — the token is the credential.</summary>
[Route("t")]
public class TrackingController : Controller
{
    private readonly AppDbContext _db;
    private readonly MailFlows.Services.IWebhookDispatcher _webhooks;
    private readonly MailFlows.Services.IAutomationEnroller _enroller;
    public TrackingController(AppDbContext db, MailFlows.Services.IWebhookDispatcher webhooks, MailFlows.Services.IAutomationEnroller enroller)
    { _db = db; _webhooks = webhooks; _enroller = enroller; }

    // A 1×1 transparent GIF.
    private static readonly byte[] Pixel =
    {
        0x47,0x49,0x46,0x38,0x39,0x61,0x01,0x00,0x01,0x00,0x80,0x00,0x00,0x00,0x00,0x00,
        0xFF,0xFF,0xFF,0x21,0xF9,0x04,0x01,0x00,0x00,0x00,0x00,0x2C,0x00,0x00,0x00,0x00,
        0x01,0x00,0x01,0x00,0x00,0x02,0x02,0x44,0x01,0x00,0x3B
    };

    [HttpGet("o/{token}")]
    public async Task<IActionResult> Open(string token)
    {
        var log = await _db.SendLogs.FirstOrDefaultAsync(s => s.Token == token);
        if (log != null && log.OpenedAt == null)
        {
            log.OpenedAt = DateTime.UtcNow;
            log.OpenDevice = DeviceFrom(Request.Headers["User-Agent"].ToString());
            var cc = Request.Headers["CF-IPCountry"].ToString();   // Cloudflare edge geo (prod)
            if (cc.Length == 2 && cc != "XX" && cc != "T1") log.OpenCountry = cc.ToUpperInvariant();
            await _db.SaveChangesAsync();
            await _webhooks.EnqueueAsync(log.TenantId, "email.opened", new { email = log.ToEmail, campaignId = log.CampaignId, automationId = log.AutomationId });
        }
        Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        return File(Pixel, "image/gif");
    }

    /// <summary>A coarse device bucket from the open's User-Agent. Many clients proxy image loads (Gmail, Apple MPP),
    /// so proxies are their own bucket; the rest split mobile vs desktop.</summary>
    private static string DeviceFrom(string? ua)
    {
        ua ??= "";
        if (ua.Contains("GoogleImageProxy") || ua.Contains("YahooMailProxy") || ua.Contains("Outlook") || ua.Length == 0) return "proxy";
        if (ua.Contains("Mobi") || ua.Contains("Android") || ua.Contains("iPhone") || ua.Contains("iPad") || ua.Contains("iPod")) return "mobile";
        return "desktop";
    }

    [HttpGet("c/{token}")]
    public async Task<IActionResult> Click(string token, string? u)
    {
        var log = await _db.SendLogs.FirstOrDefaultAsync(s => s.Token == token);
        if (log != null)
        {
            var firstClick = log.ClickedAt == null;
            log.ClickedAt ??= DateTime.UtcNow;
            log.OpenedAt ??= DateTime.UtcNow;   // a click implies an open
            if (firstClick && !string.IsNullOrWhiteSpace(u) && (u.StartsWith("http://") || u.StartsWith("https://")))
                log.ClickedUrl = u.Length > 500 ? u.Substring(0, 500) : u;
            await _db.SaveChangesAsync();
            if (firstClick)
            {
                await _webhooks.EnqueueAsync(log.TenantId, "email.clicked", new { email = log.ToEmail, campaignId = log.CampaignId, automationId = log.AutomationId, url = u });
                // Enrol the clicker into any active "email.clicked"-triggered automation (once per contact).
                var contactIds = await _db.Contacts.Where(x => x.TenantId == log.TenantId && x.Email == log.ToEmail).Select(x => x.Id).ToListAsync();
                foreach (var cid in contactIds) await _enroller.EnrollOnTriggerAsync(log.TenantId, cid, "email.clicked");
            }
        }
        if (!string.IsNullOrWhiteSpace(u) && (u.StartsWith("http://") || u.StartsWith("https://")))
            return Redirect(u);
        return Redirect("/");
    }
}
