using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Stateless deliverability helpers shared across the send paths.</summary>
public static class Compliance
{
    /// <summary>Parse the workspace's blocked-domains CSV into a lower-cased set.</summary>
    public static HashSet<string> ParseBlockedDomains(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? new(StringComparer.OrdinalIgnoreCase)
            : csv.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                 .Select(d => d.ToLowerInvariant().TrimStart('@')).Where(d => d.Length > 0)
                 .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when an email's domain is in the blocked set (never send to it).</summary>
    public static bool IsDomainBlocked(string? email, HashSet<string> blockedDomains)
    {
        if (blockedDomains.Count == 0 || string.IsNullOrWhiteSpace(email)) return false;
        var at = email.LastIndexOf('@');
        if (at < 0 || at == email.Length - 1) return false;
        return blockedDomains.Contains(email[(at + 1)..].Trim().ToLowerInvariant());
    }
}

// ── Compliance footer ────────────────────────────────────────────────────────

/// <summary>Builds the CAN-SPAM / GDPR compliance footer (sender identity, postal address and a one-click
/// unsubscribe link) appended to every marketing email, plus the List-Unsubscribe URL for the header.</summary>
public interface IComplianceFooter
{
    /// <summary>Appends the footer (with an unsubscribe link for <paramref name="token"/>) to tracked HTML.</summary>
    Task<string> AppendAsync(string trackedHtml, int tenantId, string token, CancellationToken ct = default);
    /// <summary>The public one-click unsubscribe URL for a send token.</summary>
    string UnsubUrl(string token);
    /// <summary>The List-Unsubscribe headers (RFC 8058 one-click) for a send token.</summary>
    Dictionary<string, string> UnsubHeaders(string token);
}

public class ComplianceFooter : IComplianceFooter
{
    private readonly AppDbContext _db;
    private readonly string _base;
    public ComplianceFooter(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _base = (config["App:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/');
    }

    public string UnsubUrl(string token) => $"{_base}/u/{token}";

    public Dictionary<string, string> UnsubHeaders(string token) => new()
    {
        ["List-Unsubscribe"] = $"<{UnsubUrl(token)}>",
        ["List-Unsubscribe-Post"] = "List-Unsubscribe=One-Click",
    };

    public async Task<string> AppendAsync(string trackedHtml, int tenantId, string token, CancellationToken ct = default)
    {
        var t = await _db.Tenants.FindAsync(new object?[] { tenantId }, ct);
        var org = !string.IsNullOrWhiteSpace(t?.OrgName) ? t!.OrgName.Trim()
                 : !string.IsNullOrWhiteSpace(t?.Name) ? t!.Name.Trim() : "us";
        var addr = (t?.PostalAddress ?? "").Trim();
        var unsub = UnsubUrl(token);
        string E(string s) => System.Net.WebUtility.HtmlEncode(s);

        var footer =
            "<div style=\"margin:28px auto 0;max-width:560px;padding-top:18px;border-top:1px solid #e7e2da;" +
            "font-family:Arial,Helvetica,sans-serif;font-size:12px;line-height:1.7;color:#9a938a;text-align:center\">" +
            $"<div style=\"font-weight:600;color:#6b645c\">{E(org)}</div>" +
            (string.IsNullOrWhiteSpace(addr) ? "" : $"<div>{E(addr)}</div>") +
            $"<div style=\"margin-top:8px\">You're receiving this because you subscribed to updates from {E(org)}.</div>" +
            $"<div style=\"margin-top:6px\"><a href=\"{unsub}\" style=\"color:#9a938a;text-decoration:underline\">Unsubscribe</a>" +
            $"&nbsp;·&nbsp;<a href=\"{unsub}\" style=\"color:#9a938a;text-decoration:underline\">Manage preferences</a></div>" +
            "</div>";
        // Keep the footer inside <body> when the content is a full HTML document (the editor emits one).
        return LinkTracker.InsertBeforeBodyEnd(trackedHtml ?? "", footer);
    }
}

// ── Suppression list ──────────────────────────────────────────────────────────

/// <summary>Addresses that must not be emailed. "unsubscribe" blocks marketing; "complaint"/"bounce"
/// block everything. Backed by the Suppressions table so it survives re-imports and spans all of a tenant's lists.</summary>
public interface ISuppressions
{
    /// <summary>All blocked emails for a tenant (marketing = respect unsubscribes too; transactional = hard blocks only).</summary>
    Task<HashSet<string>> BlockedSetAsync(int tenantId, bool marketing, CancellationToken ct = default);
    Task<bool> IsBlockedAsync(int tenantId, string email, bool marketing, CancellationToken ct = default);
    /// <summary>Opt an address out: records a suppression and unsubscribes every matching contact in the tenant.</summary>
    Task UnsubscribeAsync(int tenantId, string email, string reason, CancellationToken ct = default);
    /// <summary>Undo a self-service unsubscribe (clears the unsubscribe suppression + re-subscribes contacts).</summary>
    Task ResubscribeAsync(int tenantId, string email, CancellationToken ct = default);
}

public class Suppressions : ISuppressions
{
    private readonly AppDbContext _db;
    public Suppressions(AppDbContext db) => _db = db;

    private static bool IsHard(string reason) => reason == "complaint" || reason == "bounce";

    public async Task<HashSet<string>> BlockedSetAsync(int tenantId, bool marketing, CancellationToken ct = default)
    {
        var q = _db.Suppressions.Where(s => s.TenantId == tenantId);
        if (!marketing) q = q.Where(s => s.Reason == "complaint" || s.Reason == "bounce");
        var list = await q.Select(s => s.Email).ToListAsync(ct);
        return list.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> IsBlockedAsync(int tenantId, string email, bool marketing, CancellationToken ct = default)
    {
        email = (email ?? "").Trim().ToLower();
        if (string.IsNullOrWhiteSpace(email)) return false;
        var q = _db.Suppressions.Where(s => s.TenantId == tenantId && s.Email == email);
        if (!marketing) q = q.Where(s => s.Reason == "complaint" || s.Reason == "bounce");
        return await q.AnyAsync(ct);
    }

    public async Task UnsubscribeAsync(int tenantId, string email, string reason, CancellationToken ct = default)
    {
        email = (email ?? "").Trim().ToLower();
        if (string.IsNullOrWhiteSpace(email)) return;
        reason = string.IsNullOrWhiteSpace(reason) ? "unsubscribe" : reason.Trim().ToLower();
        if (!await _db.Suppressions.AnyAsync(s => s.TenantId == tenantId && s.Email == email && s.Reason == reason, ct))
            _db.Suppressions.Add(new Suppression { TenantId = tenantId, Email = email, Reason = reason });

        var now = DateTime.UtcNow;
        var contacts = await _db.Contacts.Where(c => c.TenantId == tenantId && c.Email == email).ToListAsync(ct);
        foreach (var c in contacts) { c.Subscribed = false; c.UnsubscribedAt = now; }
        await _db.SaveChangesAsync(ct);
    }

    public async Task ResubscribeAsync(int tenantId, string email, CancellationToken ct = default)
    {
        email = (email ?? "").Trim().ToLower();
        if (string.IsNullOrWhiteSpace(email)) return;
        // Only a soft unsubscribe can be undone — a complaint/bounce stays suppressed.
        var sup = await _db.Suppressions
            .Where(s => s.TenantId == tenantId && s.Email == email && (s.Reason == "unsubscribe" || s.Reason == "manual"))
            .ToListAsync(ct);
        _db.Suppressions.RemoveRange(sup);
        var contacts = await _db.Contacts.Where(c => c.TenantId == tenantId && c.Email == email).ToListAsync(ct);
        foreach (var c in contacts) { c.Subscribed = true; c.UnsubscribedAt = null; }
        await _db.SaveChangesAsync(ct);
    }
}
