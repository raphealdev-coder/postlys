using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>The Personalization hub — "four decisions, made for each customer" (WHO / WHAT / WHEN / CONTROL).
/// This page doesn't own any new engine: it surfaces the personalization features Postlys already ships
/// (RFM smart segments, AI email writing, per-subscriber send-time optimisation, pre-send preview) under one
/// roof, with an honest results readout (revenue actually attributed to Postlys) and data-driven next moves.</summary>
public class PersonalizationController : AppBaseController
{
    private readonly ISegmentService _seg;
    public PersonalizationController(AppDbContext db, UserManager<ApplicationUser> users, ISegmentService seg)
        : base(db, users) { _seg = seg; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Personalization";
        var now = DateTime.UtcNow;
        var tenant = await Db.Tenants.FindAsync(TenantId);

        // ── WHO: RFM smart segments (counts per label + how many the workspace has already saved) ──
        var rfm = await _seg.RfmCountsAsync(TenantId);
        int RfmCount(string k) => rfm.TryGetValue(k, out var n) ? n : 0;
        var savedSegs = await Db.Segments.Where(s => s.TenantId == TenantId).Select(s => s.RulesJson).ToListAsync();
        int rfmSegsSaved = savedSegs.Count(j => (j ?? "").Contains("\"rfm\""));
        ViewBag.Rfm = rfm;
        ViewBag.RfmSegsSaved = rfmSegsSaved;

        // ── WHEN: per-subscriber send-time optimisation + the workspace's best hour/day ──
        int stoCampaigns = await Db.Campaigns.CountAsync(c => c.TenantId == TenantId && c.SendTimeOptimize);
        var openTimes = await Db.SendLogs
            .Where(s => s.TenantId == TenantId && s.OpenedAt != null && s.OpenedAt >= now.AddDays(-90))
            .Select(s => s.OpenedAt!.Value).ToListAsync();
        var (bestHour, bestDay, bestSample) = SendTime.Best(openTimes, tenant?.TimeZoneId);
        ViewBag.StoCampaigns = stoCampaigns;
        ViewBag.BestHour = bestHour; ViewBag.BestDay = bestDay; ViewBag.BestSample = bestSample;

        // ── WHAT: AI email writing + product catalogue (available once a store/catalogue is connected) ──
        int products = await Db.Products.CountAsync(p => p.TenantId == TenantId);
        ViewBag.Products = products;

        // ── Results readout — revenue ACTUALLY attributed to Postlys (campaign/automation), last 30 days.
        //    Deliberately honest: no fabricated "vs control" uplift. Per-order + per-recipient where known. ──
        var pStart = now.AddDays(-30);
        var attr = await Db.Purchases
            .Where(p => p.TenantId == TenantId && p.OccurredAt >= pStart && (p.CampaignId != null || p.AutomationId != null))
            .Select(p => new { p.AmountMinor, p.Currency }).ToListAsync();
        var curGroup = attr.GroupBy(p => p.Currency).Select(g => new { Cur = g.Key, Total = g.Sum(x => x.AmountMinor), Count = g.Count() })
            .OrderByDescending(x => x.Total).FirstOrDefault();
        long attrRev = curGroup?.Total ?? 0L;
        int attrOrders = curGroup?.Count ?? 0;
        string attrCur = curGroup?.Cur ?? "USD";
        int recipients30 = await Db.SendLogs.CountAsync(s => s.TenantId == TenantId && s.Ok && s.SentAt >= pStart);
        ViewBag.AttrRev = attrRev;
        ViewBag.AttrOrders = attrOrders;
        ViewBag.AttrCur = attrCur;
        ViewBag.PerOrderMinor = attrOrders > 0 ? attrRev / attrOrders : 0L;
        ViewBag.PerRecipientMinor = recipients30 > 0 ? attrRev / recipients30 : 0L;
        ViewBag.Recipients30 = recipients30;

        // ── "Your next best moves" — concrete, data-driven actions from the above ──
        var moves = new List<Move>();
        int atRisk = RfmCount("at_risk"), lost = RfmCount("lost"), vip = RfmCount("vip"), loyal = RfmCount("loyal");
        if (atRisk > 0)
            moves.Add(new("Win back your at-risk customers", $"{atRisk:N0} good customers are going quiet. Create the At-risk segment and send a win-back offer.", "Create segment", "/segments", "clock"));
        if (lost > 0)
            moves.Add(new("Re-engage lost customers", $"{lost:N0} haven't bought in a long time. A last-chance campaign can reactivate some of them.", "Create segment", "/segments", "flag"));
        if (vip > 0)
            moves.Add(new($"Reward your {vip:N0} VIPs", "Your best buyers respond to early access and perks. Target the VIPs segment with something exclusive.", "Target VIPs", "/segments", "sparkle"));
        if (stoCampaigns == 0 && bestHour != null)
            moves.Add(new("Turn on send-time optimisation", "Let Postlys deliver each campaign at every subscriber's best hour. Tick “Send at each subscriber's best time” on your next campaign.", "New campaign", "/campaigns/create", "clock"));
        if (products > 0)
            moves.Add(new("Add product picks to your welcome flow", "Greet new subscribers with products from your catalogue to drive that first order.", "Build flow", "/automations", "cart"));
        if (rfmSegsSaved == 0)
            moves.Add(new("Create your smart segments", "One click turns your customers into ready-to-target groups (VIPs, Loyal, At-risk and more).", "Open Segments", "/segments", "filter"));
        moves.Add(new("Let AI write your next email", "Describe what you want to say and Postlys drafts the subject and design in your brand voice.", "Write with AI", "/campaigns/create", "sparkle"));
        ViewBag.Moves = moves.Take(4).ToList();

        return View();
    }
}

/// <summary>One "next best move" card on the Personalization hub.</summary>
public record Move(string Title, string Blurb, string Cta, string Url, string Icon);
