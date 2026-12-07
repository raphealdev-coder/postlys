using System.Text;
using System.Xml;
using MailFlows.Models;
using Microsoft.AspNetCore.Mvc;

namespace MailFlows.Controllers;

/// <summary>Serves the XML sitemap of every public (indexable) page, so search engines and ad landing-page
/// reviewers can discover the full marketing site. The app (authed) pages are excluded — robots.txt blocks them.</summary>
public class SeoController : Controller
{
    private readonly IConfiguration _config;
    public SeoController(IConfiguration config) => _config = config;

    private string Base()
    {
        var b = _config["App:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(b)) return b.TrimEnd('/');
        return $"{Request.Scheme}://{Request.Host}";
    }

    [Route("/sitemap.xml")]
    public IActionResult Sitemap()
    {
        var b = Base();
        var urls = new List<(string loc, string freq, string pri)>
        {
            ("/", "weekly", "1.0"),
            ("/features", "weekly", "0.9"),
            ("/pricing", "weekly", "0.9"),
            ("/integrations", "monthly", "0.7"),
            ("/customers", "monthly", "0.6"),
            ("/compare", "monthly", "0.8"),
            ("/migrate", "monthly", "0.8"),
            ("/partners", "monthly", "0.5"),
            ("/resources", "weekly", "0.6"),
            ("/blog", "weekly", "0.7"),
            ("/changelog", "weekly", "0.5"),
            ("/support", "monthly", "0.4"),
            ("/demo", "monthly", "0.5"),
            ("/status", "weekly", "0.3"),
            ("/tools/roi-calculator", "monthly", "0.7"),
            ("/tools/email-revenue-calculator", "monthly", "0.7"),
            ("/tools/list-growth-calculator", "monthly", "0.7"),
            ("/tools/subject-line-generator", "monthly", "0.7"),
            ("/guides", "weekly", "0.6"),
            ("/docs", "weekly", "0.6"),
            ("/account/register", "monthly", "0.5"),
            ("/privacy", "yearly", "0.3"),
            ("/terms", "yearly", "0.3"),
            ("/acceptable-use", "yearly", "0.3"),
        };
        foreach (var p in ProductPages.All) urls.Add(($"/{p.Slug}", "monthly", "0.7"));
        foreach (var f in FeaturePages.All) urls.Add(($"/features/{f.Slug}", "monthly", "0.7"));
        foreach (var post in BlogLibrary.Posts) urls.Add(($"/blog/{post.Slug}", "monthly", "0.6"));
        foreach (var c in Marketing.Competitors) { urls.Add(($"/compare/{c.Slug}", "monthly", "0.8")); urls.Add(($"/migrate/{c.Slug}", "monthly", "0.7")); }
        urls.Add(("/migrate/any", "monthly", "0.6"));
        foreach (var g in GuideLibrary.All) urls.Add(($"/guides/{g.Slug}", "monthly", "0.5"));
        foreach (var d in DocLibrary.All) urls.Add(($"/docs/{d.Slug}", "monthly", "0.4"));

        var sb = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
        using (var w = XmlWriter.Create(sb, settings))
        {
            w.WriteStartDocument();
            w.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            foreach (var (loc, freq, pri) in urls.GroupBy(u => u.loc).Select(g => g.First()))
            {
                w.WriteStartElement("url");
                w.WriteElementString("loc", b + loc);
                w.WriteElementString("lastmod", today);
                w.WriteElementString("changefreq", freq);
                w.WriteElementString("priority", pri);
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteEndDocument();
        }
        return Content(sb.ToString(), "application/xml", Encoding.UTF8);
    }
}
