using System.Text;
using MailFlows.Data;

namespace MailFlows.Services;

/// <summary>Builds the UTM query fragment appended to links in campaign/automation emails, so the recipient's
/// own analytics (GA4, their store) can attribute the traffic. Returns null when the workspace has UTM off.</summary>
public static class Utm
{
    public static string? Build(Tenant? t, string? campaignName)
    {
        if (t == null || !t.UtmTracking) return null;
        var src = Slug(string.IsNullOrWhiteSpace(t.UtmSource) ? "postlys" : t.UtmSource);
        var camp = Slug(campaignName);
        if (src.Length == 0) src = "postlys";
        var sb = new StringBuilder();
        sb.Append("utm_source=").Append(src).Append("&utm_medium=email");
        if (camp.Length > 0) sb.Append("&utm_campaign=").Append(camp);
        return sb.ToString();
    }

    private static string Slug(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var sb = new StringBuilder();
        char last = '\0';
        foreach (var ch in s.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) { sb.Append(ch); last = ch; }
            else if (last != '-' && sb.Length > 0) { sb.Append('-'); last = '-'; }
        }
        return sb.ToString().Trim('-');
    }
}
