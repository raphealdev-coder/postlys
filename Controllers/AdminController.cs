using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPlatformSettings _settings;
    private readonly IEmailSender _email;
    public AdminController(AppDbContext db, IPlatformSettings settings, IEmailSender email)
    {
        _db = db; _settings = settings; _email = email;
    }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Admin";
        ViewBag.Tenants = await _db.Tenants
            .Select(t => new
            {
                t.Id, t.Name, t.Plan, t.CreatedAt, t.IsActive,
                Contacts = _db.Contacts.Count(c => c.TenantId == t.Id),
                Campaigns = _db.Campaigns.Count(c => c.TenantId == t.Id),
                Sends = _db.SendLogs.Count(s => s.TenantId == t.Id && s.Ok),
                Owner = _db.Users.Where(u => u.TenantId == t.Id).Select(u => u.Email).FirstOrDefault()
            })
            .OrderByDescending(t => t.CreatedAt).ToListAsync();
        ViewBag.TotalTenants = await _db.Tenants.CountAsync();
        ViewBag.TotalContacts = await _db.Contacts.CountAsync();
        ViewBag.TotalSends = await _db.SendLogs.CountAsync(s => s.Ok);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleTenant(int id)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t != null) { t.IsActive = !t.IsActive; await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    public static readonly string[] Plans = { "Free", "Starter", "Growth", "Scale", "Business" };

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPlan(int id, string plan)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t != null && Plans.Contains(plan))
        {
            t.Plan = plan;
            t.MonthlySendLimit = plan switch { "Starter" => 25000, "Growth" => 100000, "Scale" => 500000, "Business" => 2000000, _ => 2000 };
            await _db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    // ── Platform SMTP (the one relay every workspace sends through) ──────────────
    public async Task<IActionResult> Email()
    {
        ViewData["Title"] = "Email relay";
        ViewBag.Smtp = await _settings.GetSmtpAsync();
        ViewBag.Live = await _email.IsLiveAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEmail(bool enabled, string host, int port, bool ssl,
        string username, string password, string fromAddress, string fromName)
    {
        var values = new Dictionary<string, string>
        {
            ["smtp.enabled"] = enabled ? "true" : "false",
            ["smtp.host"] = (host ?? "").Trim(),
            ["smtp.port"] = port <= 0 ? "587" : port.ToString(),
            ["smtp.ssl"] = ssl ? "true" : "false",
            ["smtp.username"] = (username ?? "").Trim(),
            ["smtp.from_address"] = (fromAddress ?? "").Trim(),
            ["smtp.from_name"] = string.IsNullOrWhiteSpace(fromName) ? "Postlys" : fromName.Trim(),
        };
        // Only overwrite the stored password when a new one is typed (field left blank keeps the old one).
        if (!string.IsNullOrEmpty(password)) values["smtp.password"] = password;
        await _settings.SetAsync(values);
        TempData["EmailMsg"] = "Relay settings saved.";
        return RedirectToAction(nameof(Email));
    }

    // ── Squad (GTCO) payment gateway ────────────────────────────────────────────
    public async Task<IActionResult> Billing()
    {
        ViewData["Title"] = "Payments";
        ViewBag.Settings = await _settings.AllAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveBilling(bool enabled, string secretKey, string publicKey, string baseUrl, string currency, string usdRate)
    {
        var values = new Dictionary<string, string>
        {
            ["squad.enabled"] = enabled ? "true" : "false",
            ["squad.public_key"] = (publicKey ?? "").Trim(),
            ["squad.base_url"] = string.IsNullOrWhiteSpace(baseUrl) ? "https://sandbox-api-d.squadco.com" : baseUrl.Trim(),
            ["squad.currency"] = string.IsNullOrWhiteSpace(currency) ? "NGN" : currency.Trim().ToUpperInvariant(),
            ["squad.usd_rate"] = string.IsNullOrWhiteSpace(usdRate) ? "1600" : usdRate.Trim(),
        };
        if (!string.IsNullOrEmpty(secretKey)) values["squad.secret_key"] = secretKey.Trim();  // blank keeps existing
        await _settings.SetAsync(values);
        TempData["EmailMsg"] = "Payment settings saved.";
        return RedirectToAction(nameof(Billing));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendTest(string testTo)
    {
        if (string.IsNullOrWhiteSpace(testTo))
            TempData["EmailMsg"] = "Enter an address to send the test to.";
        else
        {
            var (ok, err) = await _email.SendAsync(testTo.Trim(), "Postlys test email",
                "<div style='font-family:sans-serif'><h2>It works 🎉</h2><p>Your Postlys relay is sending. This is a test message from the admin console.</p></div>");
            TempData["EmailMsg"] = ok
                ? $"Test sent to {testTo} ✓ (if your relay is live it will arrive; if SMTP is off it was written to the pickup folder)."
                : $"Test failed: {err}";
        }
        return RedirectToAction(nameof(Email));
    }
}
