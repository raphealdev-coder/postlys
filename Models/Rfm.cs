namespace MailFlows.Models;

/// <summary>RFM-style customer classification (Recency / Frequency / Monetary) computed from a contact's
/// purchases and email engagement. Powers the one-click "Smart segments" and the <c>rfm</c> segment field.
/// Thresholds are deliberately simple and explainable; tune later per workspace if needed.</summary>
public static class Rfm
{
    public record Label(string Key, string Name, string Desc, string Color, string Icon);

    public static readonly List<Label> Labels = new()
    {
        new("vip",      "VIPs",                   "Recent, frequent, high-value buyers",        "emerald", "sparkle"),
        new("loyal",    "Loyal",                  "Repeat customers who keep coming back",      "blue",    "shield"),
        new("active",   "Customers",              "Bought recently — keep them engaged",        "orange",  "cart"),
        new("new",      "New",                    "Joined recently, 0–1 orders",                "violet",  "users"),
        new("at_risk",  "At risk",                "Good customers going quiet — win them back", "amber",   "clock"),
        new("lost",     "Lost",                   "Haven't bought in a long time",              "rose",    "flag"),
        new("engaged",  "Engaged (no purchase)",  "Open & click but haven't bought yet",        "cyan",    "mail"),
        new("prospect", "Prospects",              "On the list, not engaged yet",               "stone",   "users"),
    };

    public static Label? Of(string key) => Labels.FirstOrDefault(l => l.Key == key);

    /// <param name="orders">lifetime order count</param>
    /// <param name="spentMinor">lifetime spend in minor units</param>
    /// <param name="lastOrderDays">days since last order, null if never</param>
    /// <param name="lastSeenDays">days since last open/click, null if never</param>
    /// <param name="createdDays">days since the contact joined</param>
    public static string Classify(int orders, long spentMinor, int? lastOrderDays, int? lastSeenDays, int createdDays)
    {
        if (orders > 0)
        {
            int lod = lastOrderDays ?? 9999;
            if (orders >= 3 && lod <= 90) return "vip";
            if (orders >= 2 && lod <= 180) return "loyal";
            if (lod <= 120) return "active";
            if (lod <= 300) return "at_risk";
            return "lost";
        }
        if (createdDays <= 30) return "new";
        int lsd = lastSeenDays ?? 9999;
        if (lsd <= 60) return "engaged";
        return "prospect";
    }

    /// <summary>The actionable auto-segments offered one-click on the Segments page (label → ready rule).</summary>
    public static readonly (string Key, string Name)[] SmartSegments =
    {
        ("vip", "VIPs"), ("loyal", "Loyal customers"), ("active", "Recent customers"),
        ("at_risk", "At-risk customers"), ("lost", "Lost customers (win-back)"),
        ("new", "New subscribers"), ("engaged", "Engaged non-buyers"),
    };
}
