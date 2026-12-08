using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>The post-signup setup wizard. One action per step (GET renders, POST saves + advances). Answers live
/// in <see cref="OnboardingProfile"/>; a workspace is gated here (see <see cref="AppBaseController"/>) until it
/// finishes or skips the plan step, which stamps <see cref="Tenant.OnboardingCompletedAt"/>. Modelled on Klaviyo's
/// account-setup flow — see docs/klaviyo-onboarding-spec.md.</summary>
public class OnboardingController : AppBaseController
{
    public OnboardingController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    // The ordered steps + the predicate that marks each "answered" (drives resume).
    private static readonly (string Action, Func<OnboardingProfile, bool> Done)[] Steps =
    {
        ("BusinessCategory", p => !string.IsNullOrWhiteSpace(p.BusinessType)),
        ("BusinessFocus",    p => !string.IsNullOrWhiteSpace(p.Focus)),
        ("Platform",         p => !string.IsNullOrWhiteSpace(p.Platform)),
        ("ListSize",         p => !string.IsNullOrWhiteSpace(p.ListSizeBand)),
        ("MailingAddress",   p => !string.IsNullOrWhiteSpace(p.BusinessAddress)),
        ("SenderInfo",       p => !string.IsNullOrWhiteSpace(p.SenderEmail)),
        ("Channels",         p => !string.IsNullOrWhiteSpace(p.Channels)),
    };

    private async Task<OnboardingProfile> ProfileAsync()
    {
        var p = await Db.OnboardingProfiles.FirstOrDefaultAsync(x => x.TenantId == TenantId);
        if (p == null)
        {
            var tenant = await Db.Tenants.FindAsync(TenantId);
            p = new OnboardingProfile
            {
                TenantId = TenantId,
                CompanyName = tenant?.Name ?? "",
                SenderName = tenant?.Name ?? "",
            };
            Db.OnboardingProfiles.Add(p);
            await Db.SaveChangesAsync();
        }
        return p;
    }

    private async Task SaveAsync(OnboardingProfile p)
    {
        p.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
    }

    /// <summary>Resume: send the user to the first unanswered step, or the plan step once every step is answered.</summary>
    public async Task<IActionResult> Index()
    {
        var p = await ProfileAsync();
        foreach (var s in Steps)
            if (!s.Done(p)) return RedirectToAction(s.Action);
        return RedirectToAction(nameof(Plan));
    }

    private void Prep(OnboardingProfile p, int stepIndex)
    {
        ViewBag.Step = stepIndex + 1;       // 1-based for display
        ViewBag.TotalSteps = Steps.Length + 1; // + plan step
        ViewBag.Profile = p;
    }

    // ── Step 1 — Business category ───────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> BusinessCategory() { var p = await ProfileAsync(); Prep(p, 0); return View(p); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BusinessCategory(string primaryActivity, string businessType)
    {
        var p = await ProfileAsync();
        if (string.IsNullOrWhiteSpace(businessType)) { TempData["Err"] = "Pick a business type to continue."; return RedirectToAction(nameof(BusinessCategory)); }
        p.PrimaryActivity = (primaryActivity ?? "").Trim();
        p.BusinessType = businessType.Trim();
        await SaveAsync(p);
        return RedirectToAction(nameof(BusinessFocus));
    }

    // ── Step 2 — Business focus (multi, max 3) ───────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> BusinessFocus() { var p = await ProfileAsync(); Prep(p, 1); return View(p); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BusinessFocus(string[] focus)
    {
        var p = await ProfileAsync();
        var picks = (focus ?? Array.Empty<string>()).Where(f => !string.IsNullOrWhiteSpace(f)).Take(3).ToArray();
        if (picks.Length == 0) { TempData["Err"] = "Select at least one focus."; return RedirectToAction(nameof(BusinessFocus)); }
        p.Focus = string.Join(",", picks);
        await SaveAsync(p);
        return RedirectToAction(nameof(Platform));
    }

    // ── Step 3 — Primary platform ────────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> Platform() { var p = await ProfileAsync(); Prep(p, 2); return View(p); }

    [HttpPost, ValidateAntiForgeryToken, ActionName("Platform")]
    public async Task<IActionResult> PlatformPost(string platform)
    {
        var p = await ProfileAsync();
        if (string.IsNullOrWhiteSpace(platform)) { TempData["Err"] = "Choose a platform (or “I don’t use one”)."; return RedirectToAction(nameof(Platform)); }
        p.Platform = platform.Trim();
        await SaveAsync(p);
        return RedirectToAction(nameof(ListSize));
    }

