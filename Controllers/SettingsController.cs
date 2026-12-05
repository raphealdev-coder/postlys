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

    public async Task<IActionResult> Index(string? tab)
    {
        ViewData["Title"] = "Settings";
        var t = await Db.Tenants.FindAsync(TenantId);
        ViewBag.Tenant = t;
        ViewBag.CanEdit = Perm.CanManageKeys(Role);
        ViewBag.Tab = string.IsNullOrWhiteSpace(tab) ? "account" : tab.ToLowerInvariant();
        ViewBag.Suppressions = await Db.Suppressions
            .Where(s => s.TenantId == TenantId)
            .OrderByDescending(s => s.CreatedAt).Take(500).ToListAsync();
        ViewBag.SuppressionCount = await Db.Suppressions.CountAsync(s => s.TenantId == TenantId);
        ViewBag.TrackingCnameTarget = TrackingCnameTarget();
        ViewBag.Domains = await Db.SendingDomains.Where(d => d.TenantId == TenantId).OrderBy(d => d.Domain).ToListAsync();
        ViewBag.Socials = Branding.ParseSocial(t?.BrandSocialJson);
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

    // ───────────────────────── Branding ─────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveBranding(string? primary, string? secondary, string? emailBg,
        string? headingFont, string? bodyFont, string? logoUrl, string[]? socialNetwork, string[]? socialUrl)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            string Hex(string? v, string fallback) => System.Text.RegularExpressions.Regex.IsMatch((v ?? "").Trim(), "^#[0-9a-fA-F]{3,8}$") ? v!.Trim() : fallback;
            t.BrandPrimary = Hex(primary, t.BrandPrimary);
            t.BrandSecondary = Hex(secondary, t.BrandSecondary);
            t.BrandEmailBg = Hex(emailBg, t.BrandEmailBg);
            t.BrandHeadingFont = string.IsNullOrWhiteSpace(headingFont) ? t.BrandHeadingFont : headingFont.Trim();
            t.BrandBodyFont = string.IsNullOrWhiteSpace(bodyFont) ? t.BrandBodyFont : bodyFont.Trim();
            // A pasted logo URL only overrides an uploaded logo when no upload is stored.
            if (t.BrandLogoBytes == null) t.BrandLogoUrl = (logoUrl ?? "").Trim();
            // Social links: pair the parallel arrays, keep the ones with a URL.
            var socials = new List<Branding.Social>();
            if (socialNetwork != null && socialUrl != null)
                for (int i = 0; i < Math.Min(socialNetwork.Length, socialUrl.Length); i++)
                    if (!string.IsNullOrWhiteSpace(socialUrl[i]))
                        socials.Add(new Branding.Social((socialNetwork[i] ?? "link").Trim(), socialUrl[i].Trim()));
            t.BrandSocialJson = Branding.SerializeSocial(socials);
            await Db.SaveChangesAsync();
            TempData["Ok"] = "Branding saved — it now applies to every campaign and automation email.";
        }
        return RedirectToAction(nameof(Index), new { tab = "branding" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadLogo(IFormFile? file)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t == null) return RedirectToAction(nameof(Index), new { tab = "branding" });
        if (file == null || file.Length == 0) { TempData["Err"] = "Choose an image to upload."; return RedirectToAction(nameof(Index), new { tab = "branding" }); }
        if (file.Length > 2 * 1024 * 1024) { TempData["Err"] = "Logo must be under 2 MB."; return RedirectToAction(nameof(Index), new { tab = "branding" }); }
        var ct = (file.ContentType ?? "").ToLowerInvariant();
        if (ct is not ("image/png" or "image/jpeg" or "image/gif" or "image/webp")) { TempData["Err"] = "Use a PNG, JPG, GIF or WebP image."; return RedirectToAction(nameof(Index), new { tab = "branding" }); }
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        t.BrandLogoBytes = ms.ToArray();
        t.BrandLogoType = ct;
        t.BrandLogoUrl = $"{BaseUrl()}/brand/logo/{t.Id}?v={DateTime.UtcNow.Ticks}";  // cache-bust on each upload
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Logo uploaded.";
        return RedirectToAction(nameof(Index), new { tab = "branding" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveLogo()
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null) { t.BrandLogoBytes = null; t.BrandLogoType = ""; t.BrandLogoUrl = ""; await Db.SaveChangesAsync(); TempData["Ok"] = "Logo removed."; }
        return RedirectToAction(nameof(Index), new { tab = "branding" });
    }

    private string BaseUrl()
    {
        var b = _config["App:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(b)) return b.TrimEnd('/');
        return $"{Request.Scheme}://{Request.Host}";
    }

    // ───────────────────────── Currency & time zone ─────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveLocale(string? currency, string? timeZoneId)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            var cur = (currency ?? "").Trim().ToUpperInvariant();
            if (cur.Length is 3) t.DisplayCurrency = cur;
            if (!string.IsNullOrWhiteSpace(timeZoneId)) t.TimeZoneId = timeZoneId.Trim();
            await Db.SaveChangesAsync();
            TempData["Ok"] = "Currency & time zone saved.";
        }
        return RedirectToAction(nameof(Index), new { tab = "account" });
    }

    // ───────────────────────── Conversion attribution ─────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAttribution(int windowDays, bool attributeOnOpen, bool attributeOnClick,
        string? priority, bool prioritizeAutomation)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            t.AttributionWindowDays = Math.Clamp(windowDays, 1, 90);
            t.AttributeOnOpen = attributeOnOpen;
            t.AttributeOnClick = attributeOnClick || !attributeOnOpen; // never leave both off → default to click
            t.AttributeLastTouch = !string.Equals(priority, "first", StringComparison.OrdinalIgnoreCase);
            t.AttributePrioritizeAutomation = prioritizeAutomation;
            await Db.SaveChangesAsync();
            TempData["Ok"] = "Conversion attribution settings saved.";
        }
        return RedirectToAction(nameof(Index), new { tab = "attribution" });
    }

    // ───────────────────────── Deliverability (blocked domains + email health) ─────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveBlockedDomains(string? domains)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            var cleaned = (domains ?? "").Split(new[] { ',', '\n', '\r', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(d => d.ToLowerInvariant().TrimStart('@')).Where(d => d.Contains('.'))
                .Distinct().ToList();
            t.BlockedDomainsCsv = string.Join(",", cleaned);
            await Db.SaveChangesAsync();
            TempData["Ok"] = cleaned.Count == 0 ? "Blocked-domains list cleared." : $"Saved — {cleaned.Count} domain(s) will never be emailed.";
        }
        return RedirectToAction(nameof(Index), new { tab = "email" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEmailHealth(bool bounceProtection)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null) { t.BounceProtection = bounceProtection; await Db.SaveChangesAsync(); TempData["Ok"] = bounceProtection ? "Email Health Protection is on." : "Email Health Protection turned off."; }
        return RedirectToAction(nameof(Index), new { tab = "email" });
    }

    // ───────────────────────── WhatsApp ─────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestWhatsApp(string? number)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var t = await Db.Tenants.FindAsync(TenantId);
        if (t != null)
        {
            t.WhatsAppNumber = (number ?? "").Trim();
            t.WhatsAppRequested = true;
            await Db.SaveChangesAsync();
            await AuditAsync("whatsapp.requested", $"Requested WhatsApp setup for {t.WhatsAppNumber}");
            TempData["Ok"] = "Thanks — your WhatsApp request is in. We'll reach out to finish setup.";
        }
        return RedirectToAction(nameof(Index), new { tab = "whatsapp" });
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
