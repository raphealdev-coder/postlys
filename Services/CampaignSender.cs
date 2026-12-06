using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

public interface ICampaignSender
{
    /// <summary>Send a whole campaign now (variant A subject). Used for normal, non-A/B sends.</summary>
    Task<(int sent, int failed)> SendAsync(int campaignId, CancellationToken ct = default);
    /// <summary>Re-send a sent campaign (optionally with a new subject) to everyone who was delivered but never
    /// opened it. Logs under the same campaign so the report stays cumulative. Returns counts.</summary>
    Task<(int sent, int failed, int candidates)> ResendToNonOpenersAsync(int campaignId, string? newSubject, CancellationToken ct = default);
    /// <summary>Send the A/B test portion (split 50/50 across subject A and B) and move the campaign to Testing.</summary>
    Task SendAbTestAsync(int campaignId, CancellationToken ct = default);
    /// <summary>Decide the A/B winner and send the winning subject to everyone not in the test group.</summary>
    Task FinalizeAbAsync(int campaignId, CancellationToken ct = default);
    /// <summary>Queue a campaign's recipients for send-time optimization (each at their own best local hour).</summary>
    Task<int> QueueOptimizedAsync(int campaignId, CancellationToken ct = default);
    /// <summary>Process any due per-contact scheduled sends (called on a timer by SendTimeScanner).</summary>
    Task ProcessDueScheduledSendsAsync(CancellationToken ct = default);
}

public class CampaignSender : ICampaignSender
{
    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly ILinkTracker _tracker;
    private readonly IComplianceFooter _footer;
    private readonly ISuppressions _suppress;
    private readonly ISegmentService _segments;
    private readonly IQuotaService _quota;
    private readonly ILogger<CampaignSender> _log;

    public CampaignSender(AppDbContext db, IEmailSender email, ILinkTracker tracker,
        IComplianceFooter footer, ISuppressions suppress, ISegmentService segments, IQuotaService quota, ILogger<CampaignSender> log)
    { _db = db; _email = email; _tracker = tracker; _footer = footer; _suppress = suppress; _segments = segments; _quota = quota; _log = log; }

