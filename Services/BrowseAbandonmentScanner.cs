using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Watches onsite "viewed_product" pixel events (SiteEvents) from identified visitors. When a shopper
/// looked at a product but hasn't bought or started a checkout within the browse window (default 120 min,
/// overridable via config "BrowseAbandon:DelayMinutes") and the workspace has an active "browse.abandoned"
/// automation, it enrols them into that flow — after writing the viewed product's URL/title onto the contact so the
/// emails can use {{browsed_url}} and {{browsed_title}}. Enrolment is de-duped per contact by the enroller, so a
/// shopper enters each browse flow at most once. Shoppers with an open cart are left to the cart-recovery flow.</summary>
public class BrowseAbandonmentScanner : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BrowseAbandonmentScanner> _log;
    private readonly int _delayMinutes;

    public BrowseAbandonmentScanner(IServiceScopeFactory scopes, ILogger<BrowseAbandonmentScanner> log, IConfiguration cfg)
    {
        _scopes = scopes; _log = log;
        _delayMinutes = cfg.GetValue<int?>("BrowseAbandon:DelayMinutes") ?? 120;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(stop); }
            catch (Exception ex) { _log.LogError(ex, "Browse-abandonment scan failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(60), stop); } catch { }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var enroller = scope.ServiceProvider.GetRequiredService<IAutomationEnroller>();
        var suppress = scope.ServiceProvider.GetRequiredService<ISuppressions>();

        // Only tenants with an active browse-abandonment flow are worth scanning.
        var tenantIds = await db.Automations
            .Where(a => a.Status == AutomationStatus.Active && a.TriggerType == "browse.abandoned")
            .Select(a => a.TenantId).Distinct().ToListAsync(ct);
        if (tenantIds.Count == 0) return;

        var now = DateTime.UtcNow;
        var cutoff = now.AddMinutes(-_delayMinutes);   // the view must be at least this old (the "wait")
        var lookback = now.AddHours(-24);              // …but not ancient — don't resurrect day-old browsing

        // Candidate product views: identified, within the window, from a scanned tenant. The enroller de-dupes
        // per contact, so reprocessing the same visitor on a later tick never double-sends.
        var events = await db.SiteEvents
            .Where(e => tenantIds.Contains(e.TenantId) && e.Type == "viewed_product"
                && e.Email != null && e.OccurredAt > lookback && e.OccurredAt <= cutoff)
            .OrderByDescending(e => e.OccurredAt)
            .Take(500).ToListAsync(ct);
        if (events.Count == 0) return;

        // One enrolment per (tenant, email): keep only their most recent qualifying view.
        var latest = events
            .GroupBy(e => (e.TenantId, Email: e.Email!.ToLowerInvariant()))
            .Select(g => g.First())   // already ordered newest-first
            .Take(200).ToList();

        foreach (var ev in latest)
        {
            var email = ev.Email!.Trim().ToLowerInvariant();
            if (email.Length == 0) continue;

            if (await suppress.IsBlockedAsync(ev.TenantId, email, marketing: true)) continue;

            // Bought since the view? Then it's not an abandonment.
            if (await db.Purchases.AnyAsync(p => p.TenantId == ev.TenantId && p.Email == email && p.OccurredAt >= ev.OccurredAt, ct))
                continue;

            // Has an open cart? Leave them to the cart-recovery flow instead.
            if (await db.Carts.AnyAsync(c => c.TenantId == ev.TenantId && c.Email == email && c.Status == CartStatus.Open, ct))
                continue;

            // Find or create the contact so there's someone to enrol and personalize against.
            var contact = await db.Contacts.FirstOrDefaultAsync(c => c.TenantId == ev.TenantId && c.Email == email, ct);
            if (contact == null)
            {
                contact = new Contact { TenantId = ev.TenantId, Email = email, Source = "browse", Subscribed = true };
                db.Contacts.Add(contact);
                await db.SaveChangesAsync(ct);
            }
            if (!contact.Subscribed) continue;

            // Stash the browsed product as merge fields the emails can use.
            var attrs = ContactAttributes.Parse(contact.AttributesJson);
            attrs["browsed_url"] = ev.Url;
            attrs["browsed_title"] = string.IsNullOrWhiteSpace(ev.Title) ? "what you were looking at" : ev.Title;
            contact.AttributesJson = ContactAttributes.Serialize(attrs);
            await db.SaveChangesAsync(ct);

            await enroller.EnrollOnTriggerAsync(ev.TenantId, contact.Id, "browse.abandoned", ct);
            _log.LogInformation("Browse abandoned → enrolled {Email} (viewed {Url})", email, ev.Url);
        }
    }
}
