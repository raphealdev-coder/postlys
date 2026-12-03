using System.Globalization;
using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Periodically evaluates automations with a "date" trigger (a date custom field, e.g. birthday) or a
/// "segment" trigger (entering a segment) and enrols the contacts that now qualify. Date triggers re-fire yearly
/// (300-day dedup); segment entry enrols a contact once.</summary>
public class AutomationTriggerScanner : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AutomationTriggerScanner> _log;
    public AutomationTriggerScanner(IServiceScopeFactory scopes, ILogger<AutomationTriggerScanner> log) { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(stop); }
            catch (Exception ex) { _log.LogError(ex, "Automation trigger scan failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(60), stop); } catch { }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var enroller = scope.ServiceProvider.GetRequiredService<IAutomationEnroller>();
        var segments = scope.ServiceProvider.GetRequiredService<ISegmentService>();

        var autos = await db.Automations.Where(a => a.Status == AutomationStatus.Active && (a.TriggerType == "date" || a.TriggerType == "segment")).ToListAsync(ct);
        foreach (var a in autos)
        {
            if (a.TriggerType == "date" && !string.IsNullOrWhiteSpace(a.DateField))
            {
                var target = DateTime.UtcNow.Date.AddDays(a.DateOffsetDays);  // fire DateOffsetDays before the date
                var contacts = await db.Contacts.Where(c => c.TenantId == a.TenantId && c.Subscribed)
                    .Select(c => new { c.Id, c.AttributesJson }).ToListAsync(ct);
                foreach (var c in contacts)
                {
                    var attrs = ContactAttributes.Parse(c.AttributesJson);
                    if (attrs.TryGetValue(a.DateField!, out var v) &&
                        DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) &&
                        dt.Month == target.Month && dt.Day == target.Day)
                    {
                        await enroller.EnrollContactIntoAsync(a.Id, c.Id, dedupDays: 300, ct);
                    }
                }
            }
            else if (a.TriggerType == "segment" && a.SegmentId is int sid)
            {
                var seg = await db.Segments.FirstOrDefaultAsync(s => s.Id == sid && s.TenantId == a.TenantId, ct);
                if (seg == null) continue;
                var matches = await segments.MatchAsync(a.TenantId, seg, ct);
                foreach (var c in matches)
                    await enroller.EnrollContactIntoAsync(a.Id, c.Id, dedupDays: null, ct);  // once per contact
            }
        }
    }
}
