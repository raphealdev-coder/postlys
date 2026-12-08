using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

public class DashboardController : AppBaseController
{
    public DashboardController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Overview";
        var now = DateTime.UtcNow;

        // Contacts
        var subscribed = await Db.Contacts.CountAsync(c => c.TenantId == TenantId && c.Subscribed);
        var unsubscribed = await Db.Contacts.CountAsync(c => c.TenantId == TenantId && !c.Subscribed);
        ViewBag.Subscribed = subscribed;
        ViewBag.Unsubscribed = unsubscribed;
        ViewBag.Contacts = subscribed + unsubscribed;

        // Revenue (primary currency = the one with the most)
        var purchases = await Db.Purchases.Where(p => p.TenantId == TenantId).Select(p => new { p.AmountMinor, p.Currency }).ToListAsync();
        var byCur = purchases.GroupBy(p => p.Currency).Select(g => new { Cur = g.Key, Total = g.Sum(x => x.AmountMinor) }).OrderByDescending(x => x.Total).ToList();
        ViewBag.RevenueMinor = byCur.FirstOrDefault()?.Total ?? 0L;
        ViewBag.RevenueCurrency = byCur.FirstOrDefault()?.Cur ?? "USD";

        // Deliverability metrics — last 30 days
        var since = now.AddDays(-30);
        var logs = await Db.SendLogs.Where(s => s.TenantId == TenantId && s.SentAt >= since)
            .Select(s => new { s.Ok, s.OpenedAt, s.ClickedAt }).ToListAsync();
        int delivered = logs.Count(l => l.Ok);
        int opened = logs.Count(l => l.OpenedAt != null);
        int clicked = logs.Count(l => l.ClickedAt != null);
        int unsub30 = await Db.Suppressions.CountAsync(s => s.TenantId == TenantId && s.Reason == "unsubscribe" && s.CreatedAt >= since);
        int bounce30 = await Db.Suppressions.CountAsync(s => s.TenantId == TenantId && s.Reason == "bounce" && s.CreatedAt >= since);
        int spam30 = await Db.Suppressions.CountAsync(s => s.TenantId == TenantId && s.Reason == "complaint" && s.CreatedAt >= since);
        double Rate(int n) => delivered > 0 ? 100.0 * n / delivered : 0;
        double openRate = Rate(opened), clickRate = Rate(clicked), unsubRate = Rate(unsub30), bounceRate = Rate(bounce30), spamRate = Rate(spam30);
        ViewBag.Delivered = delivered;
        ViewBag.OpenRate = openRate; ViewBag.ClickRate = clickRate; ViewBag.UnsubRate = unsubRate;
        ViewBag.BounceRate = bounceRate; ViewBag.SpamRate = spamRate;
        // Transparent score across the five metrics (bounce/spam come from SES feedback via the SNS webhook).
        int met = (openRate >= 20 ? 1 : 0) + (clickRate >= 1.2 ? 1 : 0) + (unsubRate <= 0.2 ? 1 : 0) + (bounceRate <= 0.3 ? 1 : 0) + (spamRate <= 0.05 ? 1 : 0);
        ViewBag.Score = delivered == 0 ? (int?)null : (int)Math.Round(100.0 * met / 5);

