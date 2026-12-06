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
        return View();
    }
}

/// <summary>One getting-started step shown on the dashboard until it's complete.</summary>
public record OnboardingStep(string Label, bool Done, string Url);
