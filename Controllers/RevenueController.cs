using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>One row of "revenue by email" — a campaign or automation with its attributed orders + total.</summary>
public class RevRow { public string Name { get; set; } = ""; public int Orders { get; set; } public long Minor { get; set; } }

/// <summary>Revenue analytics: orders reported via the API, attributed to the email that drove them.</summary>
public class RevenueController : AppBaseController
{
    public RevenueController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index(int days = 30, string? currency = null)
    {
        ViewData["Title"] = "Revenue";
        var from = days <= 0 ? DateTime.UnixEpoch : DateTime.UtcNow.AddDays(-days);
        var all = await Db.Purchases.Where(p => p.TenantId == TenantId && p.OccurredAt >= from).ToListAsync();

        var byCur = all.GroupBy(p => p.Currency).Select(g => new { Cur = g.Key, Total = g.Sum(x => x.AmountMinor) })
            .OrderByDescending(x => x.Total).ToList();
        var cur = currency ?? byCur.FirstOrDefault()?.Cur ?? "USD";
        ViewBag.Currencies = byCur.Select(x => x.Cur).ToList();
        ViewBag.Currency = cur;
        ViewBag.Days = days;

        var ps = all.Where(p => p.Currency == cur).ToList();
        ViewBag.TotalMinor = ps.Sum(p => p.AmountMinor);
        ViewBag.Orders = ps.Count;
        var attributed = ps.Where(p => p.CampaignId != null || p.AutomationId != null).ToList();
        ViewBag.AttributedMinor = attributed.Sum(p => p.AmountMinor);
        ViewBag.AttributedOrders = attributed.Count;

        var campIds = ps.Where(p => p.CampaignId != null).Select(p => p.CampaignId!.Value).Distinct().ToList();
        var campNames = await Db.Campaigns.Where(c => c.TenantId == TenantId && campIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        ViewBag.ByCampaign = ps.Where(p => p.CampaignId != null).GroupBy(p => p.CampaignId!.Value)
            .Select(g => new RevRow { Name = campNames.TryGetValue(g.Key, out var n) ? n : "(deleted campaign)", Orders = g.Count(), Minor = g.Sum(x => x.AmountMinor) })
            .OrderByDescending(r => r.Minor).ToList();

        var autoIds = ps.Where(p => p.AutomationId != null).Select(p => p.AutomationId!.Value).Distinct().ToList();
        var autoNames = await Db.Automations.Where(a => a.TenantId == TenantId && autoIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name);
        ViewBag.ByAutomation = ps.Where(p => p.AutomationId != null).GroupBy(p => p.AutomationId!.Value)
            .Select(g => new RevRow { Name = autoNames.TryGetValue(g.Key, out var n) ? n : "(deleted automation)", Orders = g.Count(), Minor = g.Sum(x => x.AmountMinor) })
            .OrderByDescending(r => r.Minor).ToList();

        var direct = ps.Where(p => p.CampaignId == null && p.AutomationId == null).ToList();
        ViewBag.DirectMinor = direct.Sum(p => p.AmountMinor);
        ViewBag.DirectOrders = direct.Count;

        ViewBag.ApiKey = await Db.ApiKeys.Where(k => k.TenantId == TenantId && !k.Revoked).Select(k => k.Key).FirstOrDefaultAsync();
        return View();
    }
}
