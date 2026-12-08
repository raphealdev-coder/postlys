using System.Text.RegularExpressions;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

public class ContactsController : AppBaseController
{
    private readonly IAutomationEnroller _enroller;
    private readonly IWebhookDispatcher _webhooks;
    private readonly ISegmentService _segments;
    public ContactsController(AppDbContext db, UserManager<ApplicationUser> users, IAutomationEnroller enroller, IWebhookDispatcher webhooks, ISegmentService segments)
        : base(db, users) { _enroller = enroller; _webhooks = webhooks; _segments = segments; }

    /// <summary>A single contact's profile: fields, email engagement, orders, automations and matching segments.</summary>
    public async Task<IActionResult> Profile(int id)
    {
        var c = await Db.Contacts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        ViewData["Title"] = string.IsNullOrWhiteSpace(c.Name) ? c.Email : c.Name;
        ViewBag.Contact = c;
        ViewBag.Fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).OrderBy(f => f.Label).ToListAsync();
        ViewBag.ListName = c.ListId == null ? null : await Db.ContactLists.Where(l => l.Id == c.ListId).Select(l => l.Name).FirstOrDefaultAsync();

        // Email history (sends to this address), with campaign / automation names.
        var logs = await Db.SendLogs.Where(s => s.TenantId == TenantId && s.ToEmail == c.Email)
            .OrderByDescending(s => s.SentAt).Take(50).ToListAsync();
        var campNames = await Db.Campaigns.Where(x => x.TenantId == TenantId).Select(x => new { x.Id, x.Name }).ToDictionaryAsync(x => x.Id, x => x.Name);
        var autoNames = await Db.Automations.Where(x => x.TenantId == TenantId).Select(x => new { x.Id, x.Name }).ToDictionaryAsync(x => x.Id, x => x.Name);
        ViewBag.Sends = logs.Select(s => new
        {
            Source = s.AutomationId != null ? (autoNames.TryGetValue(s.AutomationId.Value, out var an) ? an : "Automation")
                   : s.CampaignId > 0 ? (campNames.TryGetValue(s.CampaignId, out var cn) ? cn : "Campaign") : "Transactional",
            s.SentAt, s.OpenedAt, s.ClickedAt, s.Ok
        }).ToList<object>();
        ViewBag.Sent = logs.Count; ViewBag.Opened = logs.Count(l => l.OpenedAt != null); ViewBag.Clicked = logs.Count(l => l.ClickedAt != null);

        // Orders.
        var purchases = await Db.Purchases.Where(p => p.TenantId == TenantId && p.Email == c.Email).OrderByDescending(p => p.OccurredAt).ToListAsync();
        ViewBag.Purchases = purchases.Select(p => new { p.AmountMinor, p.Currency, p.OccurredAt, Campaign = p.CampaignId != null && campNames.TryGetValue(p.CampaignId.Value, out var pn) ? pn : null }).ToList<object>();
        ViewBag.RevenueByCur = purchases.GroupBy(p => p.Currency).Select(g => new { Cur = g.Key, Total = g.Sum(x => x.AmountMinor) }).ToList<object>();

        // Automations the contact is in.
        var enr = await Db.AutomationEnrollments.Where(e => e.TenantId == TenantId && e.ContactId == c.Id).ToListAsync();
        ViewBag.Enrollments = enr.Select(e => new { Name = autoNames.TryGetValue(e.AutomationId, out var n) ? n : "Automation", e.Status, e.CreatedAt }).ToList<object>();