    // ── Recipient resolution (segment or list, minus suppressed/unsubscribed) ────────
    private async Task<List<Contact>> RecipientsAsync(Campaign c, CancellationToken ct)
    {
        List<Contact> candidates;
        if (c.SegmentId is int sid)
        {
            var seg = await _db.Segments.FirstOrDefaultAsync(s => s.Id == sid && s.TenantId == c.TenantId, ct);
            candidates = seg == null ? new() : await _segments.MatchAsync(c.TenantId, seg, ct);
        }
        else
        {
            candidates = await _db.Contacts
                .Where(x => x.TenantId == c.TenantId && (c.ListId == null || x.ListId == c.ListId))
                .ToListAsync(ct);
        }
        var blocked = await _suppress.BlockedSetAsync(c.TenantId, marketing: true, ct);
        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.TenantId, ct);
        var blockedDomains = Compliance.ParseBlockedDomains(tenant?.BlockedDomainsCsv);
        return candidates.Where(x => x.Subscribed && !blocked.Contains(x.Email)
            && !Compliance.IsDomainBlocked(x.Email, blockedDomains)
            && !IsSnoozed(x)).ToList();
    }

    /// <summary>A contact who chose "pause emails" on the preference center is skipped for marketing campaigns
    /// until the snooze date passes (behaviour-triggered automations still run).</summary>
    private static bool IsSnoozed(Contact c)
    {
        var attrs = ContactAttributes.Parse(c.AttributesJson);
        return attrs.TryGetValue("_snooze_until", out var v)
            && DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d)
            && d > DateTime.UtcNow;
    }

    /// <summary>The actual send loop for a set of recipients with a given subject + optional A/B variant tag.</summary>
    private async Task<(int sent, int failed)> SendToAsync(Campaign c, IEnumerable<Contact> recipients, string subject, string? variant, CancellationToken ct)
    {
        // Enforce the monthly send quota — only send up to what's left this month.
        var (_, _, remaining) = await _quota.MonthAsync(c.TenantId, ct);
        var list = recipients.ToList();
        if (list.Count > remaining)
        {
            _log.LogWarning("Campaign {Id}: quota cap — {Remaining} of {Total} will send this month", c.Id, remaining, list.Count);
            list = list.Take(remaining).ToList();
        }
        int sent = 0, failed = 0;
        var preheaderPrefix = PreheaderBlock(c.Preheader);
        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.TenantId, ct);
        var trackBase = tenant != null && tenant.TrackingReady ? $"https://{tenant.TrackingDomain}" : null;
        var utm = Utm.Build(tenant, c.Name);
        foreach (var r in list)
        {
            var (ok, _) = await SendOneAsync(c, r, subject, variant, tenant, trackBase, utm, ct);
            if (ok) sent++; else failed++;
            await Task.Delay(60, ct);   // gentle pacing on a shared relay
        }
        return (sent, failed);
    }

    /// <summary>Compose + send ONE recipient's email and record the SendLog (not saved here — the caller saves).
    /// Shared by the immediate send loop and the send-time-optimized queue processor.</summary>
    private async Task<(bool ok, string? err)> SendOneAsync(Campaign c, Contact r, string subject, string? variant,
        Tenant? tenant, string? trackBase, string? utm, CancellationToken ct)
    {
        // Hand out a unique discount code for {{coupon}} (in subject and/or body), reused per recipient.
        var (subj, rawBody) = await CouponService.ApplyAsync(_db, c.TenantId, r.Email, subject, c.BodyHtml, ct);
        var html = PreheaderBlock(c.Preheader) + Branding.Wrap(Personalization.Apply(rawBody, r), tenant);
        var (token, tracked) = _tracker.Prepare(html, trackBase, utm);
        var body = await _footer.AppendAsync(tracked, c.TenantId, token, ct);   // compliance footer + unsubscribe link
        var (ok, err) = await _email.SendAsync(r.Email, subj, body, c.FromEmail, c.FromName, _footer.UnsubHeaders(token), c.TenantId, ct);
        _db.SendLogs.Add(new SendLog { TenantId = c.TenantId, CampaignId = c.Id, ToEmail = r.Email, Ok = ok, Error = err, Token = token, Variant = variant });
        return (ok, err);
    }

    // ── Send-time optimization: queue each recipient for THEIR best local hour ───────
    public async Task<int> QueueOptimizedAsync(int campaignId, CancellationToken ct = default)
    {
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null) return 0;
        var recipients = await RecipientsAsync(c, ct);
        if (recipients.Count == 0)
        {
            c.Status = CampaignStatus.Sent; c.SentAt = DateTime.UtcNow; c.Recipients = 0;
            await _db.SaveChangesAsync(ct);
            return 0;
        }
        var (_, _, remaining) = await _quota.MonthAsync(c.TenantId, ct);
        if (recipients.Count > remaining) recipients = recipients.Take(remaining).ToList();

        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.TenantId, ct);
        var tz = tenant?.TimeZoneId;
        var emails = recipients.Select(r => r.Email).ToList();
        var opens = await _db.SendLogs.Where(s => s.TenantId == c.TenantId && s.OpenedAt != null && emails.Contains(s.ToEmail))
            .Select(s => new { s.ToEmail, s.OpenedAt }).ToListAsync(ct);
        var byEmail = opens.GroupBy(o => o.ToEmail, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => SendTime.BestHour(g.Select(x => x.OpenedAt!.Value), tz), StringComparer.OrdinalIgnoreCase);
        int? wsHour = SendTime.Best(opens.Select(o => o.OpenedAt!.Value), tz).hour;   // workspace fallback
        const int defaultHour = 10;

        c.Status = CampaignStatus.Sending; c.Recipients = recipients.Count; c.Sent = 0; c.Failed = 0;
        foreach (var r in recipients)
        {
            int hour = byEmail.TryGetValue(r.Email, out var h) && h != null ? h.Value : (wsHour ?? defaultHour);
            _db.ScheduledSends.Add(new ScheduledSend
            {
                TenantId = c.TenantId, CampaignId = c.Id, ToEmail = r.Email, Subject = c.Subject,
                DueAt = SendTime.NextHourOccurrenceUtc(hour, tz)
            });
        }
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Campaign {Id}: queued {N} recipients for send-time optimization", c.Id, recipients.Count);
        return recipients.Count;
    }

    public async Task ProcessDueScheduledSendsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var due = await _db.ScheduledSends.Where(s => s.Status == "pending" && s.DueAt <= now)
            .OrderBy(s => s.DueAt).Take(200).ToListAsync(ct);
        if (due.Count == 0) return;

        var campIds = due.Select(d => d.CampaignId).Distinct().ToList();
        var camps = (await _db.Campaigns.Where(x => campIds.Contains(x.Id)).ToListAsync(ct)).ToDictionary(x => x.Id);
        var tenantIds = camps.Values.Select(x => x.TenantId).Distinct().ToList();
        var tenMap = (await _db.Tenants.AsNoTracking().Where(x => tenantIds.Contains(x.Id)).ToListAsync(ct)).ToDictionary(x => x.Id);

        foreach (var row in due)
        {
            if (!camps.TryGetValue(row.CampaignId, out var c)
                || c.Status is CampaignStatus.Failed) { row.Status = "skipped"; continue; }
            // Re-check the recipient is still sendable at send time (they may have unsubscribed/snoozed after queuing).
            var contact = await _db.Contacts.FirstOrDefaultAsync(x => x.TenantId == c.TenantId && x.Email == row.ToEmail, ct);
            if (contact == null || !contact.Subscribed
                || await _suppress.IsBlockedAsync(c.TenantId, row.ToEmail, marketing: true, ct)
                || IsSnoozed(contact)) { row.Status = "skipped"; continue; }
            var (_, _, remaining) = await _quota.MonthAsync(c.TenantId, ct);
            if (remaining <= 0) { row.Status = "skipped"; continue; }

            var tenant = tenMap.GetValueOrDefault(c.TenantId);
            var trackBase = tenant != null && tenant.TrackingReady ? $"https://{tenant.TrackingDomain}" : null;
            var utm = Utm.Build(tenant, c.Name);
            var (ok, _) = await SendOneAsync(c, contact, row.Subject, row.Variant, tenant, trackBase, utm, ct);
            row.Status = ok ? "sent" : "failed"; row.SentAt = now;
            if (ok) c.Sent++; else c.Failed++;
            await Task.Delay(50, ct);
        }
        await _db.SaveChangesAsync(ct);

        // Mark a campaign Sent once none of its queued sends remain pending.
        foreach (var c in camps.Values.Where(c => c.Status == CampaignStatus.Sending))
        {
            if (!await _db.ScheduledSends.AnyAsync(s => s.CampaignId == c.Id && s.Status == "pending", ct))
            {
                c.Status = CampaignStatus.Sent; c.SentAt = DateTime.UtcNow;
            }
        }
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>A hidden preview-text block for the top of the email body (shown after the subject in inboxes),
    /// followed by zero-width padding so the real body text doesn't leak into the preview. Empty when no preheader.</summary>
    private static string PreheaderBlock(string? preheader)
    {
        if (string.IsNullOrWhiteSpace(preheader)) return "";
        var text = System.Net.WebUtility.HtmlEncode(preheader.Trim());
        var pad = string.Concat(Enumerable.Repeat("&zwnj;&nbsp;", 40));
        return $"<div style=\"display:none;max-height:0;overflow:hidden;mso-hide:all;font-size:1px;line-height:1px;color:#ffffff;opacity:0;\">{text}{pad}</div>";
    }

    public async Task<(int sent, int failed)> SendAsync(int campaignId, CancellationToken ct = default)
    {
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null) return (0, 0);

        var recipients = await RecipientsAsync(c, ct);
        c.Status = CampaignStatus.Sending;
        c.Recipients = recipients.Count;
        await _db.SaveChangesAsync(ct);

        var (sent, failed) = await SendToAsync(c, recipients, c.Subject, null, ct);

        c.Sent = sent; c.Failed = failed; c.SentAt = DateTime.UtcNow;
        c.Status = failed > 0 && sent == 0 ? CampaignStatus.Failed : CampaignStatus.Sent;
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Campaign {Id} sent={Sent} failed={Failed}", c.Id, sent, failed);
        return (sent, failed);
    }

    public async Task<(int sent, int failed, int candidates)> ResendToNonOpenersAsync(int campaignId, string? newSubject, CancellationToken ct = default)
    {
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null) return (0, 0, 0);

        var logs = await _db.SendLogs.Where(s => s.CampaignId == campaignId && s.TenantId == c.TenantId).ToListAsync(ct);
        var opened = logs.Where(s => s.OpenedAt != null).Select(s => s.ToEmail).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nonOpeners = logs.Where(s => s.Ok && !opened.Contains(s.ToEmail)).Select(s => s.ToEmail)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (nonOpeners.Count == 0) return (0, 0, 0);

        // Resolve to current, still-subscribed contacts, minus the suppression list.
        var blocked = await _suppress.BlockedSetAsync(c.TenantId, marketing: true, ct);
        var recipients = await _db.Contacts
            .Where(x => x.TenantId == c.TenantId && x.Subscribed && nonOpeners.Contains(x.Email))
            .ToListAsync(ct);
        recipients = recipients.Where(x => !blocked.Contains(x.Email))
            .GroupBy(x => x.Email, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        if (recipients.Count == 0) return (0, 0, nonOpeners.Count);

        var subject = string.IsNullOrWhiteSpace(newSubject) ? c.Subject : newSubject.Trim();
        var (sent, failed) = await SendToAsync(c, recipients, subject, null, ct);
        c.Sent += sent; c.Failed += failed;
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Campaign {Id} re-sent to non-openers: {Sent}/{Cand}", c.Id, sent, nonOpeners.Count);
        return (sent, failed, nonOpeners.Count);
    }

    public async Task SendAbTestAsync(int campaignId, CancellationToken ct = default)
    {
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null) return;
        var recipients = await RecipientsAsync(c, ct);

        // Need at least one recipient per variant to run a test; otherwise just send variant A to all.
        var pct = Math.Clamp(c.AbTestPercent, 1, 100);
        var testCount = Math.Max(2, recipients.Count * pct / 100);
        if (recipients.Count < 4 || testCount < 2 || !c.IsAbTest)
        {
            await SendAsync(campaignId, ct);
            return;
        }
        testCount = Math.Min(testCount, recipients.Count);
        var testGroup = recipients.Take(testCount).ToList();
        var half = testGroup.Count / 2;
        var groupA = testGroup.Take(half).ToList();
        var groupB = testGroup.Skip(half).ToList();

        c.Status = CampaignStatus.Testing;
        c.Recipients = recipients.Count;
        c.AbTestStartedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var (sa, fa) = await SendToAsync(c, groupA, c.Subject, "A", ct);
        var (sb, fb) = await SendToAsync(c, groupB, c.AbSubjectB, "B", ct);
        c.Sent = sa + sb; c.Failed = fa + fb;
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Campaign {Id} A/B test sent A={A} B={B}", c.Id, sa, sb);
    }

    public async Task FinalizeAbAsync(int campaignId, CancellationToken ct = default)
    {
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null || c.Status != CampaignStatus.Testing) return;

        bool byClicks = string.Equals(c.AbWinnerMetric, "clicks", StringComparison.OrdinalIgnoreCase);
        var logs = await _db.SendLogs.Where(s => s.CampaignId == c.Id && s.Variant != null).ToListAsync(ct);
        int Metric(string v) => byClicks
            ? logs.Count(s => s.Variant == v && s.ClickedAt != null)
            : logs.Count(s => s.Variant == v && s.OpenedAt != null);
        var aM = Metric("A"); var bM = Metric("B");
        var winner = bM > aM ? "B" : "A";   // ties → A
        c.AbWinner = winner;
        var winningSubject = winner == "B" ? c.AbSubjectB : c.Subject;

        var all = await RecipientsAsync(c, ct);
        var alreadySent = logs.Select(s => s.ToEmail).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var remainder = all.Where(r => !alreadySent.Contains(r.Email)).ToList();

        var (sent, failed) = await SendToAsync(c, remainder, winningSubject, winner, ct);
        c.Sent += sent; c.Failed += failed; c.SentAt = DateTime.UtcNow;
        c.Status = CampaignStatus.Sent;
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Campaign {Id} A/B winner={Winner} (A={A} B={B}); remainder sent={Sent}", c.Id, winner, aM, bM, sent);
    }
}
