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

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ICampaignSender>();
        var now = DateTime.UtcNow;

        // 1. Scheduled campaigns whose time has arrived → send (A/B tests start their test portion).
        var due = await db.Campaigns
            .Where(c => c.Status == CampaignStatus.Scheduled && c.ScheduledAt != null && c.ScheduledAt <= now)
            .Select(c => new { c.Id, c.IsAbTest, c.AbSubjectB }).Take(20).ToListAsync(ct);
        foreach (var c in due)
        {
            _log.LogInformation("Sending scheduled campaign {Id}", c.Id);
            if (c.IsAbTest && !string.IsNullOrWhiteSpace(c.AbSubjectB)) await sender.SendAbTestAsync(c.Id, ct);
            else await sender.SendAsync(c.Id, ct);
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