        // Segments this contact currently matches.
        var openedSet = (await Db.SendLogs.Where(s => s.TenantId == TenantId && s.OpenedAt != null).Select(s => s.ToEmail).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var clickedSet = (await Db.SendLogs.Where(s => s.TenantId == TenantId && s.ClickedAt != null).Select(s => s.ToEmail).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sctx = new SegmentContext { Opened = openedSet, Clicked = clickedSet };
        var segs = await Db.Segments.Where(s => s.TenantId == TenantId).ToListAsync();
        ViewBag.Segments = segs.Where(sg => _segments.Matches(sg.Match, _segments.ParseRules(sg.RulesJson), c, sctx)).Select(sg => sg.Name).ToList();
        ViewBag.SuppressionReason = await Db.Suppressions.Where(s => s.TenantId == TenantId && s.Email == c.Email)
            .OrderByDescending(s => s.CreatedAt).Select(s => s.Reason).FirstOrDefaultAsync();
        return View();
    }

    public async Task<IActionResult> Index(int? listId, int page = 1, int pageSize = 50)
    {
        ViewData["Title"] = "Contacts";
        ViewBag.Lists = await Db.ContactLists.Where(l => l.TenantId == TenantId).OrderBy(l => l.Name).ToListAsync();
        ViewBag.Fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).OrderBy(f => f.Label).ToListAsync();
        ViewBag.ActiveList = listId;

        // Page-size filter (50/100/200/500 per page) + 1-based paging over the full set.
        var allowed = new[] { 50, 100, 200, 500 };
        if (!allowed.Contains(pageSize)) pageSize = 50;
        var baseQuery = Db.Contacts.Where(c => c.TenantId == TenantId && (listId == null || c.ListId == listId));
        var total = await baseQuery.CountAsync();                 // true total, not the page size
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        if (page < 1) page = 1;
        if (page > totalPages) page = totalPages;
        var contacts = await baseQuery
            .OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        ViewBag.Contacts = contacts;
        ViewBag.Total = total;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalPages = totalPages;
        ViewBag.PageSizes = allowed;
        // Deliverability status per contact: bounce/complaint come from the suppression list (keyed by email).
        var emails = contacts.Select(c => c.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ViewBag.Suppressed = (await Db.Suppressions.Where(s => s.TenantId == TenantId && emails.Contains(s.Email)).ToListAsync())
            .GroupBy(s => s.Email, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First().Reason, StringComparer.OrdinalIgnoreCase);
        return View();
    }

    // ── Custom fields ───────────────────────────────────────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddField(string label, string type)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var key = Slug(label);
        if (string.IsNullOrWhiteSpace(key)) { TempData["Err"] = "Give the field a name."; return RedirectToAction(nameof(Index)); }
        if (await Db.ContactFields.AnyAsync(f => f.TenantId == TenantId && f.Key == key)) { TempData["Err"] = "A field with that name already exists."; return RedirectToAction(nameof(Index)); }
        type = type is "number" or "date" ? type : "text";
        Db.ContactFields.Add(new ContactField { TenantId = TenantId, Key = key, Label = label.Trim(), Type = type });
        await Db.SaveChangesAsync();
        TempData["Ok"] = $"Custom field “{label.Trim()}” added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteField(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var f = await Db.ContactFields.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (f != null) { Db.ContactFields.Remove(f); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    // ── Edit a contact (name + custom field values) ──────────────────────────────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, string? name, string? tags)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Contacts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        c.Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        c.Tags = NormalizeTags(tags);
        var fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).ToListAsync();
        var attrs = ContactAttributes.Parse(c.AttributesJson);
        foreach (var f in fields)
        {
            var v = Request.Form[$"attr_{f.Key}"].ToString();
            if (string.IsNullOrWhiteSpace(v)) attrs.Remove(f.Key);
            else attrs[f.Key] = v.Trim();
        }
        c.AttributesJson = ContactAttributes.Serialize(attrs);
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Contact updated.";
        return RedirectToAction(nameof(Index), new { listId = c.ListId });
    }

    private static string Slug(string? s) => new string((s ?? "").Trim().ToLowerInvariant()
        .Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray()).Trim('_');

    /// <summary>Lowercase, trimmed, de-duplicated, comma-joined tags.</summary>
    private static string NormalizeTags(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags)) return "";
        var set = tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return string.Join(",", set);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateList(string name)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (!string.IsNullOrWhiteSpace(name))
        { Db.ContactLists.Add(new ContactList { TenantId = TenantId, Name = name.Trim() }); await Db.SaveChangesAsync(); TempData["Ok"] = "List created."; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string email, string? name, int? listId)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (!IsEmail(email)) { TempData["Err"] = "Enter a valid email."; return RedirectToAction(nameof(Index), new { listId }); }
        var exists = await Db.Contacts.AnyAsync(c => c.TenantId == TenantId && c.Email == email.ToLower() && c.ListId == listId);
        if (!exists)
        {
            var c = new Contact { TenantId = TenantId, Email = email.Trim().ToLower(), Name = name?.Trim(), ListId = listId };
            Db.Contacts.Add(c); await Db.SaveChangesAsync();
            await _enroller.EnrollOnTriggerAsync(TenantId, c.Id, "contact.created");
            await _webhooks.EnqueueAsync(TenantId, "contact.subscribed", new { email = c.Email, name = c.Name });
            TempData["Ok"] = "Contact added.";
        }
        else TempData["Err"] = "That contact is already on this list.";
        return RedirectToAction(nameof(Index), new { listId });
    }

    // Paste a block of emails (one per line, optional "email,name") → bulk import.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(string bulk, int? listId)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        int added = 0;
        var have = (await Db.Contacts.Where(c => c.TenantId == TenantId && c.ListId == listId).Select(c => c.Email).ToListAsync()).ToHashSet();
        var fresh = new List<Contact>();
        foreach (var raw in (bulk ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = raw.Split(',', 2);
            var em = parts[0].Trim().ToLower();
            if (!IsEmail(em) || have.Contains(em)) continue;
            var c = new Contact { TenantId = TenantId, Email = em, Name = parts.Length > 1 ? parts[1].Trim() : null, ListId = listId, Source = "import" };
            Db.Contacts.Add(c); fresh.Add(c);
            have.Add(em); added++;
        }
        await Db.SaveChangesAsync();
        foreach (var c in fresh) await _enroller.EnrollOnTriggerAsync(TenantId, c.Id, "contact.created");
        TempData["Ok"] = $"Imported {added} contact(s).";
        return RedirectToAction(nameof(Index), new { listId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Contacts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c != null) { Db.Contacts.Remove(c); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index), new { listId = c?.ListId });
    }

    // ── GDPR: export one contact's data + "right to be forgotten" ────────────────
    /// <summary>Download everything Postlys holds about one contact as JSON (data-subject access request).</summary>
    public async Task<IActionResult> ExportOne(int id)
    {
        var c = await Db.Contacts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        var sends = await Db.SendLogs.Where(s => s.TenantId == TenantId && s.ToEmail == c.Email)
            .OrderByDescending(s => s.SentAt)
            .Select(s => new { s.SentAt, s.CampaignId, s.AutomationId, s.Ok, s.OpenedAt, s.ClickedAt }).ToListAsync();
        var orders = await Db.Purchases.Where(p => p.TenantId == TenantId && p.Email == c.Email)
            .OrderByDescending(p => p.OccurredAt)
            .Select(p => new { p.AmountMinor, p.Currency, p.OrderRef, p.CampaignId, p.OccurredAt }).ToListAsync();
        var suppression = await Db.Suppressions.Where(s => s.TenantId == TenantId && s.Email == c.Email)
            .Select(s => new { s.Reason, s.CreatedAt }).ToListAsync();
        var data = new
        {
            exportedAt = DateTime.UtcNow,
            contact = new { c.Email, c.Name, c.Subscribed, c.Source, c.Tags, c.CreatedAt, c.UnsubscribedAt, attributes = ContactAttributes.Parse(c.AttributesJson) },
            emailHistory = sends,
            orders,
            suppression
        };
        var json = System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        var safe = new string(c.Email.Where(ch => char.IsLetterOrDigit(ch) || ch is '@' or '.').ToArray());
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json", $"contact-{safe}.json");
    }

    /// <summary>Right to be forgotten: erase the contact and all PII tied to their email in this workspace
    /// (sends, orders, carts, enrollments, suppression entries).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Forget(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Contacts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        var email = c.Email;
        Db.SendLogs.RemoveRange(Db.SendLogs.Where(s => s.TenantId == TenantId && s.ToEmail == email));
        Db.Purchases.RemoveRange(Db.Purchases.Where(p => p.TenantId == TenantId && p.Email == email));
        Db.Carts.RemoveRange(Db.Carts.Where(x => x.TenantId == TenantId && x.Email == email));
        Db.Suppressions.RemoveRange(Db.Suppressions.Where(s => s.TenantId == TenantId && s.Email == email));
        Db.AutomationEnrollments.RemoveRange(Db.AutomationEnrollments.Where(e => e.TenantId == TenantId && e.ContactId == c.Id));
        Db.Contacts.Remove(c);
        await Db.SaveChangesAsync();
        await AuditAsync("contact.forgotten", $"Erased contact {email}");
        TempData["Ok"] = $"{email} and all their data have been erased from this workspace.";
        return RedirectToAction(nameof(Index), new { listId = c.ListId });
    }

    // ── CSV export ────────────────────────────────────────────────────────────
    public async Task<IActionResult> Export(int? listId)
    {
        var fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).OrderBy(f => f.Label).ToListAsync();
        var contacts = await Db.Contacts.Where(c => c.TenantId == TenantId && (listId == null || c.ListId == listId))
            .OrderBy(c => c.CreatedAt).ToListAsync();
        var sb = new System.Text.StringBuilder();
        var header = new List<string> { "email", "name", "subscribed", "source", "created" };
        header.AddRange(fields.Select(f => f.Key));
        sb.Append(string.Join(",", header.Select(Csv))).Append("\r\n");
        foreach (var c in contacts)
        {
            var attrs = ContactAttributes.Parse(c.AttributesJson);
            var row = new List<string> { c.Email, c.Name ?? "", c.Subscribed ? "true" : "false", c.Source, c.CreatedAt.ToString("o") };
            row.AddRange(fields.Select(f => attrs.TryGetValue(f.Key, out var v) ? v : ""));
            sb.Append(string.Join(",", row.Select(Csv))).Append("\r\n");
        }
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"contacts-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    // ── CSV import (file upload, maps columns to email/name + custom fields) ──────
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportCsv(IFormFile? file, int? listId)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (file == null || file.Length == 0) { TempData["Err"] = "Choose a CSV file to upload."; return RedirectToAction(nameof(Index), new { listId }); }

        string content;
        using (var reader = new StreamReader(file.OpenReadStream())) content = await reader.ReadToEndAsync();
        var rows = ParseCsv(content);
        if (rows.Count < 2) { TempData["Err"] = "That file has no data rows."; return RedirectToAction(nameof(Index), new { listId }); }

        // Map header columns → email / name / custom-field keys (match a field's key OR label).
        var fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).ToListAsync();
        var head = rows[0].Select(h => h.Trim()).ToList();
        int emailIdx = head.FindIndex(h => h.Equals("email", StringComparison.OrdinalIgnoreCase));
        int nameIdx = head.FindIndex(h => h.Equals("name", StringComparison.OrdinalIgnoreCase));
        if (emailIdx < 0) { TempData["Err"] = "The CSV needs an \"email\" column."; return RedirectToAction(nameof(Index), new { listId }); }
        var colToField = new Dictionary<int, string>();
        for (int i = 0; i < head.Count; i++)
        {
            var f = fields.FirstOrDefault(x => x.Key.Equals(head[i], StringComparison.OrdinalIgnoreCase) || x.Label.Equals(head[i], StringComparison.OrdinalIgnoreCase));
            if (f != null) colToField[i] = f.Key;
        }

        var existing = await Db.Contacts.Where(c => c.TenantId == TenantId && c.ListId == listId).ToListAsync();
        var byEmail = existing.GroupBy(c => c.Email).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        int added = 0, updated = 0;
        var fresh = new List<Contact>();
        foreach (var row in rows.Skip(1))
        {
            if (emailIdx >= row.Count) continue;
            var em = row[emailIdx].Trim().ToLower();
            if (!IsEmail(em)) continue;
            var name = nameIdx >= 0 && nameIdx < row.Count ? row[nameIdx].Trim() : null;
            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in colToField) if (kv.Key < row.Count && !string.IsNullOrWhiteSpace(row[kv.Key])) attrs[kv.Value] = row[kv.Key].Trim();

            if (byEmail.TryGetValue(em, out var c))
            {
                if (!string.IsNullOrWhiteSpace(name)) c.Name = name;
                if (attrs.Count > 0)
                {
                    var merged = ContactAttributes.Parse(c.AttributesJson);
                    foreach (var kv in attrs) merged[kv.Key] = kv.Value;
                    c.AttributesJson = ContactAttributes.Serialize(merged);
                }
                updated++;
            }
            else
            {
                var nc = new Contact { TenantId = TenantId, Email = em, Name = string.IsNullOrWhiteSpace(name) ? null : name, ListId = listId, Source = "import", AttributesJson = ContactAttributes.Serialize(attrs) };
                Db.Contacts.Add(nc); fresh.Add(nc); byEmail[em] = nc; added++;
            }
        }
        await Db.SaveChangesAsync();
        foreach (var c in fresh) await _enroller.EnrollOnTriggerAsync(TenantId, c.Id, "contact.created");
        TempData["Ok"] = $"Imported {added} new contact(s)" + (updated > 0 ? $", updated {updated}." : ".");
        return RedirectToAction(nameof(Index), new { listId });
    }

    private static string Csv(string s) => s.IndexOfAny(new[] { '"', ',', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    /// <summary>Minimal RFC-4180 CSV parse: handles quoted fields, escaped quotes and newlines inside quotes.</summary>
    private static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new System.Text.StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (inQuotes)
            {
                if (ch == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; } else inQuotes = false; }
                else field.Append(ch);
            }
            else
            {
                if (ch == '"') inQuotes = true;
                else if (ch == ',') { row.Add(field.ToString()); field.Clear(); }
                else if (ch == '\r') { /* skip */ }
                else if (ch == '\n') { row.Add(field.ToString()); field.Clear(); rows.Add(row); row = new List<string>(); }
                else field.Append(ch);
            }
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows.Where(r => r.Count > 0 && !(r.Count == 1 && string.IsNullOrWhiteSpace(r[0]))).ToList();
    }

    private static bool IsEmail(string? s) => !string.IsNullOrWhiteSpace(s) && Regex.IsMatch(s, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");
}
