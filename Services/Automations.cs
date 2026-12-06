using System.Text.Json;
using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Enrols contacts into automations — on a trigger (a new contact) or by hand (a list).</summary>
public interface IAutomationEnroller
{
    /// <summary>Enrol a single contact into every ACTIVE automation whose trigger matches. De-duped per contact.</summary>
    Task EnrollOnTriggerAsync(int tenantId, int contactId, string trigger, CancellationToken ct = default);
    /// <summary>Manually enrol a list's subscribed contacts (or the whole workspace if listId is null) into one automation.</summary>
    Task<int> EnrollListAsync(int automationId, int? listId, CancellationToken ct = default);
    /// <summary>Enrol one contact into a specific automation. Skips if already enrolled (within dedupDays, if given —
    /// null = ever). Used by date/segment trigger scanning (dedupDays lets a yearly date re-enrol next year).</summary>
    Task<bool> EnrollContactIntoAsync(int automationId, int contactId, int? dedupDays, CancellationToken ct = default);
    /// <summary>Manually enrol a segment's current matching contacts into one automation (once per contact).</summary>
    Task<int> EnrollSegmentAsync(int automationId, int segmentId, CancellationToken ct = default);
}

public class AutomationEnroller : IAutomationEnroller
{
    private readonly AppDbContext _db;
    private readonly ISegmentService _segments;
    public AutomationEnroller(AppDbContext db, ISegmentService segments) { _db = db; _segments = segments; }

