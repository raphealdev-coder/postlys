using System.Text.RegularExpressions;

namespace MailFlows.Data;

/// <summary>Defense-in-depth sanitizer for stored/rendered email HTML. The editor's
/// own serializer produces clean HTML; this strips active content before persisting
/// and blocks javascript: URLs. For user-authored Custom HTML blocks, upgrading to a
/// parser-based allowlist (Ganss.Xss) is recommended — see email-builder/BACKEND.md.</summary>
public static class EmailHtmlSanitizer
{
    public static string Clean(string? html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        html = Regex.Replace(html, @"<\s*(script|iframe|object|embed|form)\b[^>]*>[\s\S]*?<\s*/\s*\1\s*>", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<\s*(script|iframe|object|embed|form|link|meta)\b[^>]*/?>", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"\son\w+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", "", RegexOptions.IgnoreCase); // inline event handlers
        html = Regex.Replace(html, @"(href|src)\s*=\s*([""']?)\s*javascript:[^""'>\s]*\2", "$1=$2#$2", RegexOptions.IgnoreCase);
        return html;
    }
}
