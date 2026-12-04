using System.Text.Json;
using MailFlows.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Receives inbound/replied emails (parsed to JSON by SES receipt rules + a small parser, or an inbound-
/// parse service) and files them into the workspace Inbox as a thread per sender. Public; protected by an optional
/// shared secret (config Inbound:Secret → header X-Inbound-Secret).</summary>
[ApiController]
[Route("webhooks/inbound")]
public class InboundController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<InboundController> _log;
    public InboundController(AppDbContext db, IConfiguration config, ILogger<InboundController> log)
    { _db = db; _config = config; _log = log; }

    public record InboundMail(string? To, string? From, string? Subject, string? Text);

    [HttpPost]
    [Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryToken]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        var secret = _config["Inbound:Secret"];
        if (!string.IsNullOrWhiteSpace(secret) && Request.Headers["X-Inbound-Secret"].ToString() != secret)
            return Unauthorized();

        InboundMail? m;
        using (var r = new StreamReader(Request.Body))
        {
            var raw = await r.ReadToEndAsync(ct);
            try { m = JsonSerializer.Deserialize<InboundMail>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
            catch { return BadRequest(new { error = "Body must be JSON { to, from, subject, text }." }); }
        }
        var from = (m?.From ?? "").Trim().ToLowerInvariant();
        var to = (m?.To ?? "").Trim().ToLowerInvariant();
        if (!from.Contains('@') || !to.Contains('@')) return BadRequest(new { error = "'to' and 'from' are required." });

        // Map the recipient's domain to a tenant via its sending domains.
        var dom = to.Split('@')[^1];
        var tenantId = await _db.SendingDomains.Where(d => d.Domain == dom).Select(d => (int?)d.TenantId).FirstOrDefaultAsync(ct);
        if (tenantId == null) { _log.LogWarning("Inbound: no tenant owns {Domain}", dom); return Ok(new { ok = false, reason = "unmatched-domain" }); }

        var subject = (m?.Subject ?? "(no subject)").Trim();
        var thread = await _db.InboxThreads.FirstOrDefaultAsync(t => t.TenantId == tenantId && t.ContactEmail == from, ct);
        if (thread == null)
        {
            thread = new InboxThread { TenantId = tenantId.Value, ContactEmail = from, OurAddress = to, Subject = subject };
            _db.InboxThreads.Add(thread);
            await _db.SaveChangesAsync(ct);
        }
        thread.LastMessageAt = DateTime.UtcNow;
        thread.Unread = true;
        if (string.IsNullOrWhiteSpace(thread.OurAddress)) thread.OurAddress = to;
        _db.InboxMessages.Add(new InboxMessage { TenantId = tenantId.Value, ThreadId = thread.Id, Direction = "in", BodyText = (m?.Text ?? "").Trim() });
        await _db.SaveChangesAsync(ct);
        return Ok(new { ok = true, threadId = thread.Id });
    }
}
