using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Workspace settings: the sender identity (name + postal address) that every email footer must carry,
/// plus the suppression list (who has opted out / bounced / complained). Owner & Admin only.</summary>
public class SettingsController : AppBaseController
{
    private readonly ISuppressions _suppress;
    public SettingsController(AppDbContext db, UserManager<ApplicationUser> users, ISuppressions suppress)
        : base(db, users) { _suppress = suppress; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Settings";
        var t = await Db.Tenants.FindAsync(TenantId);
        ViewBag.Tenant = t;
        ViewBag.CanEdit = Perm.CanManageKeys(Role);
        ViewBag.Suppressions = await Db.Suppressions
            .Where(s => s.TenantId == TenantId)
            .OrderByDescending(s => s.CreatedAt).Take(500).ToListAsync();
        ViewBag.SuppressionCount = await Db.Suppressions.CountAsync(s => s.TenantId == TenantId);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveIdentity(string orgName, string postalAddress)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            t.OrgName = (orgName ?? "").Trim();
            t.PostalAddress = (postalAddress ?? "").Trim();
            await Db.SaveChangesAsync();
            TempData["Ok"] = "Sender identity saved — it now appears in every email footer.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAi(string provider, string? key, string? model)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            if (provider is "anthropic" or "openai")
            {
                t.AiProvider = provider;
                if (!string.IsNullOrWhiteSpace(key)) t.AiKey = key.Trim();  // only overwrite when a new key is entered
                t.AiModel = (model ?? "").Trim();
                TempData["Ok"] = string.IsNullOrWhiteSpace(t.AiKey) ? "Pick a provider and paste your API key to finish." : "AI assistant connected.";
            }
            else { t.AiProvider = ""; t.AiKey = ""; t.AiModel = ""; TempData["Ok"] = "AI assistant disconnected."; }
            await Db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Suppress(string email)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        if (!string.IsNullOrWhiteSpace(email) && email.Contains('@'))
        {
            await _suppress.UnsubscribeAsync(TenantId, email, "manual");
            TempData["Ok"] = $"{email.Trim().ToLower()} added to your suppression list.";
        }
        else TempData["Err"] = "Enter a valid email to suppress.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Unsuppress(string email)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        await _suppress.ResubscribeAsync(TenantId, email);
        TempData["Ok"] = $"{(email ?? "").Trim().ToLower()} removed — they can receive email again.";
        return RedirectToAction(nameof(Index));
    }
}