        // Subscribers growth — new contacts per month, last 12 months, cumulative line
        var created = await Db.Contacts.Where(c => c.TenantId == TenantId).Select(c => c.CreatedAt).ToListAsync();
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-11);
        int cum = created.Count(d => d < start);
        var labels = new string[12]; var values = new int[12];
        int newInWindow = 0;
        for (int i = 0; i < 12; i++)
        {
            var m = start.AddMonths(i);
            int added = created.Count(d => d >= m && d < m.AddMonths(1));
            cum += added; newInWindow += added;
            labels[i] = m.ToString("MMM"); values[i] = cum;
        }
        ViewBag.GrowthLabels = labels;
        ViewBag.GrowthValues = values;
        ViewBag.NewInWindow = newInWindow;

        // Active campaigns & automations
        ViewBag.ActiveCampaigns = await Db.Campaigns
            .Where(c => c.TenantId == TenantId && (c.Status == CampaignStatus.Scheduled || c.Status == CampaignStatus.Sending || c.Status == CampaignStatus.Testing))
            .OrderByDescending(c => c.CreatedAt).Take(5).ToListAsync();
        ViewBag.ActiveAutomations = await Db.Automations
            .Where(a => a.TenantId == TenantId && a.Status == AutomationStatus.Active)
            .OrderByDescending(a => a.CreatedAt).Take(5).ToListAsync();

        // Send quota — this calendar month vs the plan limit
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        ViewBag.SentThisMonth = await Db.SendLogs.CountAsync(s => s.TenantId == TenantId && s.Ok && s.SentAt >= monthStart);
        var tenant = await Db.Tenants.FindAsync(TenantId);
        ViewBag.SendLimit = tenant?.MonthlySendLimit ?? 2000;
        ViewBag.Plan = tenant?.Plan ?? "Free";

        ViewBag.ApiKey = await Db.ApiKeys.Where(k => k.TenantId == TenantId && !k.Revoked).Select(k => k.Key).FirstOrDefaultAsync();

        // Best time to send — from the last 90 days of opens, in the workspace's timezone.
        var openTimes = await Db.SendLogs
            .Where(s => s.TenantId == TenantId && s.OpenedAt != null && s.OpenedAt >= now.AddDays(-90))
            .Select(s => s.OpenedAt!.Value).ToListAsync();
        var (bestHour, bestDay, bestSample) = MailFlows.Services.SendTime.Best(openTimes, tenant?.TimeZoneId);
        ViewBag.BestHour = bestHour; ViewBag.BestDay = bestDay; ViewBag.BestSample = bestSample;

        // Onboarding checklist — real setup progress; the view hides it once every step is done.
        bool hasIdentity = !string.IsNullOrWhiteSpace(tenant?.PostalAddress);
        bool hasContacts = (subscribed + unsubscribed) > 0;
        bool hasCampaign = await Db.Campaigns.AnyAsync(c => c.TenantId == TenantId);
        bool hasSent = await Db.Campaigns.AnyAsync(c => c.TenantId == TenantId && c.Status == CampaignStatus.Sent);
        bool hasIntegration = await Db.ApiKeys.AnyAsync(k => k.TenantId == TenantId && k.LastUsedAt != null)
            || await Db.Contacts.AnyAsync(c => c.TenantId == TenantId && (c.Source == "api" || c.Source == "form"))
            || await Db.SignupForms.AnyAsync(f => f.TenantId == TenantId);
        ViewBag.Onboarding = new List<OnboardingStep>
        {
            new("Set your sender identity (name + address)", hasIdentity, "/settings"),
            new("Add your contacts", hasContacts, "/contacts"),
            new("Connect your store or site", hasIntegration, "/connect"),
            new("Create your first campaign", hasCampaign, "/campaigns/create"),
            new("Send a campaign", hasSent, "/campaigns"),
        };

        // ── Recommendations rail — personalised from the onboarding answers, hiding what's already done
        //    or dismissed. Mirrors Klaviyo's "Recommendations built just for you". ───────────────────
        var prof = await Db.OnboardingProfiles.FirstOrDefaultAsync(o => o.TenantId == TenantId);
        var dismissed = (prof?.DismissedRecsCsv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var category = string.IsNullOrWhiteSpace(prof?.BusinessType) ? "products" : prof!.BusinessType.ToLowerInvariant();
        var platform = prof?.Platform ?? "";
        var company = string.IsNullOrWhiteSpace(TenantName) ? "your customers" : TenantName;
        var channels = (prof?.Channels ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool hasForm = await Db.SignupForms.AnyAsync(f => f.TenantId == TenantId);
        bool hasAuto = await Db.Automations.AnyAsync(a => a.TenantId == TenantId);
        bool noContactsYet = string.Equals(prof?.ListSizeBand, "I don't have contacts yet", StringComparison.OrdinalIgnoreCase);
        string platformLabel = string.IsNullOrWhiteSpace(platform) || platform == "none" ? "your store or site" : platform;

        var recs = new List<Recommendation>();
        if (!hasIntegration)
            recs.Add(new("connect", $"Connect {platformLabel}", "Push customers and orders into Postlys so every signup shows up automatically.", "Set up", "/connect", "plug", false));
        if (!hasContacts && !noContactsYet)
            recs.Add(new("import", "Bring your existing subscribers in", "Import the customers already on your list so you can start sending right away.", "Import", "/contacts", "users", false));
        if (!hasForm)
            recs.Add(new("form", "Grow your list with a sign-up form", "Turn website visitors into subscribers with a pop-up or embedded form.", "Create form", "/forms", "inbox", false));
        if (!hasAuto)
            recs.Add(new("welcome", $"Welcome new subscribers to {company}", "A welcome automation greets new signups and drives that important first order.", "Build flow", "/automations", "shuffle", false));
        if (!hasCampaign)
            recs.Add(new("campaign", $"Introduce your world of {category}", "Send a first campaign that gives subscribers a reason to explore and shop.", "Create campaign", "/campaigns/create", "mail", false));
        if (channels.Contains("Text messaging"))
            recs.Add(new("sms", "Prepare text messaging for your customers", "SMS is coming to Postlys. Register your interest and we'll set you up first.", "Notify me", "/settings", "chat", true));
        ViewBag.Recommendations = recs.Where(r => !dismissed.Contains(r.Key)).Take(4).ToList();

        // ── Performance summary — conversions & revenue by channel, this 30 days vs the previous 30. ──
        var pStart = now.AddDays(-30); var pPrevStart = now.AddDays(-60);
        var perf = await Db.Purchases.Where(p => p.TenantId == TenantId && p.OccurredAt >= pPrevStart)
            .Select(p => new { p.AmountMinor, p.Currency, p.OccurredAt, p.CampaignId, p.AutomationId }).ToListAsync();
        var perfCur = perf.GroupBy(p => p.Currency).Select(g => new { g.Key, T = g.Sum(x => x.AmountMinor) })
            .OrderByDescending(x => x.T).FirstOrDefault()?.Key ?? (byCur.FirstOrDefault()?.Cur ?? "USD");
        var cur = perf.Where(p => p.Currency == perfCur).ToList();
        var thisP = cur.Where(p => p.OccurredAt >= pStart).ToList();
        var prevP = cur.Where(p => p.OccurredAt >= pPrevStart && p.OccurredAt < pStart).ToList();
        ViewBag.PerfCurrency = perfCur;
        ViewBag.PerfThisConv = thisP.Count;
        ViewBag.PerfPrevConv = prevP.Count;
        ViewBag.PerfThisRev = thisP.Sum(p => p.AmountMinor);
        ViewBag.PerfPrevRev = prevP.Sum(p => p.AmountMinor);
        ViewBag.PerfAttributed = thisP.Count(p => p.CampaignId != null || p.AutomationId != null);
        ViewBag.PerfCampConv = thisP.Count(p => p.CampaignId != null);
        ViewBag.PerfCampRev = thisP.Where(p => p.CampaignId != null).Sum(p => p.AmountMinor);
        ViewBag.PerfFlowConv = thisP.Count(p => p.AutomationId != null && p.CampaignId == null);
        ViewBag.PerfFlowRev = thisP.Where(p => p.AutomationId != null && p.CampaignId == null).Sum(p => p.AmountMinor);
        ViewBag.PerfDirectConv = thisP.Count(p => p.CampaignId == null && p.AutomationId == null);
        ViewBag.PerfDirectRev = thisP.Where(p => p.CampaignId == null && p.AutomationId == null).Sum(p => p.AmountMinor);
        ViewBag.PerfChannels = channels.ToList();   // channels the workspace picked at onboarding
        return View();
    }

    /// <summary>Hide a dashboard recommendation card (persisted per workspace on the onboarding profile).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DismissRecommendation(string key)
    {
        key = (key ?? "").Trim();
        if (!string.IsNullOrEmpty(key))
        {
            var prof = await Db.OnboardingProfiles.FirstOrDefaultAsync(o => o.TenantId == TenantId);
            if (prof != null)
            {
                var set = (prof.DismissedRecsCsv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
                if (set.Add(key)) { prof.DismissedRecsCsv = string.Join(",", set); await Db.SaveChangesAsync(); }
            }
        }
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>One personalised next-step card on the dashboard. <paramref name="ComingSoon"/> marks a channel
/// that isn't live yet (shown muted, "notify me" instead of a real action).</summary>
public record Recommendation(string Key, string Title, string Blurb, string Cta, string Url, string Icon, bool ComingSoon);

/// <summary>One getting-started step shown on the dashboard until it's complete.</summary>
public record OnboardingStep(string Label, bool Done, string Url);