    // ── Step 4 — List size ───────────────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> ListSize() { var p = await ProfileAsync(); Prep(p, 3); return View(p); }

    [HttpPost, ValidateAntiForgeryToken, ActionName("ListSize")]
    public async Task<IActionResult> ListSizePost(string listSizeBand)
    {
        var p = await ProfileAsync();
        if (string.IsNullOrWhiteSpace(listSizeBand)) { TempData["Err"] = "Pick a range to continue."; return RedirectToAction(nameof(ListSize)); }
        p.ListSizeBand = listSizeBand.Trim();
        await SaveAsync(p);
        return RedirectToAction(nameof(MailingAddress));
    }

    // ── Step 5 — Business name & address ─────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> MailingAddress() { var p = await ProfileAsync(); Prep(p, 4); return View(p); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MailingAddress(string companyName, string businessAddress)
    {
        var p = await ProfileAsync();
        if (string.IsNullOrWhiteSpace(companyName)) { TempData["Err"] = "Your business name is required."; return RedirectToAction(nameof(MailingAddress)); }
        if (string.IsNullOrWhiteSpace(businessAddress)) { TempData["Err"] = "A physical address is required for anti-spam compliance."; return RedirectToAction(nameof(MailingAddress)); }
        p.CompanyName = companyName.Trim();
        p.BusinessAddress = businessAddress.Trim();
        await SaveAsync(p);
        return RedirectToAction(nameof(SenderInfo));
    }

    // ── Step 6 — Sender information ───────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> SenderInfo() { var p = await ProfileAsync(); Prep(p, 5); return View(p); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SenderInfo(string senderName, string senderEmail)
    {
        var p = await ProfileAsync();
        senderEmail = (senderEmail ?? "").Trim();
        if (string.IsNullOrWhiteSpace(senderEmail) || !senderEmail.Contains('@') || !senderEmail.Contains('.'))
        { TempData["Err"] = "Enter a valid sender email address."; return RedirectToAction(nameof(SenderInfo)); }
        p.SenderName = (senderName ?? "").Trim();
        p.SenderEmail = senderEmail;
        await SaveAsync(p);
        return RedirectToAction(nameof(Channels));
    }

    // ── Step 7 — Choose channels (multi) ─────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> Channels() { var p = await ProfileAsync(); Prep(p, 6); return View(p); }

    [HttpPost, ValidateAntiForgeryToken, ActionName("Channels")]
    public async Task<IActionResult> ChannelsPost(string[] channels)
    {
        var p = await ProfileAsync();
        var picks = (channels ?? Array.Empty<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).ToArray();
        if (picks.Length == 0) { TempData["Err"] = "Pick at least one channel."; return RedirectToAction(nameof(Channels)); }
        p.Channels = string.Join(",", picks);
        await SaveAsync(p);
        return RedirectToAction(nameof(Plan));
    }

    // ── Step 8 — Plan recommendation ─────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> Plan()
    {
        var p = await ProfileAsync();
        ViewBag.Step = Steps.Length + 1;
        ViewBag.TotalSteps = Steps.Length + 1;
        ViewBag.Profile = p;
        var tenant = await Db.Tenants.FindAsync(TenantId);
        ViewBag.CurrentPlan = tenant?.Plan ?? "Free";
        return View(p);
    }

    /// <summary>Select a plan (or keep Free) and finish onboarding. Applies side-effects (sender identity +
    /// CAN-SPAM address) then redirects: paid plans go to checkout, Free/skip straight to the dashboard.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(string? plan, bool skip = false)
    {
        var p = await ProfileAsync();
        var tenant = await Db.Tenants.FindAsync(TenantId);
        if (tenant == null) return RedirectToAction("Index", "Dashboard");

        // Side-effects: carry the answers into the places the app already uses them.
        if (!string.IsNullOrWhiteSpace(p.CompanyName)) { tenant.Name = p.CompanyName; tenant.OrgName = p.CompanyName; }
        if (!string.IsNullOrWhiteSpace(p.BusinessAddress)) tenant.PostalAddress = p.BusinessAddress; // CAN-SPAM footer
        tenant.OnboardingCompletedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        await AuditAsync("onboarding.completed", $"Finished setup ({p.BusinessType}, {p.Platform})");

        // A paid plan → hand off to Billing checkout (Squad). Free/skip → dashboard.
        var canonical = PlanLimits.Canonical(plan);
        if (!skip && canonical != null && PlanLimits.IsPayable(canonical))
            return RedirectToAction("Subscribe", "Billing", new { plan = canonical });

        TempData["Ok"] = "You're all set — welcome to Postlys! 🎉";
        return RedirectToAction("Index", "Dashboard");
    }
}
