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
    private readonly IDnsVerifier _dns;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    public SettingsController(AppDbContext db, UserManager<ApplicationUser> users, ISuppressions suppress,
        IDnsVerifier dns, IWebHostEnvironment env, IConfiguration config)
        : base(db, users) { _suppress = suppress; _dns = dns; _env = env; _config = config; }

    /// <summary>The host customers should CNAME their tracking domain to (config App:TrackingCname, else the app host).</summary>
    private string TrackingCnameTarget()
    {
        var cfg = _config["App:TrackingCname"];
        if (!string.IsNullOrWhiteSpace(cfg)) return cfg.Trim().TrimEnd('.').ToLowerInvariant();
        var b = _config["App:BaseUrl"];
        return Uri.TryCreate(b, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : "app.postlys.com";
    }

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
        ViewBag.TrackingCnameTarget = TrackingCnameTarget();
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
    public async Task<IActionResult> SaveTrackingDomain(string domain)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            var clean = (domain ?? "").Trim().ToLowerInvariant();
            clean = System.Text.RegularExpressions.Regex.Replace(clean, @"^https?://", "");
            clean = clean.Split('/')[0].TrimEnd('.');
            if (clean.Length > 0 && !clean.Contains('.')) { TempData["Err"] = "Enter a full subdomain, e.g. click.yourbrand.com."; return RedirectToAction(nameof(Index)); }
            t.TrackingDomain = clean;
            t.TrackingDomainVerified = false;   // must re-verify after a change
            await Db.SaveChangesAsync();
            TempData["Ok"] = clean.Length == 0 ? "Tracking domain cleared — links use the default domain." : $"Saved. Add the CNAME, then click Verify.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyTrackingDomain()
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t == null || string.IsNullOrWhiteSpace(t.TrackingDomain)) { TempData["Err"] = "Set a tracking domain first."; return RedirectToAction(nameof(Index)); }

        bool ok;
        if (_env.IsDevelopment())
            ok = true;   // skip the real DNS check locally so the flow is testable
        else
        {
            var target = TrackingCnameTarget();
            var cnames = await _dns.CnameAsync(t.TrackingDomain);
            ok = cnames.Any(c => c == target || c.EndsWith("." + target) || c.EndsWith(target));
        }
        t.TrackingDomainVerified = ok;
        await Db.SaveChangesAsync();
        if (ok) await AuditAsync("tracking.verified", $"Verified tracking domain {t.TrackingDomain}");
        TempData[ok ? "Ok" : "Err"] = ok
            ? $"Verified — open & click links now use {t.TrackingDomain}."
            : $"Couldn't find a CNAME from {t.TrackingDomain} to {TrackingCnameTarget()} yet. DNS can take a while; try again.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveUtm(bool utmTracking, string? utmSource)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            t.UtmTracking = utmTracking;
            t.UtmSource = (utmSource ?? "").Trim();
            await Db.SaveChangesAsync();
            TempData["Ok"] = utmTracking ? "UTM link tracking is on — campaign links now carry UTM tags." : "UTM link tracking turned off.";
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
