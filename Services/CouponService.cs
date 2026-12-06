using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Hands out unique discount codes from a workspace's coupon pools. A recipient keeps the same code
/// across re-sends (we never burn two codes on one person); when the pool is empty the {{coupon}} tag resolves
/// to an empty string so the email still sends cleanly.</summary>
public static class CouponService
{
    public const string Tag = "{{coupon}}";
    public static bool Has(string? s) => s != null && s.Contains(Tag, StringComparison.OrdinalIgnoreCase);

    public static async Task<string> ResolveAsync(AppDbContext db, int tenantId, string email, CancellationToken ct = default)
    {
        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0) return "";
        // Reuse the code this contact already has, if any.
        var existing = await db.CouponCodes
            .Where(c => c.TenantId == tenantId && c.AssignedEmail == email)
            .OrderBy(c => c.Id).Select(c => c.Code).FirstOrDefaultAsync(ct);
        if (existing != null) return existing;
        // Otherwise claim the next available code.
        var free = await db.CouponCodes
            .Where(c => c.TenantId == tenantId && c.AssignedEmail == "")
            .OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
        if (free == null) return "";
        free.AssignedEmail = email; free.AssignedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return free.Code;
    }

    /// <summary>Substitute {{coupon}} in a subject + body for one recipient (resolving a single code for both).</summary>
    public static async Task<(string subject, string body)> ApplyAsync(AppDbContext db, int tenantId, string email, string subject, string body, CancellationToken ct = default)
    {
        if (!Has(subject) && !Has(body)) return (subject, body);
        var code = await ResolveAsync(db, tenantId, email, ct);
        return (subject.Replace(Tag, code), body.Replace(Tag, code));
    }
}
