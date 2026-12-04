using System.Text.Json;

namespace MailFlows.Services;

/// <summary>Looks up DNS TXT records over DNS-over-HTTPS (Google public resolver) — no extra dependency, works
/// from any host. Used to verify a customer has published their SPF / DKIM / DMARC records.</summary>
public interface IDnsVerifier
{
    Task<List<string>> TxtAsync(string name, CancellationToken ct = default);
    /// <summary>The CNAME target(s) a name resolves to (empty if none / lookup failed). Trailing dot stripped.</summary>
    Task<List<string>> CnameAsync(string name, CancellationToken ct = default);
}

public class DohDnsVerifier : IDnsVerifier
{
    private readonly IHttpClientFactory _http;
    public DohDnsVerifier(IHttpClientFactory http) => _http = http;

    public async Task<List<string>> TxtAsync(string name, CancellationToken ct = default)
    {
        var list = new List<string>();
        try
        {
            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(8);
            var url = $"https://dns.google/resolve?name={Uri.EscapeDataString(name)}&type=TXT";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("Accept", "application/dns-json");
            var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("Answer", out var ans) && ans.ValueKind == JsonValueKind.Array)
                foreach (var a in ans.EnumerateArray())
                    if (a.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.String)
                    {
                        // A long TXT comes back as adjacent quoted chunks: "part1" "part2" → join them.
                        var s = (d.GetString() ?? "").Replace("\" \"", "").Trim('"');
                        if (s.Length > 0) list.Add(s);
                    }
        }
        catch { /* DNS lookup failed → treat as "not found" */ }
        return list;
    }

    public async Task<List<string>> CnameAsync(string name, CancellationToken ct = default)
    {
        var list = new List<string>();
        try
        {
            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(8);
            var url = $"https://dns.google/resolve?name={Uri.EscapeDataString(name)}&type=CNAME";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("Accept", "application/dns-json");
            var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return list;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("Answer", out var ans) && ans.ValueKind == JsonValueKind.Array)
                foreach (var a in ans.EnumerateArray())
                    if (a.TryGetProperty("type", out var ty) && ty.GetInt32() == 5   // 5 = CNAME
                        && a.TryGetProperty("data", out var d) && d.GetString() is { } s && s.Length > 0)
                        list.Add(s.TrimEnd('.').ToLowerInvariant());
        }
        catch { /* lookup failed → not found */ }
        return list;
    }
}
