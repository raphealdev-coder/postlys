using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers.Api;

/// <summary>
/// Postlys public REST API (v1). Platform-agnostic — WordPress, WooCommerce, Shopify, Sterlin Glams or any
/// app authenticates with its tenant API key (X-Api-Key header) and pushes contacts / triggers campaigns.
/// </summary>
[ApiController]
[Route("api/v1")]
[ApiKeyAuth]
public class V1Controller : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICampaignSender _sender;
    private readonly IEmailSender _email;
    private readonly IAutomationEnroller _enroller;
    private readonly ISuppressions _suppress;
    private readonly IWebhookDispatcher _webhooks;
    private readonly IQuotaService _quota;
    public V1Controller(AppDbContext db, ICampaignSender sender, IEmailSender email,
        IAutomationEnroller enroller, ISuppressions suppress, IWebhookDispatcher webhooks, IQuotaService quota)
    { _db = db; _sender = sender; _email = email; _enroller = enroller; _suppress = suppress; _webhooks = webhooks; _quota = quota; }

    private int TenantId => (int)HttpContext.Items["TenantId"]!;
    private static readonly System.Text.Json.JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public record ContactIn(string Email, string? Name, string? List);

    /// <summary>Health/auth check.</summary>
    [HttpGet("ping")]
    public async Task<IActionResult> Ping()
    {
        var t = await _db.Tenants.FindAsync(TenantId);
        return Ok(new { ok = true, workspace = t?.Name, plan = t?.Plan });
    }

    /// <summary>Add or update one subscriber. Accepts BOTH form-encoded (WordPress/cURL/PHP) and JSON (.NET)
    /// bodies. Creates the named list on the fly.</summary>
    [HttpPost("contacts")]
    public async Task<IActionResult> AddContact()
    {
        string? em, nm, listName;
        if (Request.HasFormContentType)
        {
            var f = await Request.ReadFormAsync();
            em = f["email"]; nm = f["name"]; listName = f["list"];
        }
        else
        {
            using var reader = new StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            ContactIn? j = null;
            if (!string.IsNullOrWhiteSpace(raw))
                try { j = System.Text.Json.JsonSerializer.Deserialize<ContactIn>(raw, JsonOpts); }
                catch { return BadRequest(new { error = "Body must be form data or JSON { email, name, list }." }); }
            em = j?.Email; nm = j?.Name; listName = j?.List;
        }

        em = (em ?? "").Trim().ToLower();
        if (string.IsNullOrWhiteSpace(em) || !em.Contains('@')) return BadRequest(new { error = "A valid 'email' is required." });

        // Respect an earlier opt-out: an API push must not silently re-subscribe someone who unsubscribed.
        var optedOut = await _suppress.IsBlockedAsync(TenantId, em, marketing: true);
        int? listId = await ResolveListAsync(listName);
        var existing = await _db.Contacts.FirstOrDefaultAsync(c => c.TenantId == TenantId && c.Email == em && c.ListId == listId);
        Contact? added = null;
        if (existing == null)
        {
            added = new Contact { TenantId = TenantId, Email = em, Name = nm, ListId = listId, Source = "api", Subscribed = !optedOut };
            _db.Contacts.Add(added);
        }
        else { existing.Name = nm ?? existing.Name; if (!optedOut) existing.Subscribed = true; }
        await _db.SaveChangesAsync();
        // A brand-new subscriber enters any active "contact.created" automation (but not one who already opted out).
        if (added != null && !optedOut) await _enroller.EnrollOnTriggerAsync(TenantId, added.Id, "contact.created");
        return Ok(new { ok = true, email = em, list = listName });
    }

    /// <summary>Bulk add subscribers: { "list": "Customers", "contacts": [{ "email": "...", "name": "..." }] }.</summary>
    public record BulkIn(string? List, List<ContactIn> Contacts);
    [HttpPost("contacts/bulk")]
    public async Task<IActionResult> AddBulk([FromBody] BulkIn body)
    {
        if (body?.Contacts == null || body.Contacts.Count == 0) return BadRequest(new { error = "Provide a 'contacts' array." });
        int? listId = await ResolveListAsync(body.List);
        var have = (await _db.Contacts.Where(c => c.TenantId == TenantId && c.ListId == listId).Select(c => c.Email).ToListAsync()).ToHashSet();
        int added = 0;
        foreach (var c in body.Contacts)
        {
            var em = (c.Email ?? "").Trim().ToLower();
            if (!em.Contains('@') || have.Contains(em)) continue;
            _db.Contacts.Add(new Contact { TenantId = TenantId, Email = em, Name = c.Name, ListId = listId, Source = "api" });
            have.Add(em); added++;
        }
        await _db.SaveChangesAsync();
        return Ok(new { ok = true, added });
    }

    /// <summary>Send one transactional email. Accepts form (to, subject, html) or JSON
    /// { to, subject, html, variables, fromName, fromEmail }. Substitutes {{key}} from variables.</summary>
    public record SendIn(string? To, string? Subject, string? Html, Dictionary<string, string>? Variables, string? FromName, string? FromEmail);
    [HttpPost("send")]
    public async Task<IActionResult> Send()
    {
        string? to, subject, html, fromName = null, fromEmail = null;
        Dictionary<string, string>? vars = null;
        if (Request.HasFormContentType)
        {
            var f = await Request.ReadFormAsync();
            to = f["to"]; subject = f["subject"]; html = f["html"]; fromName = f["fromName"]; fromEmail = f["fromEmail"];
        }
        else
        {
            using var reader = new StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            SendIn? j = null;
            if (!string.IsNullOrWhiteSpace(raw))
                try { j = System.Text.Json.JsonSerializer.Deserialize<SendIn>(raw, JsonOpts); }
                catch { return BadRequest(new { error = "Body must be form or JSON { to, subject, html }." }); }
            to = j?.To; subject = j?.Subject; html = j?.Html; vars = j?.Variables; fromName = j?.FromName; fromEmail = j?.FromEmail;
        }

        to = (to ?? "").Trim();
        if (!to.Contains('@')) return BadRequest(new { error = "A valid 'to' address is required." });
        if (string.IsNullOrWhiteSpace(subject)) return BadRequest(new { error = "'subject' is required." });
        // Transactional is exempt from unsubscribes, but never send to a complained/bounced address.
        if (await _suppress.IsBlockedAsync(TenantId, to, marketing: false))
            return Ok(new { ok = false, suppressed = true, error = "Address is suppressed (bounce/complaint) and was not emailed." });
        var (_, qLimit, qRemaining) = await _quota.MonthAsync(TenantId);
        if (qRemaining <= 0)
            return StatusCode(429, new { ok = false, error = $"Monthly send limit reached ({qLimit}). Upgrade your plan to send more." });
        html ??= "";
        if (vars != null) foreach (var kv in vars) html = html.Replace("{{" + kv.Key + "}}", kv.Value);

        var (ok, err) = await _email.SendAsync(to, subject!, html, fromEmail, fromName, null, TenantId);
        _db.SendLogs.Add(new SendLog { TenantId = TenantId, CampaignId = 0, ToEmail = to, Ok = ok, Error = err });
        await _db.SaveChangesAsync();
        return ok ? Ok(new { ok = true }) : StatusCode(502, new { ok = false, error = err });
    }

    /// <summary>Report a purchase so Postlys can attribute revenue to the email that drove it. Accepts form or JSON
    /// { email, amount, currency?, orderRef?, occurredAt? }. Attributes to the campaign/automation the contact most
    /// recently engaged with (clicked &gt; opened) in the 7 days before the order. Idempotent on (email+orderRef).</summary>
    public record PurchaseIn(string? Email, decimal? Amount, string? Currency, string? OrderRef, DateTime? OccurredAt);
    [HttpPost("events/purchase")]
    public async Task<IActionResult> Purchase()
    {
        string? email, currency, orderRef; decimal amount = 0; DateTime? occurredAt = null;
        if (Request.HasFormContentType)
        {
            var f = await Request.ReadFormAsync();
            email = f["email"]; currency = f["currency"]; orderRef = f["orderRef"];
            decimal.TryParse(f["amount"], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out amount);
            if (DateTime.TryParse(f["occurredAt"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var od)) occurredAt = od;
        }
        else
        {
            using var reader = new StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            PurchaseIn? j = null;
            if (!string.IsNullOrWhiteSpace(raw))
                try { j = System.Text.Json.JsonSerializer.Deserialize<PurchaseIn>(raw, JsonOpts); }
                catch { return BadRequest(new { error = "Body must be form or JSON { email, amount, currency, orderRef }." }); }
            email = j?.Email; currency = j?.Currency; orderRef = j?.OrderRef; amount = j?.Amount ?? 0;
            if (j?.OccurredAt != null) occurredAt = DateTime.SpecifyKind(j.OccurredAt.Value, DateTimeKind.Utc);
        }

        email = (email ?? "").Trim().ToLower();
        if (!email.Contains('@')) return BadRequest(new { error = "A valid 'email' is required." });
        if (amount <= 0) return BadRequest(new { error = "A positive 'amount' is required." });
        var when = (occurredAt ?? DateTime.UtcNow);
        currency = string.IsNullOrWhiteSpace(currency) ? "USD" : currency!.Trim().ToUpper();
        var amountMinor = (long)Math.Round(amount * 100m);

        // Idempotency: same order reference won't be counted twice.
        if (!string.IsNullOrWhiteSpace(orderRef))
        {
            var dup = await _db.Purchases.FirstOrDefaultAsync(p => p.TenantId == TenantId && p.OrderRef == orderRef);
            if (dup != null) return Ok(new { ok = true, duplicate = true, campaignId = dup.CampaignId, automationId = dup.AutomationId });
        }

        // Attribution: last engaged email (clicked beats opened) within 7 days before the order.
        var windowStart = when.AddDays(-7);
        var logs = await _db.SendLogs
            .Where(s => s.TenantId == TenantId && s.ToEmail == email && s.Ok)
            .ToListAsync();
        var best = logs.Where(l => l.ClickedAt != null && l.ClickedAt >= windowStart && l.ClickedAt <= when).OrderByDescending(l => l.ClickedAt).FirstOrDefault()
                 ?? logs.Where(l => l.OpenedAt != null && l.OpenedAt >= windowStart && l.OpenedAt <= when).OrderByDescending(l => l.OpenedAt).FirstOrDefault();
        int? campaignId = best != null && best.CampaignId > 0 ? best.CampaignId : null;
        int? automationId = best?.AutomationId;

        _db.Purchases.Add(new Purchase
        {
            TenantId = TenantId, Email = email, AmountMinor = amountMinor, Currency = currency,
            OrderRef = string.IsNullOrWhiteSpace(orderRef) ? null : orderRef.Trim(),
            CampaignId = campaignId, AutomationId = automationId, OccurredAt = when
        });
        await _db.SaveChangesAsync();

        // Fire any "purchase"-triggered automations for this contact (post-purchase flows).
        var contactIds = await _db.Contacts.Where(c => c.TenantId == TenantId && c.Email == email).Select(c => c.Id).ToListAsync();
        foreach (var cid in contactIds) await _enroller.EnrollOnTriggerAsync(TenantId, cid, "purchase");

        await _webhooks.EnqueueAsync(TenantId, "purchase.created", new { email, amount, currency, orderRef, campaignId, automationId });
        return Ok(new { ok = true, attributed = best != null, campaignId, automationId });
    }

    /// <summary>Trigger a send of an existing campaign the client created in the dashboard.</summary>
    [HttpPost("campaigns/{id:int}/send")]
    public async Task<IActionResult> SendCampaign(int id)
    {
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound(new { error = "Campaign not found." });
        var (sent, failed) = await _sender.SendAsync(id);
        return Ok(new { ok = true, sent, failed });
    }

    private async Task<int?> ResolveListAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var l = await _db.ContactLists.FirstOrDefaultAsync(x => x.TenantId == TenantId && x.Name == name.Trim());
        if (l == null) { l = new ContactList { TenantId = TenantId, Name = name.Trim() }; _db.ContactLists.Add(l); await _db.SaveChangesAsync(); }
        return l.Id;
    }
}
