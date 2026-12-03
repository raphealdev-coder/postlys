using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

public record SquadInit(bool Ok, string? CheckoutUrl, string? Reference, string? Error);
public record SquadVerify(bool Ok, bool Paid, string? Plan, int TenantId, string? Error);

/// <summary>
/// Squad (GTCO) payment gateway. Plan prices are in USD; Squad charges in NGN, so we convert at a configurable
/// rate (like Zephiel does) unless the account is set to bill in USD. Keys live in platform settings (admin-only).
/// </summary>
public interface ISquadPayments
{
    Task<bool> IsEnabledAsync(CancellationToken ct = default);
    Task<SquadInit> InitiateAsync(int tenantId, string plan, string email, string callbackUrl, CancellationToken ct = default);
    Task<SquadVerify> VerifyAsync(string reference, CancellationToken ct = default);
}

public class SquadPayments : ISquadPayments
{
    private readonly AppDbContext _db;
    private readonly IPlatformSettings _settings;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<SquadPayments> _log;
    private static readonly JsonSerializerOptions J = new() { PropertyNameCaseInsensitive = true };

    public SquadPayments(AppDbContext db, IPlatformSettings settings, IHttpClientFactory http, ILogger<SquadPayments> log)
    { _db = db; _settings = settings; _http = http; _log = log; }

    private async Task<(bool enabled, string secret, string baseUrl, string currency, decimal rate)> CfgAsync(CancellationToken ct)
    {
        var s = await _settings.AllAsync(ct);
        string V(string k) => s.TryGetValue("squad." + k, out var v) ? v : "";
        var enabled = V("enabled") == "true";
        var secret = V("secret_key");
        var baseUrl = string.IsNullOrWhiteSpace(V("base_url")) ? "https://sandbox-api-d.squadco.com" : V("base_url").TrimEnd('/');
        var currency = string.IsNullOrWhiteSpace(V("currency")) ? "NGN" : V("currency").ToUpperInvariant();
        decimal.TryParse(V("usd_rate"), out var rate);
        if (rate <= 0) rate = 1600m;   // NGN per USD fallback
        return (enabled, secret, baseUrl, currency, rate);
    }

    public async Task<bool> IsEnabledAsync(CancellationToken ct = default)
    {
        var c = await CfgAsync(ct);
        return c.enabled && !string.IsNullOrWhiteSpace(c.secret);
    }

    public async Task<SquadInit> InitiateAsync(int tenantId, string plan, string email, string callbackUrl, CancellationToken ct = default)
    {
        var canon = PlanLimits.Canonical(plan);
        if (canon == null || !PlanLimits.IsPayable(canon))
            return new SquadInit(false, null, null, "That plan isn't available for online payment.");

        var cfg = await CfgAsync(ct);
        if (!cfg.enabled || string.IsNullOrWhiteSpace(cfg.secret))
            return new SquadInit(false, null, null, "Payments aren't configured yet. Please contact us to upgrade.");

        var usd = PlanLimits.PriceUsd(canon);
        long amountMinor = cfg.currency == "USD"
            ? usd * 100L                                   // cents
            : (long)Math.Round(usd * cfg.rate) * 100L;     // kobo
        var reference = "mf_" + Guid.NewGuid().ToString("N");

        var payload = JsonSerializer.Serialize(new
        {
            amount = amountMinor,
            email,
            currency = cfg.currency,
            initiate_type = "inline",
            transaction_ref = reference,
            callback_url = callbackUrl,
        });

        try
        {
            using var client = _http.CreateClient();
            client.BaseAddress = new Uri(cfg.baseUrl);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cfg.secret);
            using var resp = await client.PostAsync("/transaction/initiate", new StringContent(payload, Encoding.UTF8, "application/json"), ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                _log.LogWarning("Squad initiate failed {Code}: {Body}", (int)resp.StatusCode, body);
                return new SquadInit(false, null, null, "Payment gateway rejected the request.");
            }
            using var doc = JsonDocument.Parse(body);
            var data = doc.RootElement.GetProperty("data");
            var checkoutUrl = data.TryGetProperty("checkout_url", out var cu) ? cu.GetString() : null;
            if (string.IsNullOrWhiteSpace(checkoutUrl))
                return new SquadInit(false, null, null, "Gateway did not return a checkout link.");

            _db.Payments.Add(new Payment { TenantId = tenantId, Plan = canon, Reference = reference, AmountMinor = amountMinor, Currency = cfg.currency, Status = "pending" });
            await _db.SaveChangesAsync(ct);
            return new SquadInit(true, checkoutUrl, reference, null);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Squad initiate error");
            return new SquadInit(false, null, null, "Could not reach the payment gateway.");
        }
    }

    public async Task<SquadVerify> VerifyAsync(string reference, CancellationToken ct = default)
    {
        var pay = await _db.Payments.FirstOrDefaultAsync(p => p.Reference == reference, ct);
        if (pay == null) return new SquadVerify(false, false, null, 0, "Unknown transaction.");
        if (pay.Status == "success") return new SquadVerify(true, true, pay.Plan, pay.TenantId, null);  // idempotent

        var cfg = await CfgAsync(ct);
        try
        {
            using var client = _http.CreateClient();
            client.BaseAddress = new Uri(cfg.baseUrl);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cfg.secret);
            using var resp = await client.GetAsync($"/transaction/verify/{reference}", ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode) return new SquadVerify(false, false, pay.Plan, pay.TenantId, "Could not verify payment.");

            using var doc = JsonDocument.Parse(body);
            var data = doc.RootElement.GetProperty("data");
            var status = (data.TryGetProperty("transaction_status", out var ts) ? ts.GetString() : null)?.ToLowerInvariant();
            var paid = status is "success" or "successful";

            if (paid)
            {
                var tenant = await _db.Tenants.FindAsync(new object?[] { pay.TenantId }, ct);
                if (tenant != null) PlanLimits.Apply(tenant, pay.Plan);
                pay.Status = "success";
            }
            else pay.Status = "failed";
            await _db.SaveChangesAsync(ct);
            return new SquadVerify(true, paid, pay.Plan, pay.TenantId, paid ? null : "Payment was not completed.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Squad verify error");
            return new SquadVerify(false, false, pay.Plan, pay.TenantId, "Could not reach the payment gateway.");
        }
    }
}
