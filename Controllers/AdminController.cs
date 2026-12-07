using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>One row in the platform deliverability/abuse monitor.</summary>
public class DeliverabilityRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; }
    public int Delivered { get; set; }
    public double BounceRate { get; set; }
    public double ComplaintRate { get; set; }
}

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPlatformSettings _settings;
    private readonly IEmailSender _email;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signin;
    public AdminController(AppDbContext db, IPlatformSettings settings, IEmailSender email,
        UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signin)
    {
        _db = db; _settings = settings; _email = email; _users = users; _signin = signin;
    }

    // ── Admin's own account (change password / email) ────────────────────────────
    public async Task<IActionResult> Account()
    {
        ViewData["Title"] = "My account";
        ViewBag.Admin = await _users.GetUserAsync(User);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
        { TempData["AcctErr"] = "New password must be at least 8 characters."; return RedirectToAction(nameof(Account)); }
        if (newPassword != confirmPassword)
        { TempData["AcctErr"] = "The new passwords don't match."; return RedirectToAction(nameof(Account)); }
        var res = await _users.ChangePasswordAsync(user, currentPassword ?? "", newPassword);
        if (!res.Succeeded) { TempData["AcctErr"] = string.Join(" ", res.Errors.Select(e => e.Description)); return RedirectToAction(nameof(Account)); }
        await _signin.RefreshSignInAsync(user);
        TempData["AcctOk"] = "Your password has been changed.";
        return RedirectToAction(nameof(Account));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeAdminEmail(string email)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        email = (email ?? "").Trim();
        if (!email.Contains('@')) { TempData["AcctErr"] = "Enter a valid email."; return RedirectToAction(nameof(Account)); }
        if (await _users.FindByEmailAsync(email) is { } ex && ex.Id != user.Id)
        { TempData["AcctErr"] = "That email is already in use."; return RedirectToAction(nameof(Account)); }
        user.Email = email; user.UserName = email;
        var res = await _users.UpdateAsync(user);
        if (!res.Succeeded) { TempData["AcctErr"] = string.Join(" ", res.Errors.Select(e => e.Description)); return RedirectToAction(nameof(Account)); }
        await _signin.RefreshSignInAsync(user);
        TempData["AcctOk"] = "Your sign-in email has been updated.";
        return RedirectToAction(nameof(Account));
    }

    // ── Workspace detail + per-user management ───────────────────────────────────
    public async Task<IActionResult> Workspace(int id)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        ViewData["Title"] = t.Name;
        ViewBag.Tenant = t;

        ViewBag.Users = await _db.Users.Where(u => u.TenantId == id)
            .Select(u => new { u.Id, u.Email, u.FullName, u.WorkspaceRole, u.EmailConfirmed, u.CreatedAt })
            .ToListAsync();
        ViewBag.PendingInvites = await _db.TeamInvites.Where(i => i.TenantId == id && !i.Accepted)
            .Select(i => new { i.Email, i.Role, i.CreatedAt }).ToListAsync();

        ViewBag.Contacts = await _db.Contacts.CountAsync(c => c.TenantId == id);
        ViewBag.Subscribed = await _db.Contacts.CountAsync(c => c.TenantId == id && c.Subscribed);
        ViewBag.Automations = await _db.Automations.CountAsync(a => a.TenantId == id);
        ViewBag.Forms = await _db.SignupForms.CountAsync(f => f.TenantId == id);
        ViewBag.Sends = await _db.SendLogs.CountAsync(s => s.TenantId == id && s.Ok);

        // Email usage this calendar month vs plan limit.
        ViewBag.SentThisMonth = await _db.SendLogs.CountAsync(s => s.TenantId == id && s.Ok && s.SentAt >= monthStart);
        ViewBag.SendLimit = t.MonthlySendLimit;

        // Recent campaigns with per-campaign engagement.
        var camps = await _db.Campaigns.Where(c => c.TenantId == id)
            .OrderByDescending(c => c.CreatedAt).Take(10)
            .Select(c => new { c.Id, c.Name, c.Status, c.SentAt, c.CreatedAt }).ToListAsync();
        var cids = camps.Select(c => c.Id).ToList();
        var stats = await _db.SendLogs.Where(s => s.TenantId == id && cids.Contains(s.CampaignId))
            .GroupBy(s => s.CampaignId)
            .Select(g => new { Id = g.Key, Delivered = g.Count(x => x.Ok), Opened = g.Count(x => x.OpenedAt != null), Clicked = g.Count(x => x.ClickedAt != null) })
            .ToListAsync();
        var statMap = stats.ToDictionary(x => x.Id, x => new[] { x.Delivered, x.Opened, x.Clicked });
        ViewBag.RecentCampaigns = camps.Select(c => new {
            c.Name, c.Status, c.SentAt,
            Delivered = statMap.TryGetValue(c.Id, out var s1) ? s1[0] : 0,
            Opened = statMap.TryGetValue(c.Id, out var s2) ? s2[1] : 0,
            Clicked = statMap.TryGetValue(c.Id, out var s3) ? s3[2] : 0
        }).ToList();

        // Conversions & revenue.
        var purchases = await _db.Purchases.Where(p => p.TenantId == id).ToListAsync();
        ViewBag.Conversions = purchases.Count;
        ViewBag.Revenue = purchases.GroupBy(p => p.Currency)
            .Select(g => new KeyValuePair<string, long>(g.Key, g.Sum(x => x.AmountMinor)))
            .OrderByDescending(x => x.Value).ToList();

        // Recent activity (this workspace's audit log).
        ViewBag.Audit = await _db.AuditEntries.Where(a => a.TenantId == id)
            .OrderByDescending(a => a.CreatedAt).Take(12)
            .Select(a => new { a.Detail, a.UserEmail, a.CreatedAt }).ToListAsync();

        // Payments / billing history.
        ViewBag.Payments = await _db.Payments.Where(p => p.TenantId == id)
            .OrderByDescending(p => p.CreatedAt).Take(20)
            .Select(p => new { p.Plan, p.AmountMinor, p.Currency, p.Status, p.Reference, p.CreatedAt }).ToListAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetSendLimit(int id, int limit)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        t.MonthlySendLimit = Math.Max(0, limit);
        await _db.SaveChangesAsync();
        TempData["WsOk"] = $"Monthly send limit set to {t.MonthlySendLimit:N0}.";
        return RedirectToAction(nameof(Workspace), new { id });
    }

    /// <summary>Sign in as a customer user to see their workspace exactly as they do (for support). A claim records
    /// who's impersonating; a banner + "stop" returns to the admin account.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Impersonate(int tenantId, string userId)
    {
        var target = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId);
        if (target == null) { TempData["WsErr"] = "User not found."; return RedirectToAction(nameof(Workspace), new { id = tenantId }); }
        var admin = await _users.GetUserAsync(User);
        if (admin == null) return RedirectToAction("Login", "Account");
        await _signin.SignInWithClaimsAsync(target, isPersistent: false,
            new[] { new System.Security.Claims.Claim("ImpersonatorAdminId", admin.Id) });
        return Redirect("/dashboard");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetUserPassword(int tenantId, string userId, string newPassword)
    {
        var u = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId && x.TenantId == tenantId);
        if (u == null) { TempData["WsErr"] = "User not found."; return RedirectToAction(nameof(Workspace), new { id = tenantId }); }
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
        { TempData["WsErr"] = "Password must be at least 8 characters."; return RedirectToAction(nameof(Workspace), new { id = tenantId }); }
        var token = await _users.GeneratePasswordResetTokenAsync(u);
        var res = await _users.ResetPasswordAsync(u, token, newPassword);
        TempData[res.Succeeded ? "WsOk" : "WsErr"] = res.Succeeded ? $"Password reset for {u.Email}." : string.Join(" ", res.Errors.Select(e => e.Description));
        return RedirectToAction(nameof(Workspace), new { id = tenantId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteWorkspace(int id, string confirm)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        if (!string.Equals(confirm?.Trim(), t.Name, StringComparison.Ordinal))
        { TempData["WsErr"] = "Type the workspace name exactly to confirm deletion."; return RedirectToAction(nameof(Workspace), new { id }); }

        // Erase all data owned by the tenant, then its users, then the tenant.
        _db.InboxMessages.RemoveRange(_db.InboxMessages.Where(x => x.TenantId == id));
        _db.InboxThreads.RemoveRange(_db.InboxThreads.Where(x => x.TenantId == id));
        _db.AuditEntries.RemoveRange(_db.AuditEntries.Where(x => x.TenantId == id));
        _db.Carts.RemoveRange(_db.Carts.Where(x => x.TenantId == id));
        _db.WebhookDeliveries.RemoveRange(_db.WebhookDeliveries.Where(x => x.TenantId == id));
        _db.Webhooks.RemoveRange(_db.Webhooks.Where(x => x.TenantId == id));
        _db.Purchases.RemoveRange(_db.Purchases.Where(x => x.TenantId == id));
        _db.SendLogs.RemoveRange(_db.SendLogs.Where(x => x.TenantId == id));
        _db.AutomationEnrollments.RemoveRange(_db.AutomationEnrollments.Where(x => x.TenantId == id));
        _db.Automations.RemoveRange(_db.Automations.Where(x => x.TenantId == id));
        _db.Campaigns.RemoveRange(_db.Campaigns.Where(x => x.TenantId == id));
        _db.ContentTemplates.RemoveRange(_db.ContentTemplates.Where(x => x.TenantId == id));
        _db.Segments.RemoveRange(_db.Segments.Where(x => x.TenantId == id));
        _db.SignupForms.RemoveRange(_db.SignupForms.Where(x => x.TenantId == id));
        _db.ContactFields.RemoveRange(_db.ContactFields.Where(x => x.TenantId == id));
        _db.Suppressions.RemoveRange(_db.Suppressions.Where(x => x.TenantId == id));
        _db.SendingDomains.RemoveRange(_db.SendingDomains.Where(x => x.TenantId == id));
        _db.Contacts.RemoveRange(_db.Contacts.Where(x => x.TenantId == id));
        _db.ContactLists.RemoveRange(_db.ContactLists.Where(x => x.TenantId == id));
        _db.ApiKeys.RemoveRange(_db.ApiKeys.Where(x => x.TenantId == id));
        _db.TeamInvites.RemoveRange(_db.TeamInvites.Where(x => x.TenantId == id));
        _db.Payments.RemoveRange(_db.Payments.Where(x => x.TenantId == id));
        _db.WorkspaceMemberships.RemoveRange(_db.WorkspaceMemberships.Where(x => x.TenantId == id));
        _db.Users.RemoveRange(_db.Users.Where(x => x.TenantId == id));
        _db.Tenants.Remove(t);
        await _db.SaveChangesAsync();
        TempData["EmailMsg"] = $"Workspace “{t.Name}” and all its data were deleted.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Index(string? q)
    {
        ViewData["Title"] = "Admin";
        var now = DateTime.UtcNow;
        q = (q ?? "").Trim();
        ViewBag.Query = q;

        var tenants = await _db.Tenants
            .Select(t => new
            {
                t.Id, t.Name, t.Plan, t.CreatedAt, t.IsActive,
                Contacts = _db.Contacts.Count(c => c.TenantId == t.Id),
                Campaigns = _db.Campaigns.Count(c => c.TenantId == t.Id),
                Sends = _db.SendLogs.Count(s => s.TenantId == t.Id && s.Ok),
                Owner = _db.Users.Where(u => u.TenantId == t.Id).Select(u => u.Email).FirstOrDefault()
            })
            .OrderByDescending(t => t.CreatedAt).ToListAsync();
        if (q.Length > 0)
            tenants = tenants.Where(t => (t.Name ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                || (t.Owner ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        ViewBag.Tenants = tenants;

        ViewBag.TotalTenants = await _db.Tenants.CountAsync();
        ViewBag.TotalContacts = await _db.Contacts.CountAsync();
        ViewBag.TotalSends = await _db.SendLogs.CountAsync(s => s.Ok);
        ViewBag.ActiveTenants = await _db.Tenants.CountAsync(t => t.IsActive);
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        ViewBag.NewThisMonth = await _db.Tenants.CountAsync(t => t.CreatedAt >= monthStart);
        ViewBag.Sends30d = await _db.SendLogs.CountAsync(s => s.Ok && s.SentAt >= now.AddDays(-30));

        // Estimated MRR = sum of current plan prices across all workspaces (USD).
        var plans = await _db.Tenants.Select(t => t.Plan).ToListAsync();
        ViewBag.MrrUsd = plans.Sum(p => PlanLimits.PriceUsd(p));
        // Plan breakdown.
        ViewBag.PlanBreakdown = plans.GroupBy(p => string.IsNullOrWhiteSpace(p) ? "Free" : p)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(x => x.Value).ToList();

        // Signups per month, last 12 months (cumulative) for a simple growth line.
        var created = await _db.Tenants.Select(t => t.CreatedAt).ToListAsync();
        var start = monthStart.AddMonths(-11);
        int cum = created.Count(d => d < start);
        var labels = new string[12]; var values = new int[12];
        for (int i = 0; i < 12; i++) { var m = start.AddMonths(i); cum += created.Count(d => d >= m && d < m.AddMonths(1)); labels[i] = m.ToString("MMM"); values[i] = cum; }
        ViewBag.GrowthLabels = labels; ViewBag.GrowthValues = values;
        return View();
    }

    // ── Deliverability & abuse monitor (protects the shared sending reputation) ───
    public async Task<IActionResult> Deliverability()
    {
        ViewData["Title"] = "Deliverability";
        var since = DateTime.UtcNow.AddDays(-30);
        var tenants = await _db.Tenants.Select(t => new { t.Id, t.Name, t.IsActive }).ToListAsync();
        var rows = new List<DeliverabilityRow>();
        foreach (var t in tenants)
        {
            var delivered = await _db.SendLogs.CountAsync(s => s.TenantId == t.Id && s.Ok && s.SentAt >= since);
            if (delivered == 0) continue;
            var bounces = await _db.Suppressions.CountAsync(s => s.TenantId == t.Id && s.Reason == "bounce" && s.CreatedAt >= since);
            var complaints = await _db.Suppressions.CountAsync(s => s.TenantId == t.Id && s.Reason == "complaint" && s.CreatedAt >= since);
            rows.Add(new DeliverabilityRow
            {
                Id = t.Id, Name = t.Name, Active = t.IsActive, Delivered = delivered,
                BounceRate = Math.Round(100.0 * bounces / delivered, 2),
                ComplaintRate = Math.Round(100.0 * complaints / delivered, 2)
            });
        }
        // Worst offenders first (high complaint, then bounce).
        ViewBag.Rows = rows.OrderByDescending(r => r.ComplaintRate).ThenByDescending(r => r.BounceRate).ToList();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleTenant(int id)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t != null) { t.IsActive = !t.IsActive; await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    // ── Demo requests / sales leads (captured from the public /demo page) ─────────
    public async Task<IActionResult> Leads()
    {
        ViewData["Title"] = "Leads";
        ViewBag.Leads = await _db.DemoRequests
            .OrderByDescending(l => l.CreatedAt)
            .Take(300)
            .ToListAsync();
        ViewBag.NewCount = await _db.DemoRequests.CountAsync(l => !l.Handled);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLeadHandled(int id)
    {
        var l = await _db.DemoRequests.FindAsync(id);
        if (l != null) { l.Handled = !l.Handled; await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Leads));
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
