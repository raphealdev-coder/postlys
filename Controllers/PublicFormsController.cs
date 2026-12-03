using System.Text.Json;
using System.Text.RegularExpressions;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Public hosted signup forms at /f/{slug}. No auth — anyone can view and submit. Submissions create
/// (or re-opt-in) a contact, set custom fields, add to a list and fire the "contact.created" automation.</summary>
[Route("f")]
public class PublicFormsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISuppressions _suppress;
    private readonly IAutomationEnroller _enroller;
    private readonly IEmailSender _email;
    private readonly IWebhookDispatcher _webhooks;
    private readonly string _base;
    public PublicFormsController(AppDbContext db, ISuppressions suppress, IAutomationEnroller enroller, IEmailSender email, IWebhookDispatcher webhooks, IConfiguration config)
    { _db = db; _suppress = suppress; _enroller = enroller; _email = email; _webhooks = webhooks; _base = (config["App:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/'); }

    private async Task<SignupForm?> Load(string slug) =>
        await _db.SignupForms.FirstOrDefaultAsync(f => f.Slug == slug && f.Active);

    private async Task<List<ContactField>> FieldsFor(SignupForm f)
    {
        var keys = ParseKeys(f.FieldsJson);
        if (keys.Count == 0) return new();
        return await _db.ContactFields.Where(x => x.TenantId == f.TenantId && keys.Contains(x.Key)).ToListAsync();
    }
    private static List<string> ParseKeys(string? json)
    { try { return JsonSerializer.Deserialize<List<string>>(json ?? "[]") ?? new(); } catch { return new(); } }

    [HttpGet("{slug}")]
    public async Task<IActionResult> Show(string slug, bool embed = false)
    {
        var f = await Load(slug);
        if (f == null) return View("NotFound");
        ViewBag.Fields = await FieldsFor(f);
        ViewBag.Embed = embed;
        return View("Show", f);
    }

    [HttpPost("{slug}")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Submit(string slug, bool embed = false)
    {
        var f = await Load(slug);
        if (f == null) return View("NotFound");
        ViewBag.Embed = embed;
        var fields = await FieldsFor(f);
        ViewBag.Fields = fields;

        var form = await Request.ReadFormAsync();
        // Honeypot: a hidden field real users never fill. If it's set, silently pretend success (drop the bot).
        if (!string.IsNullOrWhiteSpace(form["website"]))
        { ViewBag.Done = true; return View("Show", f); }

        var email = (form["email"].ToString() ?? "").Trim().ToLower();
        if (!Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
        { ViewBag.Error = "Please enter a valid email address."; return View("Show", f); }

        var name = f.CollectName ? form["name"].ToString()?.Trim() : null;
        var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fld in fields)
        {
            var v = form[$"attr_{fld.Key}"].ToString();
            if (!string.IsNullOrWhiteSpace(v)) attrs[fld.Key] = v.Trim();
        }

        var existing = await _db.Contacts.FirstOrDefaultAsync(c => c.TenantId == f.TenantId && c.Email == email && c.ListId == f.ListId);
        Contact? added = null;
        bool alreadyConfirmed = existing is { Subscribed: true };
        if (existing == null)
        {
            added = new Contact
            {
                TenantId = f.TenantId, Email = email, Name = string.IsNullOrWhiteSpace(name) ? null : name,
                ListId = f.ListId, Source = "form", AttributesJson = ContactAttributes.Serialize(attrs),
                Subscribed = !f.DoubleOptIn,
                ConfirmToken = f.DoubleOptIn ? Guid.NewGuid().ToString("N") : null
            };
            _db.Contacts.Add(added);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(name)) existing.Name = name;
            if (attrs.Count > 0)
            {
                var merged = ContactAttributes.Parse(existing.AttributesJson);
                foreach (var kv in attrs) merged[kv.Key] = kv.Value;
                existing.AttributesJson = ContactAttributes.Serialize(merged);
            }
            if (f.DoubleOptIn && !existing.Subscribed) existing.ConfirmToken ??= Guid.NewGuid().ToString("N");
            else if (!f.DoubleOptIn) existing.Subscribed = true;
        }
        f.Submissions += 1;
        await _db.SaveChangesAsync();

        // Double opt-in: email a confirmation link; stay unsubscribed + un-enrolled until they click it.
        if (f.DoubleOptIn && !alreadyConfirmed)
        {
            var c = added ?? existing!;
            if (!string.IsNullOrWhiteSpace(c.ConfirmToken)) await SendConfirmationAsync(f, c);
            ViewBag.Pending = true;
            return View("Show", f);
        }

        // Single opt-in: explicit re-consent clears a prior soft unsubscribe; enrol a brand-new subscriber.
        await _suppress.ResubscribeAsync(f.TenantId, email);
        if (added != null)
        {
            await _enroller.EnrollOnTriggerAsync(f.TenantId, added.Id, "contact.created");
            await _webhooks.EnqueueAsync(f.TenantId, "contact.subscribed", new { email, source = "form" });
        }
        ViewBag.Done = true;
        return View("Show", f);
    }

    [HttpGet("confirm/{token}")]
    public async Task<IActionResult> Confirm(string token)
    {
        var c = await _db.Contacts.FirstOrDefaultAsync(x => x.ConfirmToken == token);
        if (c == null) { ViewBag.Invalid = true; return View("Confirmed"); }
        c.Subscribed = true; c.ConfirmToken = null;
        await _db.SaveChangesAsync();
        await _suppress.ResubscribeAsync(c.TenantId, c.Email);
        await _enroller.EnrollOnTriggerAsync(c.TenantId, c.Id, "contact.created");
        await _webhooks.EnqueueAsync(c.TenantId, "contact.subscribed", new { email = c.Email, source = "form" });
        ViewBag.Confirmed = true;
        return View("Confirmed");
    }

    private async Task SendConfirmationAsync(SignupForm f, Contact c)
    {
        var t = await _db.Tenants.FindAsync(f.TenantId);
        var org = !string.IsNullOrWhiteSpace(t?.OrgName) ? t!.OrgName : (t?.Name ?? "us");
        var url = $"{_base}/f/confirm/{c.ConfirmToken}";
        string E(string s) => System.Net.WebUtility.HtmlEncode(s);
        var html =
            "<div style=\"max-width:480px;margin:0 auto;font-family:Arial,Helvetica,sans-serif;color:#231a15\">" +
            $"<h1 style=\"font-size:20px\">Confirm your subscription</h1>" +
            $"<p style=\"color:#55504a;font-size:14px;line-height:1.6\">Thanks for signing up to {E(org)}. Please confirm your email address to start receiving our emails.</p>" +
            $"<p style=\"margin:24px 0\"><a href=\"{url}\" style=\"background:#ea580c;color:#fff;text-decoration:none;font-weight:600;padding:12px 24px;border-radius:8px;display:inline-block\">Confirm subscription</a></p>" +
            $"<p style=\"color:#9a938a;font-size:12px\">If you didn't sign up, you can safely ignore this email.</p></div>";
        await _email.SendAsync(c.Email, $"Confirm your subscription to {org}", html, null, org);
    }
}
