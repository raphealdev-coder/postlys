using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Monthly send-quota accounting. A "send" is any successful SendLog in the current calendar month
/// (campaigns, automations, transactional). Test-sends don't create SendLogs, so they don't count.</summary>
public interface IQuotaService
{
    Task<(int sent, int limit, int remaining)> MonthAsync(int tenantId, CancellationToken ct = default);
}

public class QuotaService : IQuotaService
{
    private readonly AppDbContext _db;
    public QuotaService(AppDbContext db) => _db = db;

    public async Task<(int sent, int limit, int remaining)> MonthAsync(int tenantId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var sent = await _db.SendLogs.CountAsync(s => s.TenantId == tenantId && s.Ok && s.SentAt >= monthStart, ct);
        var limit = await _db.Tenants.Where(t => t.Id == tenantId).Select(t => t.MonthlySendLimit).FirstOrDefaultAsync(ct);
        if (limit <= 0) limit = 2000;
        return (sent, limit, Math.Max(0, limit - sent));
    }
}
