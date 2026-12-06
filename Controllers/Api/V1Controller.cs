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

    /// <summary>Upsert a product into the catalogue (for the editor's Product block). Accepts form or JSON
    /// { id, title, price, url, image }. Upserts by 'id' (the store's product id).</summary>
    public record ProductIn(string? Id, string? Title, string? Price, string? Url, string? Image);
    [HttpPost("products")]
    public async Task<IActionResult> UpsertProduct()
    {
        ProductIn p;
        if (Request.HasFormContentType)
        {
            var f = await Request.ReadFormAsync();
            p = new ProductIn(f["id"], f["title"], f["price"], f["url"], f["image"]);
        }
        else
        {
            using var reader = new StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            try { p = System.Text.Json.JsonSerializer.Deserialize<ProductIn>(raw, JsonOpts) ?? new ProductIn(null, null, null, null, null); }
            catch { return BadRequest(new { error = "Body must be form data or JSON { id, title, price, url, image }." }); }
        }
        var title = (p.Title ?? "").Trim();
        if (string.IsNullOrWhiteSpace(title)) return BadRequest(new { error = "'title' is required." });
        var extId = (p.Id ?? "").Trim();
        Product? row = extId.Length > 0
            ? await _db.Products.FirstOrDefaultAsync(x => x.TenantId == TenantId && x.ExternalId == extId)
            : null;
        bool created = row == null;
        row ??= new Product { TenantId = TenantId, ExternalId = extId };
        row.Title = title; row.Price = (p.Price ?? "").Trim(); row.Url = (p.Url ?? "").Trim();
        row.ImageUrl = (p.Image ?? "").Trim(); row.UpdatedAt = DateTime.UtcNow;
        if (created) _db.Products.Add(row);
        await _db.SaveChangesAsync();
        return Ok(new { ok = true, created, id = row.Id });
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

        // Attribution: credit the email the shopper engaged within the workspace's configured window.
        // The window length, which touchpoints count (open/click), first-vs-last touch, and whether to
        // prefer automations are all set in Settings → Attribution (defaults mirror the old 7-day rule).
        var tnt = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == TenantId);
        int windowDays = tnt?.AttributionWindowDays is int wd and > 0 ? wd : 7;
        bool useOpen = tnt?.AttributeOnOpen ?? true;
        bool useClick = tnt?.AttributeOnClick ?? true;
        if (!useOpen && !useClick) useClick = true;   // never attribute on nothing
        bool lastTouch = tnt?.AttributeLastTouch ?? true;
        bool preferAuto = tnt?.AttributePrioritizeAutomation ?? false;
        var windowStart = when.AddDays(-windowDays);
        var logs = await _db.SendLogs
            .Where(s => s.TenantId == TenantId && s.ToEmail == email && s.Ok)
            .ToListAsync();

        // Build the pool of in-window touchpoints, each with the timestamp that counts for it.
        var touches = new List<(SendLog log, DateTime at)>();
        foreach (var l in logs)
        {
            if (useClick && l.ClickedAt is DateTime c && c >= windowStart && c <= when) touches.Add((l, c));
            else if (useOpen && l.OpenedAt is DateTime o && o >= windowStart && o <= when) touches.Add((l, o));
        }
        // Order by recency (last-touch) or earliest (first-touch) within the window.
        var ordered = lastTouch ? touches.OrderByDescending(x => x.at) : touches.OrderBy(x => x.at);
        // Optionally prefer an automation touch over a campaign one when both fall in the window.
        var best = (preferAuto ? ordered.FirstOrDefault(x => x.log.AutomationId != null).log
                                 ?? ordered.FirstOrDefault().log
                              : ordered.FirstOrDefault().log);
        int? campaignId = best != null && best.CampaignId > 0 ? best.CampaignId : null;
        int? automationId = best?.AutomationId;

        _db.Purchases.Add(new Purchase
        {
            TenantId = TenantId, Email = email, AmountMinor = amountMinor, Currency = currency,
            OrderRef = string.IsNullOrWhiteSpace(orderRef) ? null : orderRef.Trim(),
            CampaignId = campaignId, AutomationId = automationId, OccurredAt = when
        });
        await _db.SaveChangesAsync();

        // Mark this shopper's open cart(s) as recovered and stop any in-flight recovery series for them.
        var openCarts = await _db.Carts.Where(c => c.TenantId == TenantId && c.Email == email && c.Status == CartStatus.Open).ToListAsync();
        if (openCarts.Count > 0)
        {
            foreach (var cart in openCarts) { cart.Status = CartStatus.Recovered; cart.RecoveredAt = when; }
            var cartAutoIds = await _db.Automations.Where(a => a.TenantId == TenantId && a.TriggerType == "cart.abandoned").Select(a => a.Id).ToListAsync();
            if (cartAutoIds.Count > 0)
            {
                var toCancel = await _db.AutomationEnrollments
                    .Where(e => e.TenantId == TenantId && e.Status == "active" && cartAutoIds.Contains(e.AutomationId)
                        && _db.Contacts.Any(c => c.Id == e.ContactId && c.Email == email))
                    .ToListAsync();
                foreach (var e in toCancel) e.Status = "cancelled";
            }
            await _db.SaveChangesAsync();
        }

        // Fire any "purchase"-triggered automations for this contact (post-purchase flows).
        var contactIds = await _db.Contacts.Where(c => c.TenantId == TenantId && c.Email == email).Select(c => c.Id).ToListAsync();
        foreach (var cid in contactIds) await _enroller.EnrollOnTriggerAsync(TenantId, cid, "purchase");

        // Notify the workspace owner when a sale is attributed to their campaign/automation.
        if (campaignId != null || automationId != null)
        {
            try
            {
                var ownerEmail = await _db.Users.Where(u => u.TenantId == TenantId && u.WorkspaceRole == WorkspaceRole.Owner)
                    .Select(u => u.Email).FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(ownerEmail))
                {
                    var srcName = campaignId != null
                        ? (await _db.Campaigns.Where(c => c.Id == campaignId).Select(c => c.Name).FirstOrDefaultAsync() ?? "a campaign")
                        : (await _db.Automations.Where(a => a.Id == automationId).Select(a => a.Name).FirstOrDefaultAsync() ?? "an automation");
                    var money = $"{currency} {amount:N2}";
                    var html = $"<div style=\"font:15px/1.6 Arial,sans-serif;color:#1c1917\"><h2>🎉 You made a sale!</h2>"
                        + $"<p>A purchase of <b>{money}</b> was just attributed to <b>{System.Net.WebUtility.HtmlEncode(srcName)}</b>.</p>"
                        + "<p>Nice work — your email marketing is driving revenue.</p></div>";
                    await _email.SendAsync(ownerEmail!, $"🎉 New sale from {srcName} — {money}", html, null, "Postlys", null, TenantId);
                }
            }
            catch { /* conversion notification is best-effort */ }
        }

        await _webhooks.EnqueueAsync(TenantId, "purchase.created", new { email, amount, currency, orderRef, campaignId, automationId });
        return Ok(new { ok = true, attributed = best != null, campaignId, automationId });
    }

    /// <summary>Report / update a shopper's cart so Postlys can run abandoned-cart recovery. Accepts form or JSON
    /// { email, name?, recoverUrl, amount, currency?, itemCount?, items? }. One open cart is kept per email; a later
    /// call updates it and resets the abandonment timer. Needs an active "cart.abandoned" automation to send.</summary>
    public record CartIn(string? Email, string? Name, string? RecoverUrl, decimal? Amount, string? Currency, int? ItemCount, System.Text.Json.JsonElement? Items);
    [HttpPost("events/cart")]
    public async Task<IActionResult> CartEvent()
    {
        string? email, name, recoverUrl, currency, itemsJson = null; decimal amount = 0; int itemCount = 0;
        if (Request.HasFormContentType)
        {
            var f = await Request.ReadFormAsync();
            email = f["email"]; name = f["name"]; recoverUrl = f["recoverUrl"]; currency = f["currency"];
            decimal.TryParse(f["amount"], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out amount);
            int.TryParse(f["itemCount"], out itemCount);
            if (!string.IsNullOrWhiteSpace(f["items"])) itemsJson = f["items"];
        }
        else
        {
            using var reader = new StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            CartIn? j = null;
            if (!string.IsNullOrWhiteSpace(raw))
                try { j = System.Text.Json.JsonSerializer.Deserialize<CartIn>(raw, JsonOpts); }
                catch { return BadRequest(new { error = "Body must be form or JSON { email, recoverUrl, amount, items }." }); }
            email = j?.Email; name = j?.Name; recoverUrl = j?.RecoverUrl; currency = j?.Currency;
            amount = j?.Amount ?? 0; itemCount = j?.ItemCount ?? 0;
            if (j?.Items is System.Text.Json.JsonElement el && el.ValueKind != System.Text.Json.JsonValueKind.Null && el.ValueKind != System.Text.Json.JsonValueKind.Undefined)
            {
                itemsJson = el.GetRawText();
                if (itemCount == 0 && el.ValueKind == System.Text.Json.JsonValueKind.Array) itemCount = el.GetArrayLength();
            }
        }

        email = (email ?? "").Trim().ToLower();
        if (!email.Contains('@')) return BadRequest(new { error = "A valid 'email' is required." });
        currency = string.IsNullOrWhiteSpace(currency) ? "USD" : currency!.Trim().ToUpper();
        var totalMinor = (long)Math.Round(Math.Max(0, amount) * 100m);
        if (string.IsNullOrWhiteSpace(itemsJson)) itemsJson = "[]";
        var now = DateTime.UtcNow;

        var cart = await _db.Carts.FirstOrDefaultAsync(c => c.TenantId == TenantId && c.Email == email && c.Status == CartStatus.Open);
        if (cart == null)
        {
            cart = new Cart { TenantId = TenantId, Email = email, Token = Guid.NewGuid().ToString("N"), CreatedAt = now };
            _db.Carts.Add(cart);
        }
        cart.Name = string.IsNullOrWhiteSpace(name) ? cart.Name : name!.Trim();
        cart.RecoverUrl = recoverUrl?.Trim() ?? cart.RecoverUrl;
        cart.ItemsJson = itemsJson;
        cart.ItemCount = itemCount;
        cart.TotalMinor = totalMinor;
        cart.Currency = currency;
        cart.LastActivityAt = now;
        cart.RecoveryEnqueuedAt = null;   // fresh activity → restart the abandonment timer
        await _db.SaveChangesAsync();
        return Ok(new { ok = true, token = cart.Token, status = cart.Status.ToString() });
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
