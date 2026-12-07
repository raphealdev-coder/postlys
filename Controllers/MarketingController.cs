using MailFlows.Data;
using MailFlows.Models;
using MailFlows.Services;
using Microsoft.AspNetCore.Mvc;

namespace MailFlows.Controllers;

/// <summary>Public SEO/ad landing pages: competitor comparisons, migration pages, partners and free tools.
/// These are the high-intent pages ad traffic lands on ("<tool> alternative", "migrate from <tool>").</summary>
public class MarketingController : Controller
{
    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    public MarketingController(AppDbContext db, IEmailSender email) { _db = db; _email = email; }

    [Route("/compare")]
    public IActionResult Compare()
    {
        ViewData["Title"] = "Postlys vs the alternatives";
        ViewData["Desc"] = "See how Postlys compares to Klaviyo, Mailchimp, Brevo, Omnisend, ActiveCampaign and Constant Contact — one platform for marketing, lifecycle and transactional email.";
        return View();
    }

    [Route("/compare/{slug}")]
    public IActionResult CompareDetail(string slug)
    {
        var c = Marketing.Find(slug);
        if (c == null) return NotFound();
        ViewData["Title"] = $"Postlys vs {c.Name} — a {c.Name} alternative";
        ViewData["Desc"] = $"Looking for a {c.Name} alternative? See how Postlys compares on pricing, automations, transactional email and setup — and migrate for free.";
        ViewBag.Competitor = c;
        return View();
    }

    [Route("/migrate")]
    public IActionResult Migrate()
    {
        ViewData["Title"] = "Migrate to Postlys — free, guided";
        ViewData["Desc"] = "Move from Klaviyo, Mailchimp, Brevo, Omnisend or any email platform to Postlys. Bring your contacts, templates and automations — we'll help, at no cost.";
        return View();
    }

    [Route("/migrate/{slug}")]
    public IActionResult MigrateDetail(string slug)
    {
        if (slug == "any")
        {
            ViewData["Title"] = "Migrate from any email platform to Postlys";
            ViewData["Desc"] = "Switch to Postlys from any provider. Export your contacts, import in minutes, and keep your sending reputation intact.";
            ViewBag.Competitor = null;
            return View();
        }
        var c = Marketing.Find(slug);
        if (c == null) return NotFound();
        ViewData["Title"] = $"Migrate from {c.Name} to Postlys";
        ViewData["Desc"] = $"Moving off {c.Name}? Bring your contacts, lists and flows to Postlys in minutes — free migration help included.";
        ViewBag.Competitor = c;
        return View();
    }

    [Route("/partners")]
    public IActionResult Partners()
    {
        ViewData["Title"] = "Partner with Postlys";
        ViewData["Desc"] = "Agencies, developers and affiliates: build on Postlys, refer clients and grow with us. Join the Postlys partner program.";
        return View();
    }

    // ── Feature / channel landing pages (data-driven) ──
    [Route("/features/{slug}")]
    public IActionResult FeatureDetail(string slug)
    {
        var f = FeaturePages.Find(slug);
        if (f == null) return NotFound();
        ViewData["Title"] = f.NavLabel;
        ViewData["Desc"] = f.Sub;
        ViewBag.Feature = f;
        return View();
    }

    // ── Resources ──
    [Route("/resources")]
    public IActionResult Resources()
    {
        ViewData["Title"] = "Resources";
        ViewData["Desc"] = "Guides, ebooks, checklists and free tools to grow your email revenue — from the Postlys team.";
        return View();
    }

    [Route("/blog")]
    public IActionResult Blog()
    {
        ViewData["Title"] = "Blog";
        ViewData["Desc"] = "Practical email marketing advice — deliverability, automation, ecommerce and growth — from Postlys.";
        return View();
    }

    [Route("/blog/{slug}")]
    public IActionResult BlogPost(string slug)
    {
        var p = BlogLibrary.Find(slug);
        if (p == null) return NotFound();
        ViewData["Title"] = p.Title;
        ViewData["Desc"] = p.Excerpt;
        ViewBag.Post = p;
        return View();
    }

    [Route("/changelog")]
    public IActionResult Changelog()
    {
        ViewData["Title"] = "What's new";
        ViewData["Desc"] = "The latest features and improvements shipped to Postlys.";
        return View();
    }

    // ── Free tools (lead magnets + SEO) ──
    [Route("/tools/roi-calculator")]
    public IActionResult RoiCalculator() => Tool("roi", "Email ROI Calculator",
        "Free email marketing ROI calculator — estimate the revenue your email program can generate from your list size, send volume and conversion rate.");

