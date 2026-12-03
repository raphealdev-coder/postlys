using System.Text.RegularExpressions;
using MailFlows.Data;

namespace MailFlows.Services;

/// <summary>Replaces {{merge}} tags in email HTML — {{name}}, {{email}} and any custom field key — with a
/// contact's values (HTML-encoded). Unknown tags fall back to empty so nothing leaks a raw {{token}}.</summary>
public static class Personalization
{
    private static readonly Regex Tag = new(@"\{\{\s*([a-zA-Z0-9_]+)\s*\}\}", RegexOptions.Compiled);

    public static string Apply(string? html, Contact c)
    {
        if (string.IsNullOrEmpty(html)) return html ?? "";
        var attrs = ContactAttributes.Parse(c.AttributesJson);
        string Enc(string s) => System.Net.WebUtility.HtmlEncode(s);
        return Tag.Replace(html, m =>
        {
            var key = m.Groups[1].Value.ToLowerInvariant();
            if (key == "name") return Enc(string.IsNullOrWhiteSpace(c.Name) ? "there" : c.Name!);
            if (key == "email") return Enc(c.Email ?? "");
            foreach (var kv in attrs) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return Enc(kv.Value);
            return ""; // unknown tag → blank
        });
    }
}
