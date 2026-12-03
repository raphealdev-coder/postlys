using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Enqueues webhook deliveries when an event fires. Finds the tenant's active webhooks that subscribe to
/// the event and queues a signed payload for the background sender.</summary>
public interface IWebhookDispatcher
{
    Task EnqueueAsync(int tenantId, string eventType, object data, CancellationToken ct = default);
}

public class WebhookDispatcher : IWebhookDispatcher
{
    private readonly AppDbContext _db;
    private static readonly JsonSerializerOptions J = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public WebhookDispatcher(AppDbContext db) => _db = db;

    public async Task EnqueueAsync(int tenantId, string eventType, object data, CancellationToken ct = default)
    {
        var hooks = await _db.Webhooks.Where(w => w.TenantId == tenantId && w.Active).ToListAsync(ct);
        var matching = hooks.Where(w => w.Handles(eventType)).ToList();
        if (matching.Count == 0) return;

        var body = JsonSerializer.Serialize(new { @event = eventType, created = DateTime.UtcNow.ToString("o"), data }, J);
        foreach (var w in matching)
            _db.WebhookDeliveries.Add(new WebhookDelivery { TenantId = tenantId, WebhookId = w.Id, Event = eventType, PayloadJson = body, NextAttemptAt = DateTime.UtcNow });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Background worker: POSTs pending webhook deliveries with an HMAC signature, retries with backoff,
/// and auto-disables an endpoint after repeated failures. Blocks private/loopback targets outside Development (SSRF).</summary>
public class WebhookSender : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IHttpClientFactory _http;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<WebhookSender> _log;
    private const int MaxAttempts = 5;
    private const int DisableAfter = 10;

    public WebhookSender(IServiceScopeFactory scopes, IHttpClientFactory http, IWebHostEnvironment env, ILogger<WebhookSender> log)
    { _scopes = scopes; _http = http; _env = env; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(stop); }
            catch (Exception ex) { _log.LogError(ex, "Webhook sender tick failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(15), stop); } catch { }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var due = await db.WebhookDeliveries
            .Where(d => d.Status == "pending" && d.NextAttemptAt <= now)
            .OrderBy(d => d.NextAttemptAt).Take(50).ToListAsync(ct);
        if (due.Count == 0) return;

        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(8);

        foreach (var d in due)
        {
            var w = await db.Webhooks.FindAsync(new object?[] { d.WebhookId }, ct);
            if (w == null || !w.Active) { d.Status = "failed"; continue; }
            if (!IsAllowed(w.Url)) { d.Status = "failed"; d.ResponseStatus = null; _log.LogWarning("Webhook {Id} target blocked (SSRF): {Url}", w.Id, w.Url); continue; }

            int? status = null; bool ok = false;
            try
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, w.Url)
                { Content = new StringContent(d.PayloadJson, Encoding.UTF8, "application/json") };
                msg.Headers.TryAddWithoutValidation("X-Postlys-Event", d.Event);
                msg.Headers.TryAddWithoutValidation("X-Postlys-Signature", "sha256=" + Sign(w.Secret, d.PayloadJson));
                msg.Headers.TryAddWithoutValidation("User-Agent", "Postlys-Webhooks/1");
                var resp = await client.SendAsync(msg, ct);
                status = (int)resp.StatusCode;
                ok = resp.IsSuccessStatusCode;
            }
            catch (Exception ex) { _log.LogWarning("Webhook {Id} delivery error: {Msg}", w.Id, ex.Message.Split('\n')[0]); }

            d.Attempts++; d.ResponseStatus = status;
            w.LastDeliveryAt = now; w.LastStatus = status;
            if (ok)
            {
                d.Status = "delivered"; d.DeliveredAt = now; w.Failures = 0;
            }
            else if (d.Attempts >= MaxAttempts)
            {
                d.Status = "failed"; w.Failures++;
                if (w.Failures >= DisableAfter) w.Active = false;   // stop hammering a dead endpoint
            }
            else
            {
                d.NextAttemptAt = now.AddSeconds(d.Attempts * d.Attempts * 10);   // 10s, 40s, 90s, 160s …
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Sign(string secret, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret ?? ""));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }

    /// <summary>In production, refuse private / loopback / link-local targets so a webhook can't reach internal services.</summary>
    private bool IsAllowed(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != "http" && uri.Scheme != "https") return false;
        if (_env.IsDevelopment()) return true;   // allow localhost while testing
        try
        {
            var ips = uri.HostNameType == UriHostNameType.Dns ? Dns.GetHostAddresses(uri.Host)
                     : new[] { IPAddress.Parse(uri.Host) };
            return ips.Length > 0 && !ips.Any(IsPrivate);
        }
        catch { return false; }
    }

    private static bool IsPrivate(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254) || b[0] == 127;
        return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal;
    }
}