    [Route("/tools/email-revenue-calculator")]
    public IActionResult EmailRevenueCalculator() => Tool("revenue", "Email Revenue Calculator",
        "Estimate how much revenue your email list could generate per month — free calculator from Postlys.");

    [Route("/tools/list-growth-calculator")]
    public IActionResult ListGrowthCalculator() => Tool("growth", "List Growth Calculator",
        "See how fast your email list could grow from your site traffic and signup rate — free calculator.");

    private IActionResult Tool(string tool, string title, string desc)
    {
        ViewData["Title"] = title;
        ViewData["Desc"] = desc;
        ViewBag.Tool = tool;
        return View("Calculator");
    }

    [Route("/tools/subject-line-generator")]
    public IActionResult SubjectLineGenerator()
    {
        ViewData["Title"] = "Email Subject Line Generator";
        ViewData["Desc"] = "Free email subject line generator — get high-open-rate subject line ideas for any campaign in seconds.";
        return View();
    }

    // ── Support / demo ──
    [Route("/support")]
    public IActionResult Support()
    {
        ViewData["Title"] = "Support";
        ViewData["Desc"] = "Get help with Postlys — docs, guides and how to reach our team.";
        return View();
    }

    [HttpGet("/demo")]
    public IActionResult Demo()
    {
        ViewData["Title"] = "Book a demo";
        ViewData["Desc"] = "See Postlys in action — book a personalized walkthrough with our team.";
        return View();
    }

    [HttpPost("/demo"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestDemo(string name, string email, string website, string message)
    {
        email = (email ?? "").Trim();
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Length > 254)
        {
            TempData["DemoErr"] = "Please enter a valid email address so we can reach you.";
            return RedirectToAction(nameof(Demo));
        }

        var lead = new DemoRequest
        {
            Name = name.Length > 120 ? name[..120] : name,
            Email = email,
            Website = (website ?? "").Trim() is { Length: > 200 } w ? w[..200] : (website ?? "").Trim(),
            Message = (message ?? "").Trim() is { Length: > 2000 } m ? m[..2000] : (message ?? "").Trim(),
            Source = (Request.Query["utm_source"].ToString() ?? "").Trim(),
        };
        _db.DemoRequests.Add(lead);
        await _db.SaveChangesAsync();

        // Best-effort notify the platform admin — never blocks the thank-you if the relay is down.
        try
        {
            await _email.SendAsync("admin@postlys.com", $"New demo request — {lead.Email}",
                $"<div style='font-family:sans-serif'><h2>New demo request</h2>" +
                $"<p><b>Name:</b> {System.Net.WebUtility.HtmlEncode(lead.Name)}<br>" +
                $"<b>Email:</b> {System.Net.WebUtility.HtmlEncode(lead.Email)}<br>" +
                $"<b>Website:</b> {System.Net.WebUtility.HtmlEncode(lead.Website)}</p>" +
                $"<p>{System.Net.WebUtility.HtmlEncode(lead.Message)}</p>" +
                $"<p style='color:#78716c;font-size:12px'>View all in the admin console under Leads.</p></div>");
        }
        catch { /* lead is already saved; email is a nice-to-have */ }

        TempData["DemoOk"] = "Thanks — we've got your request and will reach out shortly. Meanwhile, you can start free right away.";
        return RedirectToAction(nameof(Demo));
    }

    [HttpGet("/status")]
    public IActionResult Status()
    {
        ViewData["Title"] = "Postlys status";
        ViewData["Desc"] = "Current operational status of the Postlys platform — API, email sending, dashboard and webhooks.";
        return View();
    }

    // ── Legal (required for ad platforms) ──
    [Route("/privacy")]
    public IActionResult Privacy() => Legal("privacy", "Privacy Policy",
        "How Postlys collects, uses and protects your data and your subscribers' data.");

    [Route("/terms")]
    public IActionResult Terms() => Legal("terms", "Terms of Service",
        "The terms that govern your use of Postlys.");

    [Route("/acceptable-use")]
    public IActionResult AcceptableUse() => Legal("acceptable-use", "Acceptable Use Policy",
        "What you may and may not send through Postlys — our anti-spam and acceptable use rules.");

    private IActionResult Legal(string doc, string title, string desc)
    {
        ViewData["Title"] = title;
        ViewData["Desc"] = desc;
        ViewBag.Doc = doc;
        ViewBag.LegalTitle = title;
        return View("Legal");
    }
}
