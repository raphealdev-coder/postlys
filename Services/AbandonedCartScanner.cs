using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Watches open carts. When one has sat idle past the abandonment window (default 60 min, overridable via
/// config "AbandonedCart:DelayMinutes") and the workspace has an active "cart.abandoned" automation, it enrols the
/// shopper into that recovery series — after writing the cart's recover link + total onto the contact so the emails
/// can use {{recover_url}}, {{cart_total}} and {{cart_items}}. One enrolment per cart (RecoveryEnqueuedAt guards).</summary>
public class AbandonedCartScanner : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AbandonedCartScanner> _log;
    private readonly int _delayMinutes;

    public AbandonedCartScanner(IServiceScopeFactory scopes, ILogger<AbandonedCartScanner> log, IConfiguration cfg)
    {
        _scopes = scopes; _log = log;
        _delayMinutes = cfg.GetValue<int?>("AbandonedCart:DelayMinutes") ?? 60;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(stop); }
            catch (Exception ex) { _log.LogError(ex, "Abandoned-cart scan failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(60), stop); } catch { }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var enroller = scope.ServiceProvider.GetRequiredService<IAutomationEnroller>();
        var suppress = scope.ServiceProvider.GetRequiredService<ISuppressions>();

        // Only tenants that actually have an active recovery automation are worth scanning.
        var tenantIds = await db.Automations
            .Where(a => a.Status == AutomationStatus.Active && a.TriggerType == "cart.abandoned")
            .Select(a => a.TenantId).Distinct().ToListAsync(ct);
        if (tenantIds.Count == 0) return;

        var cutoff = DateTime.UtcNow.AddMinutes(-_delayMinutes);
        var carts = await db.Carts
            .Where(c => tenantIds.Contains(c.TenantId) && c.Status == CartStatus.Open
                && c.RecoveryEnqueuedAt == null && c.LastActivityAt <= cutoff)
            .OrderBy(c => c.LastActivityAt).Take(200).ToListAsync(ct);

        foreach (var cart in carts)
        {
            if (await suppress.IsBlockedAsync(cart.TenantId, cart.Email, marketing: true)) { cart.RecoveryEnqueuedAt = DateTime.UtcNow; continue; }

            // Find or create the contact so there's someone to enrol and personalize against.
            var contact = await db.Contacts.FirstOrDefaultAsync(c => c.TenantId == cart.TenantId && c.Email == cart.Email, ct);
            if (contact == null)
            {
                contact = new Contact { TenantId = cart.TenantId, Email = cart.Email, Name = cart.Name, Source = "cart", Subscribed = true };
                db.Contacts.Add(contact);
                await db.SaveChangesAsync(ct);
            }

            // Stash cart details as merge fields the recovery emails can use.
            var attrs = ContactAttributes.Parse(contact.AttributesJson);
            attrs["recover_url"] = cart.RecoverUrl;
            attrs["cart_total"] = Money(cart.Currency, cart.TotalMinor);
            attrs["cart_items"] = cart.ItemCount.ToString();
            contact.AttributesJson = ContactAttributes.Serialize(attrs);

            cart.RecoveryEnqueuedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            await enroller.EnrollOnTriggerAsync(cart.TenantId, contact.Id, "cart.abandoned", ct);
            _log.LogInformation("Cart {Id} abandoned → recovery enrolled for {Email}", cart.Id, cart.Email);
        }
    }

    private static string Money(string cur, long minor)
    {
        var sym = (cur ?? "").ToUpper() switch { "NGN" => "₦", "USD" => "$", "GBP" => "£", "EUR" => "€", _ => (cur ?? "") + " " };
        return $"{sym}{(minor / 100.0):N2}";
    }
}
