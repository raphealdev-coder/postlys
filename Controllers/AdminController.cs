using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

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
        ViewData["Title"] = t.Name;
        ViewBag.Tenant = t;
        ViewBag.Users = await _db.Users.Where(u => u.TenantId == id)
            .Select(u => new { u.Id, u.Email, u.FullName, u.WorkspaceRole, u.EmailConfirmed, u.CreatedAt })
            .ToListAsync();
        ViewBag.Contacts = await _db.Contacts.CountAsync(c => c.TenantId == id);
        ViewBag.Campaigns = await _db.Campaigns.CountAsync(c => c.TenantId == id);
        ViewBag.Sends = await _db.SendLogs.CountAsync(s => s.TenantId == id && s.Ok);
        return View();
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
