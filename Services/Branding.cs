using System.Text;
using System.Text.Json;
using MailFlows.Data;

namespace MailFlows.Services;

/// <summary>Applies a workspace's branding (logo, colours, fonts, social links) around a campaign/automation
/// email body, producing the branded shell recipients see. Pure/stateless so it can be unit-tested and called
/// from both the campaign sender and the automation runner. The compliance footer (unsubscribe + postal
/// address) is appended separately, below whatever this returns.</summary>
public static class Branding
{
    public record Social(string Network, string Url);

    public static List<Social> ParseSocial(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            var items = JsonSerializer.Deserialize<List<Social>>(json);
            return items?.Where(s => !string.IsNullOrWhiteSpace(s.Url)).ToList() ?? new();
        }
        catch { return new(); }
    }

    public static string SerializeSocial(IEnumerable<Social> items) =>
        JsonSerializer.Serialize(items.Where(s => !string.IsNullOrWhiteSpace(s.Url)
            && !string.IsNullOrWhiteSpace(s.Network)).ToList());

    /// <summary>Wrap a campaign body fragment in the tenant's branded shell. Safe to call with defaults —
    /// a workspace that never touched Branding still gets a tidy, consistent frame.</summary>
    public static string Wrap(string bodyHtml, Tenant? t)
    {
        if (t == null) return bodyHtml;
        var bg = Safe(t.BrandEmailBg, "#f5f5f4");
        var bar = Safe(t.BrandSecondary, "#1c1917");
        var primary = Safe(t.BrandPrimary, "#ea580c");
        var bodyFont = string.IsNullOrWhiteSpace(t.BrandBodyFont) ? "Helvetica, Arial, sans-serif" : t.BrandBodyFont;
        var headFont = string.IsNullOrWhiteSpace(t.BrandHeadingFont) ? bodyFont : t.BrandHeadingFont;
        var logo = (t.BrandLogoUrl ?? "").Trim();
        var socials = ParseSocial(t.BrandSocialJson);

        var sb = new StringBuilder();
        // Heading font + link/button colour as a best-effort <style> block (most inbox clients honour it).
        sb.Append("<style>.pl-body h1,.pl-body h2,.pl-body h3,.pl-body h4{font-family:").Append(Attr(headFont))
          .Append(";} .pl-body a{color:").Append(Attr(primary)).Append(";} .pl-body .button,.pl-body a.button{background:")
          .Append(Attr(primary)).Append(";color:#ffffff !important;}</style>");

        sb.Append("<div style=\"background:").Append(Attr(bg)).Append(";padding:24px 12px;font-family:").Append(Attr(bodyFont))
          .Append(";color:#1c1917;\">");
        sb.Append("<table role=\"presentation\" align=\"center\" cellpadding=\"0\" cellspacing=\"0\" width=\"600\" ")
          .Append("style=\"max-width:600px;width:100%;margin:0 auto;background:#ffffff;border-radius:10px;overflow:hidden;\">");

        // Header bar with logo (only when a logo is set).
        if (logo.Length > 0)
        {
            sb.Append("<tr><td style=\"background:").Append(Attr(bar))
              .Append(";text-align:center;padding:18px;\"><img src=\"").Append(Attr(logo))
              .Append("\" alt=\"\" style=\"max-height:44px;max-width:220px;height:auto;\" /></td></tr>");
        }

        // Body.
        sb.Append("<tr><td class=\"pl-body\" style=\"padding:28px 28px 20px;font-family:").Append(Attr(bodyFont))
          .Append(";font-size:15px;line-height:1.6;color:#1c1917;\">").Append(bodyHtml).Append("</td></tr>");

        // Social footer bar (only when there are links).
        if (socials.Count > 0)
        {
            sb.Append("<tr><td style=\"background:").Append(Attr(bar)).Append(";text-align:center;padding:16px;\">");
            foreach (var s in socials)
                sb.Append("<a href=\"").Append(Attr(s.Url)).Append("\" style=\"color:#ffffff;text-decoration:none;font-size:13px;margin:0 8px;font-family:")
                  .Append(Attr(bodyFont)).Append(";\">").Append(System.Net.WebUtility.HtmlEncode(Label(s.Network))).Append("</a>");
            sb.Append("</td></tr>");
        }

        sb.Append("</table></div>");
        return sb.ToString();
    }

    private static string Safe(string? color, string fallback)
    {
        var c = (color ?? "").Trim();
        return System.Text.RegularExpressions.Regex.IsMatch(c, "^#?[0-9a-fA-F]{3,8}$")
            ? (c.StartsWith('#') ? c : "#" + c) : fallback;
    }
    // Minimal attribute escaping for values placed inside double-quoted HTML attributes.
    private static string Attr(string s) => (s ?? "").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    private static string Label(string network) => string.IsNullOrWhiteSpace(network) ? "Link"
        : char.ToUpper(network[0]) + network[1..].ToLower();
}
