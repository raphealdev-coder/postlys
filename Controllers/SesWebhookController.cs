using System.Text.Json;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Receives Amazon SES bounce/complaint notifications (delivered via SNS) and suppresses the affected
/// addresses. Public (SNS has no auth) but SNS-signature-verified outside Development.</summary>
[ApiController]
[Route("webhooks/ses")]
public class SesWebhookController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISuppressions _suppress;
    private readonly ISnsVerifier _sns;
    private readonly IHttpClientFactory _http;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<SesWebhookController> _log;

    public SesWebhookController(AppDbContext db, ISuppressions suppress, ISnsVerifier sns, IHttpClientFactory http, IWebHostEnvironment env, ILogger<SesWebhookController> log)
    { _db = db; _suppress = suppress; _sns = sns; _http = http; _env = env; _log = log; }

    [HttpPost]
    [Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryToken]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        string raw;
        using (var r = new StreamReader(Request.Body)) raw = await r.ReadToEndAsync(ct);
        JsonElement root;
        try { using var d = JsonDocument.Parse(raw); root = d.RootElement.Clone(); }
        catch { return BadRequest(); }

        // Verify the SNS signature (skip in Development so the flow is testable locally).
        if (!_env.IsDevelopment() && !await _sns.VerifyAsync(root, ct))
        { _log.LogWarning("SES webhook: SNS signature verification failed"); return Unauthorized(); }

        var type = Str(root, "Type");

        if (type == "SubscriptionConfirmation" || type == "UnsubscribeConfirmation")
        {
            var url = Str(root, "SubscribeURL");
            if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host.EndsWith(".amazonaws.com"))
            { try { await _http.CreateClient().GetAsync(url, ct); _log.LogInformation("SES SNS subscription confirmed"); } catch { } }
            return Ok();
        }

        if (type != "Notification") return Ok();

        JsonElement m;
        try { using var md = JsonDocument.Parse(Str(root, "Message")); m = md.RootElement.Clone(); }
        catch { return Ok(); }

        var nt = m.TryGetProperty("notificationType", out var ntv) ? ntv.GetString()
               : m.TryGetProperty("eventType", out var etv) ? etv.GetString() : null;
        var tenantId = await ResolveTenantAsync(m, ct);
        if (tenantId == null) { _log.LogWarning("SES webhook: couldn't map {Type} to a tenant", nt); return Ok(); }

        // Email Health Protection: a workspace can opt out of auto-suppressing bounces/complaints (Settings → Email).
        var protect = await _db.Tenants.Where(x => x.Id == tenantId.Value).Select(x => (bool?)x.BounceProtection).FirstOrDefaultAsync(ct) ?? true;
        if (!protect) { _log.LogInformation("SES webhook: {Type} for tenant {Tid} ignored (Email Health Protection off)", nt, tenantId); return Ok(); }

        if (nt == "Bounce" && m.TryGetProperty("bounce", out var b))
        {
            // Only permanent (hard) bounces suppress; transient ones are temporary.
            if (Str(b, "bounceType") == "Permanent" && b.TryGetProperty("bouncedRecipients", out var br))
                foreach (var rec in br.EnumerateArray())
                    if (rec.TryGetProperty("emailAddress", out var ea) && ea.GetString() is { } addr)
                        await _suppress.UnsubscribeAsync(tenantId.Value, addr, "bounce", ct);
        }
        else if (nt == "Complaint" && m.TryGetProperty("complaint", out var cp) && cp.TryGetProperty("complainedRecipients", out var cr))
        {
            foreach (var rec in cr.EnumerateArray())
                if (rec.TryGetProperty("emailAddress", out var ea) && ea.GetString() is { } addr)
                    await _suppress.UnsubscribeAsync(tenantId.Value, addr, "complaint", ct);
        }
        return Ok();
    }

    /// <summary>Map a notification to a tenant: prefer the X-Postlys-Tenant header we stamp on every send,
    /// else the From domain → a sending domain.</summary>
    private async Task<int?> ResolveTenantAsync(JsonElement m, CancellationToken ct)
    {
        if (!m.TryGetProperty("mail", out var mail)) return null;
        if (mail.TryGetProperty("headers", out var hs) && hs.ValueKind == JsonValueKind.Array)
            foreach (var h in hs.EnumerateArray())
                if (Str(h, "name").Equals("X-Postlys-Tenant", StringComparison.OrdinalIgnoreCase) && int.TryParse(Str(h, "value"), out var tid))
                    return tid;
        var source = Str(mail, "source");
        if (source.Contains('@'))
        {
            var dom = source.Split('@')[^1].Trim().ToLowerInvariant();
            return await _db.SendingDomains.Where(d => d.Domain == dom).Select(d => (int?)d.TenantId).FirstOrDefaultAsync(ct);
        }
        return null;
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