    public async Task EnrollOnTriggerAsync(int tenantId, int contactId, string trigger, CancellationToken ct = default)
    {
        var autos = await _db.Automations
            .Where(a => a.TenantId == tenantId && a.Status == AutomationStatus.Active && a.TriggerType == trigger)
            .Select(a => a.Id).ToListAsync(ct);
        if (autos.Count == 0) return;

        foreach (var aid in autos)
        {
            if (await _db.AutomationEnrollments.AnyAsync(e => e.AutomationId == aid && e.ContactId == contactId, ct)) continue;
            _db.AutomationEnrollments.Add(new AutomationEnrollment
            {
                TenantId = tenantId, AutomationId = aid, ContactId = contactId,
                StepIndex = 0, NextRunAt = DateTime.UtcNow, Status = "active"
            });
            var a = await _db.Automations.FindAsync(new object?[] { aid }, ct);
            if (a != null) a.Enrolled += 1;
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> EnrollListAsync(int automationId, int? listId, CancellationToken ct = default)
    {
        var a = await _db.Automations.FindAsync(new object?[] { automationId }, ct);
        if (a == null) return 0;
        var contacts = await _db.Contacts
            .Where(c => c.TenantId == a.TenantId && c.Subscribed && (listId == null || c.ListId == listId))
            .Select(c => c.Id).ToListAsync(ct);

        var already = await _db.AutomationEnrollments
            .Where(e => e.AutomationId == automationId).Select(e => e.ContactId).ToListAsync(ct);
        var set = already.ToHashSet();

        int added = 0;
        foreach (var cid in contacts)
        {
            if (set.Contains(cid)) continue;
            _db.AutomationEnrollments.Add(new AutomationEnrollment
            {
                TenantId = a.TenantId, AutomationId = automationId, ContactId = cid,
                StepIndex = 0, NextRunAt = DateTime.UtcNow, Status = "active"
            });
            added++;
        }
        a.Enrolled += added;
        await _db.SaveChangesAsync(ct);
        return added;
    }

    public async Task<bool> EnrollContactIntoAsync(int automationId, int contactId, int? dedupDays, CancellationToken ct = default)
    {
        var a = await _db.Automations.FindAsync(new object?[] { automationId }, ct);
        if (a == null || a.Status != AutomationStatus.Active) return false;
        var q = _db.AutomationEnrollments.Where(e => e.AutomationId == automationId && e.ContactId == contactId);
        bool already = dedupDays is int d
            ? await q.AnyAsync(e => e.CreatedAt >= DateTime.UtcNow.AddDays(-d), ct)
            : await q.AnyAsync(ct);
        if (already) return false;
        _db.AutomationEnrollments.Add(new AutomationEnrollment
        { TenantId = a.TenantId, AutomationId = automationId, ContactId = contactId, StepIndex = 0, NextRunAt = DateTime.UtcNow, Status = "active" });
        a.Enrolled += 1;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> EnrollSegmentAsync(int automationId, int segmentId, CancellationToken ct = default)
    {
        var a = await _db.Automations.FindAsync(new object?[] { automationId }, ct);
        if (a == null || a.Status != AutomationStatus.Active) return 0;
        var seg = await _db.Segments.FirstOrDefaultAsync(s => s.Id == segmentId && s.TenantId == a.TenantId, ct);
        if (seg == null) return 0;
        var matches = await _segments.MatchAsync(a.TenantId, seg, ct);
        int added = 0;
        foreach (var c in matches)
            if (await EnrollContactIntoAsync(automationId, c.Id, null, ct)) added++;
        return added;
    }
}

/// <summary>Background worker: advances active enrolments through their automation's steps — sends emails, applies
/// waits, moves contacts between lists, exits. Polls every 20s. One step-run per contact per due tick, chaining
/// consecutive instant steps so an email sequence fires promptly and only a Wait parks the contact.</summary>
public class AutomationRunner : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AutomationRunner> _log;
    private static readonly JsonSerializerOptions J = new() { PropertyNameCaseInsensitive = true };

    public AutomationRunner(IServiceScopeFactory scopes, ILogger<AutomationRunner> log)
    { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(stop); }
            catch (Exception ex) { _log.LogError(ex, "Automation runner tick failed"); }
            try { await Task.Delay(TimeSpan.FromSeconds(20), stop); } catch { }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var email = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var tracker = scope.ServiceProvider.GetRequiredService<ILinkTracker>();
        var footer = scope.ServiceProvider.GetRequiredService<IComplianceFooter>();
        var suppress = scope.ServiceProvider.GetRequiredService<ISuppressions>();
        var quota = scope.ServiceProvider.GetRequiredService<IQuotaService>();
        var now = DateTime.UtcNow;

        var due = await db.AutomationEnrollments
            .Where(e => e.Status == "active" && e.NextRunAt <= now)
            .OrderBy(e => e.NextRunAt).Take(100).ToListAsync(ct);
        if (due.Count == 0) return;

        foreach (var e in due)
        {
            var a = await db.Automations.FindAsync(new object?[] { e.AutomationId }, ct);
            if (a == null || a.Status != AutomationStatus.Active) { e.Status = "exited"; continue; }
            JsonElement[] steps;
            try { steps = JsonSerializer.Deserialize<JsonElement[]>(a.StepsJson, J) ?? Array.Empty<JsonElement>(); }
            catch { steps = Array.Empty<JsonElement>(); }

            var contact = await db.Contacts.FirstOrDefaultAsync(c => c.Id == e.ContactId, ct);
            if (contact == null) { e.Status = "exited"; continue; }

            // Walk the step TREE with a path cursor (handles nested branch sub-flows + waits inside them).
            var cursor = ParseCursor(e.CursorJson, e.StepIndex);
            var guard = 0;
            while (guard++ < 200)
            {
                var sOpt = StepAt(steps, cursor);
                if (sOpt == null) { e.Status = "done"; break; }
                var step = sOpt.Value;
                var type = Str(step, "type").ToLowerInvariant();

                if (type == "wait")
                {
                    var val = Int(step, "value", 1);
                    var unit = Str(step, "unit").ToLowerInvariant();
                    var span = unit switch { "minutes" => TimeSpan.FromMinutes(val), "days" => TimeSpan.FromDays(val), _ => TimeSpan.FromHours(val) };
                    e.NextRunAt = now.Add(span);
                    var nx = Advance(steps, cursor);
                    if (nx == null) { e.Status = "done"; break; }
                    cursor = nx; break;   // parked until NextRunAt
                }
                if (type == "exit") { e.Status = "exited"; break; }
                if (type == "email")
                {
                    await SendStepEmailAsync(db, email, tracker, footer, suppress, quota, a, contact, Str(step, "subject"), Str(step, "html"), ct);
                    var nx = Advance(steps, cursor); if (nx == null) { e.Status = "done"; break; } cursor = nx; continue;
                }
                if (type is "listadd" or "listremove")
                {
                    contact.ListId = type == "listadd" ? Int(step, "listId", 0) is var lid && lid > 0 ? lid : contact.ListId : null;
                    var nx = Advance(steps, cursor); if (nx == null) { e.Status = "done"; break; } cursor = nx; continue;
                }
                if (type == "branch")
                {
                    var cond = Str(step, "condition").ToLowerInvariant();
                    bool pass = cond switch
                    {
                        "clicked"    => await db.SendLogs.AnyAsync(s => s.AutomationId == a.Id && s.ToEmail == contact.Email && s.ClickedAt != null, ct),
                        "subscribed" => contact.Subscribed,
                        _            => await db.SendLogs.AnyAsync(s => s.AutomationId == a.Id && s.ToEmail == contact.Email && s.OpenedAt != null, ct), // opened
                    };
                    var side = pass ? "yes" : "no";
                    if (GetArray(step, side).Length > 0)
                        cursor = new List<object>(cursor) { side, 0 };   // descend into the chosen path
                    else { var nx = Advance(steps, cursor); if (nx == null) { e.Status = "done"; break; } cursor = nx; }
                    continue;
                }
                var skip = Advance(steps, cursor); if (skip == null) { e.Status = "done"; break; } cursor = skip; // unknown → skip
            }
            e.CursorJson = CursorToJson(cursor);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SendStepEmailAsync(AppDbContext db, IEmailSender email, ILinkTracker tracker,
        IComplianceFooter footer, ISuppressions suppress, IQuotaService quota,
        Automation a, Contact contact, string subject, string html, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(subject) || !contact.Subscribed) return;
        if (await suppress.IsBlockedAsync(a.TenantId, contact.Email, marketing: true, ct)) return;   // opted out
        var (_, _, remaining) = await quota.MonthAsync(a.TenantId, ct);
        if (remaining <= 0) return;   // monthly send quota reached — skip (the step is consumed)
        var tnt = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == a.TenantId, ct);
        var trackBase = tnt != null && tnt.TrackingReady ? $"https://{tnt.TrackingDomain}" : null;
        var utm = Utm.Build(tnt, a.Name);
        var (subj, rawHtml) = await CouponService.ApplyAsync(db, a.TenantId, contact.Email, subject, html, ct);
        var (token, tracked) = tracker.Prepare(Branding.Wrap(Personalization.Apply(rawHtml, contact), tnt), trackBase, utm);
        var body = await footer.AppendAsync(tracked, a.TenantId, token, ct);   // compliance footer + unsubscribe link
        var (ok, err) = await email.SendAsync(contact.Email, subj, body, null, null, footer.UnsubHeaders(token), a.TenantId, ct);
        db.SendLogs.Add(new SendLog { TenantId = a.TenantId, CampaignId = 0, AutomationId = a.Id, ToEmail = contact.Email, Ok = ok, Error = err, Token = token });
        if (ok) a.Sent += 1;
        await Task.Delay(60, ct); // gentle pacing
    }

    // ── Tree cursor helpers ─────────────────────────────────────────────────────
    // Cursor = alternating (int index, string side)* ending with an int index, e.g. [0] or [2,"yes",1].
    private static List<object> ParseCursor(string json, int fallbackIndex)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json);
            var list = new List<object>();
            foreach (var el in doc.RootElement.EnumerateArray())
                list.Add(el.ValueKind == JsonValueKind.Number ? el.GetInt32() : (object)(el.GetString() ?? ""));
            if (list.Count == 0) list.Add(fallbackIndex);
            return list;
        }
        catch { return new List<object> { fallbackIndex }; }
    }
    private static string CursorToJson(List<object>? c) => JsonSerializer.Serialize(c ?? new List<object>());

    private static JsonElement[] GetArray(JsonElement step, string side) =>
        step.ValueKind == JsonValueKind.Object && step.TryGetProperty(side, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().ToArray() : Array.Empty<JsonElement>();

    // The step at a cursor, or null if the path runs off the end.
    private static JsonElement? StepAt(JsonElement[] root, List<object> c)
    {
        if (c.Count == 0) return null;
        var arr = root; var k = 0;
        while (true)
        {
            if (c[k] is not int idx || idx < 0 || idx >= arr.Length) return null;
            var step = arr[idx];
            if (k == c.Count - 1) return step;
            if (k + 1 >= c.Count || c[k + 1] is not string side) return null;
            arr = GetArray(step, side);
            k += 2;
        }
    }

    // The array the LAST int segment indexes into.
    private static JsonElement[] ArrayContaining(JsonElement[] root, List<object> c)
    {
        var arr = root; var k = 0;
        while (k < c.Count - 1)
        {
            var idx = (int)c[k]; var side = (string)c[k + 1];
            arr = GetArray(arr[idx], side); k += 2;
        }
        return arr;
    }

    // The cursor of the next step after completing the one at `c` (pops out of finished sub-flows). Null = done.
    private static List<object>? Advance(JsonElement[] root, List<object> c)
    {
        c = new List<object>(c);
        while (c.Count > 0)
        {
            var pos = c.Count - 1;
            var idx = (int)c[pos];
            var arr = ArrayContaining(root, c);
            if (idx + 1 < arr.Length) { c[pos] = idx + 1; return c; }
            c.RemoveAt(pos);                      // off the end of this (sub-)flow
            if (c.Count > 0) c.RemoveAt(c.Count - 1); // drop the "yes"/"no" side → re-advance the parent branch
            else return null;
        }
        return null;
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static int Int(JsonElement e, string name, int def)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
            if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s)) return s;
        }
        return def;
    }
}
