using System.Text.Json;
using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Reads/writes a contact's custom-field values (stored as a flat JSON object).</summary>
public static class ContactAttributes
{
    private static readonly JsonSerializerOptions J = new();
    public static Dictionary<string, string> Parse(string? json)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return d;
        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, J);
            if (raw != null)
                foreach (var kv in raw)
                    d[kv.Key] = kv.Value.ValueKind == JsonValueKind.String ? (kv.Value.GetString() ?? "") : kv.Value.ToString();
        }
        catch { }
        return d;
    }
    public static string Serialize(Dictionary<string, string> d) =>
        JsonSerializer.Serialize(d.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value));
}

public record SegmentRule(string Field, string Op, string? Value);

/// <summary>Precomputed per-tenant context a segment needs beyond the Contact row (activity sets).</summary>
public class SegmentContext
{
    public HashSet<string> Opened = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Clicked = new(StringComparer.OrdinalIgnoreCase);
}

public interface ISegmentService
{
    List<SegmentRule> ParseRules(string? json);
    Task<List<Contact>> MatchAsync(int tenantId, Segment seg, CancellationToken ct = default);
    Task<List<Contact>> MatchRulesAsync(int tenantId, string match, string rulesJson, CancellationToken ct = default);
    bool Matches(string match, List<SegmentRule> rules, Contact c, SegmentContext ctx);
}

public class SegmentService : ISegmentService
{
    private readonly AppDbContext _db;
    private static readonly JsonSerializerOptions J = new() { PropertyNameCaseInsensitive = true };
    public SegmentService(AppDbContext db) => _db = db;

    public List<SegmentRule> ParseRules(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<SegmentRule>>(json, J) ?? new(); }
        catch { return new(); }
    }

    public Task<List<Contact>> MatchAsync(int tenantId, Segment seg, CancellationToken ct = default)
        => MatchRulesAsync(tenantId, seg.Match, seg.RulesJson, ct);

    public async Task<List<Contact>> MatchRulesAsync(int tenantId, string match, string rulesJson, CancellationToken ct = default)
    {
        var rules = ParseRules(rulesJson);
        var contacts = await _db.Contacts.Where(c => c.TenantId == tenantId).ToListAsync(ct);
        var ctx = new SegmentContext();
        if (rules.Any(r => r.Field is "opened" or "clicked"))
        {
            ctx.Opened = (await _db.SendLogs.Where(s => s.TenantId == tenantId && s.OpenedAt != null).Select(s => s.ToEmail).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            ctx.Clicked = (await _db.SendLogs.Where(s => s.TenantId == tenantId && s.ClickedAt != null).Select(s => s.ToEmail).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        return contacts.Where(c => Matches(match, rules, c, ctx)).ToList();
    }

    public bool Matches(string match, List<SegmentRule> rules, Contact c, SegmentContext ctx)
    {
        if (rules.Count == 0) return true; // no rules → everyone
        bool any = string.Equals(match, "any", StringComparison.OrdinalIgnoreCase);
        var attrs = ContactAttributes.Parse(c.AttributesJson);
        foreach (var r in rules)
        {
            bool ok = EvalRule(r, c, attrs, ctx);
            if (any && ok) return true;
            if (!any && !ok) return false;
        }
        return !any; // all-mode: survived every rule; any-mode: none matched
    }

    private static bool EvalRule(SegmentRule r, Contact c, Dictionary<string, string> attrs, SegmentContext ctx)
    {
        var op = (r.Op ?? "").ToLowerInvariant();
        var val = r.Value ?? "";
        switch (r.Field)
        {
            case "subscribed": return op == "is_true" ? c.Subscribed : op == "is_false" ? !c.Subscribed : false;
            case "opened": { var b = ctx.Opened.Contains(c.Email); return op == "is_true" ? b : !b; }
            case "clicked": { var b = ctx.Clicked.Contains(c.Email); return op == "is_true" ? b : !b; }
            case "source": return TextOp(op, c.Source ?? "", val);
            case "tags":
            {
                var tagList = c.TagList.ToList();
                return op switch
                {
                    "has" or "contains" => tagList.Any(t => t.Equals(val, StringComparison.OrdinalIgnoreCase)),
                    "not_has" or "not_contains" => !tagList.Any(t => t.Equals(val, StringComparison.OrdinalIgnoreCase)),
                    "is_set" => tagList.Count > 0,
                    "is_not_set" => tagList.Count == 0,
                    _ => false,
                };
            }
            case "email": return TextOp(op, c.Email ?? "", val);
            case "name": return TextOp(op, c.Name ?? "", val);
            case "created": return DateOp(op, c.CreatedAt, val);
            case "list":
                return op switch
                {
                    "equals" => c.ListId?.ToString() == val,
                    "not_equals" => c.ListId?.ToString() != val,
                    "is_set" => c.ListId != null,
                    "is_not_set" => c.ListId == null,
                    _ => false,
                };
            default:
                if (r.Field != null && r.Field.StartsWith("attr:"))
                {
                    var key = r.Field.Substring(5);
                    attrs.TryGetValue(key, out var av); av ??= "";
                    if (op is "gt" or "lt") return NumOp(op, av, val);
                    if (op is "before" or "after" or "in_last_days") return av != "" && DateTime.TryParse(av, out var d) && DateOp(op, d, val);
                    return TextOp(op, av, val);
                }
                return false;
        }
    }

    private static bool IsEmpty(string s) => string.IsNullOrWhiteSpace(s);
    private static bool TextOp(string op, string actual, string val) => op switch
    {
        "equals" => actual.Equals(val, StringComparison.OrdinalIgnoreCase),
        "not_equals" => !actual.Equals(val, StringComparison.OrdinalIgnoreCase),
        "contains" => actual.Contains(val, StringComparison.OrdinalIgnoreCase),
        "not_contains" => !actual.Contains(val, StringComparison.OrdinalIgnoreCase),
        "is_set" => !IsEmpty(actual),
        "is_not_set" => IsEmpty(actual),
        _ => false,
    };
    private static bool NumOp(string op, string actual, string val)
    {
        if (op == "is_set") return !IsEmpty(actual);
        if (op == "is_not_set") return IsEmpty(actual);
        if (!double.TryParse(actual, out var a) || !double.TryParse(val, out var v)) return false;
        return op switch { "equals" => a == v, "not_equals" => a != v, "gt" => a > v, "lt" => a < v, _ => false };
    }
    private static bool DateOp(string op, DateTime actual, string val)
    {
        if (op == "in_last_days") return int.TryParse(val, out var days) && actual >= DateTime.UtcNow.AddDays(-Math.Abs(days));
        if (op == "is_set") return true;
        if (!DateTime.TryParse(val, out var d)) return false;
        return op switch { "before" => actual < d, "after" => actual > d.AddDays(1).AddTicks(-1), _ => false };
    }
}
