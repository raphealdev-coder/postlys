using System.Text.RegularExpressions;

namespace MailFlows.Services;

/// <summary>Rewrites an email's HTML for open/click tracking: wraps links through /t/c/{token} and appends a
/// 1×1 pixel at /t/o/{token}. The per-send token is stored on the SendLog so events resolve back to it.</summary>
public interface ILinkTracker
{
    /// <summary>Returns a fresh token and the tracked HTML. Base URL comes from config (App:BaseUrl), unless
    /// <paramref name="baseOverride"/> (a verified custom tracking domain base, e.g. https://click.brand.com)
    /// is supplied.</summary>
    (string token, string html) Prepare(string html, string? baseOverride = null);
}

public class LinkTracker : ILinkTracker
{
    private readonly string _base;
    public LinkTracker(IConfiguration config)
        => _base = (config["App:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/');

    private static readonly Regex Href = new("href=\"(https?://[^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public (string, string) Prepare(string html, string? baseOverride = null)
    {
        var token = Guid.NewGuid().ToString("N");
        html ??= "";
        var baseUrl = string.IsNullOrWhiteSpace(baseOverride) ? _base : baseOverride!.TrimEnd('/');

        // Wrap outbound links so a click is recorded, then redirected.
        html = Href.Replace(html, m =>
        {
            var url = m.Groups[1].Value;
            return $"href=\"{baseUrl}/t/c/{token}?u={Uri.EscapeDataString(url)}\"";
        });

        // Add the open pixel — inside <body> if the content is a full document, else at the end.
        var pixel = $"<img src=\"{baseUrl}/t/o/{token}\" width=\"1\" height=\"1\" alt=\"\" style=\"display:none\">";
        html = InsertBeforeBodyEnd(html, pixel);
        return (token, html);
    }

    private static readonly Regex BodyEnd = new("</body>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>Inserts a snippet just before a closing &lt;/body&gt; tag, or appends it if there isn't one.</summary>
    public static string InsertBeforeBodyEnd(string html, string snippet)
    {
        html ??= "";
        var m = BodyEnd.Match(html);
        return m.Success ? html.Substring(0, m.Index) + snippet + html.Substring(m.Index) : html + snippet;
    }
}
