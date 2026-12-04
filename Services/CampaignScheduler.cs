using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Sends scheduled campaigns when their time arrives. Polls every 30s for Status=Scheduled campaigns
/// whose ScheduledAt is due, then hands each to the campaign sender (which flips it to Sending → Sent).</summary>
public class CampaignScheduler : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CampaignScheduler> _log;
    public CampaignScheduler(IServiceScopeFactory scopes, ILogger<CampaignScheduler> log) { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(stop); }
            catch (Exception ex) { _log.LogError(ex, "Campaign scheduler tick failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), stop); } catch { }
        }
    }

    /// <summary>Next run time for a recurring schedule. Catches up past missed slots so it never falls behind.</summary>
    private static DateTime Advance(DateTime from, string interval)
    {
        var next = interval.ToLowerInvariant() switch
        {
            "daily" => from.AddDays(1),
            "weekly" => from.AddDays(7),
            "monthly" => from.AddMonths(1),
            _ => from.AddDays(7)
        };
        var now = DateTime.UtcNow;
        int guard = 0;
        while (next <= now && guard++ < 1000)
            next = interval.ToLowerInvariant() switch { "daily" => next.AddDays(1), "monthly" => next.AddMonths(1), _ => next.AddDays(7) };
        return next;
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ICampaignSender>();
        var now = DateTime.UtcNow;

        // 1. Scheduled campaigns whose time has arrived. A one-off sends itself; a recurring one spawns a sent
        //    instance (its own report) and reschedules the parent for the next period.
        var due = await db.Campaigns
            .Where(c => c.Status == CampaignStatus.Scheduled && c.ScheduledAt != null && c.ScheduledAt <= now)
            .Take(20).ToListAsync(ct);
        foreach (var c in due)
        {
            if (!string.IsNullOrWhiteSpace(c.RecurInterval))
            {
                var inst = new Campaign
                {
                    TenantId = c.TenantId, Name = $"{c.Name} — {now:d MMM yyyy}", Subject = c.Subject, Preheader = c.Preheader,
                    FromName = c.FromName, FromEmail = c.FromEmail, BodyHtml = c.BodyHtml, DesignJson = c.DesignJson,
                    ListId = c.ListId, SegmentId = c.SegmentId, Status = CampaignStatus.Draft,
                    IsAbTest = c.IsAbTest, AbSubjectB = c.AbSubjectB, AbTestPercent = c.AbTestPercent,
                    AbWinnerMetric = c.AbWinnerMetric, AbTestHours = c.AbTestHours
                };
                db.Campaigns.Add(inst);
                await db.SaveChangesAsync(ct);
                _log.LogInformation("Recurring campaign {Id} → instance {InstId} ({Interval})", c.Id, inst.Id, c.RecurInterval);
                if (inst.IsAbTest && !string.IsNullOrWhiteSpace(inst.AbSubjectB)) await sender.SendAbTestAsync(inst.Id, ct);
                else await sender.SendAsync(inst.Id, ct);
                c.ScheduledAt = Advance(c.ScheduledAt!.Value, c.RecurInterval);   // parent stays Scheduled for next period
                await db.SaveChangesAsync(ct);
            }
            else
            {
                _log.LogInformation("Sending scheduled campaign {Id}", c.Id);
                if (c.IsAbTest && !string.IsNullOrWhiteSpace(c.AbSubjectB)) await sender.SendAbTestAsync(c.Id, ct);
                else await sender.SendAsync(c.Id, ct);
            }
        }

        // 2. A/B tests whose window has elapsed → pick a winner and send to the rest.
        var testing = await db.Campaigns
            .Where(c => c.Status == CampaignStatus.Testing && c.AbTestStartedAt != null)
            .Select(c => new { c.Id, c.AbTestStartedAt, c.AbTestHours }).Take(20).ToListAsync(ct);
        foreach (var c in testing)
        {
            if (c.AbTestStartedAt!.Value.AddHours(c.AbTestHours) <= now)
            {
                _log.LogInformation("Finalizing A/B campaign {Id}", c.Id);
                await sender.FinalizeAbAsync(c.Id, ct);
            }
        }
    }
}
