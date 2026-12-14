using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

public class CampaignsController : AppBaseController
{
    private readonly ICampaignSender _sender;
    private readonly IEmailSender _email;
    private readonly IAiSubjects _ai;
    private readonly IQuotaService _quota;
    public CampaignsController(AppDbContext db, UserManager<ApplicationUser> users, ICampaignSender sender, IEmailSender email, IAiSubjects ai, IQuotaService quota) : base(db, users) { _sender = sender; _email = email; _ai = ai; _quota = quota; }

    public async Task<IActionResult> Index(bool archived = false)
    {
        ViewData["Title"] = "Campaigns";
        ViewBag.ShowArchived = archived;
        ViewBag.ArchivedCount = await Db.Campaigns.CountAsync(c => c.TenantId == TenantId && c.Archived);
        var camps = await Db.Campaigns.Where(c => c.TenantId == TenantId && c.Archived == archived)
            .OrderByDescending(c => c.CreatedAt).ToListAsync();
        ViewBag.Campaigns = camps;

        // Per-campaign engagement for the list (delivered / opened / clicked), in one grouped query.
        var ids = camps.Select(c => c.Id).ToList();
        var stats = await Db.SendLogs.Where(s => s.TenantId == TenantId && ids.Contains(s.CampaignId))
            .GroupBy(s => s.CampaignId)
            .Select(g => new { Id = g.Key, Delivered = g.Count(x => x.Ok), Opened = g.Count(x => x.OpenedAt != null), Clicked = g.Count(x => x.ClickedAt != null) })
            .ToListAsync();
        // int[] (not an anonymous type) so the view's dynamic ViewBag reads it cross-assembly.
        ViewBag.Stats = stats.ToDictionary(x => x.Id, x => new[] { x.Delivered, x.Opened, x.Clicked });

        // Resolve each campaign's audience (list/segment) name so the list can show "To: …".
        var listIds = camps.Where(c => c.ListId != null).Select(c => c.ListId!.Value).Distinct().ToList();
        var segIds = camps.Where(c => c.SegmentId != null).Select(c => c.SegmentId!.Value).Distinct().ToList();
        ViewBag.ListNames = await Db.ContactLists.Where(l => l.TenantId == TenantId && listIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Name);
        ViewBag.SegNames = await Db.Segments.Where(s => s.TenantId == TenantId && segIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        var copy = new Campaign
        {
            TenantId = TenantId, Name = $"{c.Name} (copy)", Subject = c.Subject, Preheader = c.Preheader,
            FromName = c.FromName, FromEmail = c.FromEmail, BodyHtml = c.BodyHtml, DesignJson = c.DesignJson,
            ListId = c.ListId, SegmentId = c.SegmentId,
            IsAbTest = c.IsAbTest, AbSubjectB = c.AbSubjectB, AbTestPercent = c.AbTestPercent,
            AbWinnerMetric = c.AbWinnerMetric, AbTestHours = c.AbTestHours,
            Status = CampaignStatus.Draft   // a fresh editable draft; counters/dates default to zero/null
        };
        Db.Campaigns.Add(copy);
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Campaign duplicated as a draft.";
        return RedirectToAction(nameof(Edit), new { id = copy.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(int id, bool unarchive = false)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        c.Archived = !unarchive;
        await Db.SaveChangesAsync();
        TempData["Ok"] = unarchive ? "Campaign restored." : "Campaign archived.";
        return RedirectToAction(nameof(Index), new { archived = unarchive });
    }

    /// <summary>Per-campaign report: delivery/open/click rates, revenue & conversions, and a per-recipient breakdown.</summary>
    public async Task<IActionResult> Details(int id)
    {
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        ViewData["Title"] = c.Name;

        var logs = await Db.SendLogs.Where(s => s.CampaignId == id && s.TenantId == TenantId)
            .OrderByDescending(s => s.SentAt).Take(2000).ToListAsync();
        var total = await Db.SendLogs.CountAsync(s => s.CampaignId == id && s.TenantId == TenantId);

        ViewBag.Campaign = c;
        ViewBag.Logs = logs;
        ViewBag.TotalRecipients = total;
        ViewBag.Delivered = logs.Count(s => s.Ok);
        ViewBag.Failed = logs.Count(s => !s.Ok);
        ViewBag.Opened = logs.Count(s => s.OpenedAt != null);
        ViewBag.Clicked = logs.Count(s => s.ClickedAt != null);

        // Revenue & conversions attributed to this campaign (store posts purchases via the API with campaignId).
        var purchases = await Db.Purchases.Where(p => p.CampaignId == id && p.TenantId == TenantId).ToListAsync();
        // Opens by country (from CF-IPCountry at open time; populated in prod behind Cloudflare).
        ViewBag.Countries = logs.Where(s => !string.IsNullOrEmpty(s.OpenCountry))
            .GroupBy(s => s.OpenCountry!)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(x => x.Value).Take(15).ToList();

        // Opens by device bucket (mobile / desktop / proxy).
        ViewBag.Devices = logs.Where(s => !string.IsNullOrEmpty(s.OpenDevice))
            .GroupBy(s => s.OpenDevice!)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(x => x.Value).ToList();

        // Link-click breakdown: which links recipients clicked (first click each), most-clicked first.
        ViewBag.LinkClicks = logs.Where(s => !string.IsNullOrEmpty(s.ClickedUrl))
            .GroupBy(s => s.ClickedUrl!)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(x => x.Value).Take(25).ToList();

        ViewBag.Conversions = purchases.Count;
        // KeyValuePair (not an anonymous type) so the view's `dynamic` ViewBag can read it cross-assembly.
        ViewBag.Revenue = purchases.GroupBy(p => p.Currency)
            .Select(g => new KeyValuePair<string, long>(g.Key, g.Sum(x => x.AmountMinor)))
            .OrderByDescending(x => x.Value).ToList();

        return View();
    }

    /// <summary>Download the per-recipient report for a campaign as CSV.</summary>
    public async Task<IActionResult> ReportCsv(int id)
    {
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        var logs = await Db.SendLogs.Where(s => s.CampaignId == id && s.TenantId == TenantId)
            .OrderByDescending(s => s.SentAt).ToListAsync();
        string Csv(string s) => s.IndexOfAny(new[] { '"', ',', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        var sb = new System.Text.StringBuilder();
        sb.Append("email,delivery,opened,clicked,clicked_url,variant,sent_at\r\n");
        foreach (var s in logs)
        {
            var row = new[]
            {
                s.ToEmail,
                s.Ok ? "delivered" : "failed",
                s.OpenedAt?.ToString("o") ?? "",
                s.ClickedAt?.ToString("o") ?? "",
                s.ClickedUrl ?? "",
                s.Variant ?? "",
                s.SentAt.ToString("o")
            };
            sb.Append(string.Join(",", row.Select(Csv))).Append("\r\n");
        }
        var safe = new string(c.Name.Where(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-').ToArray()).Trim().Replace(' ', '-');
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"report-{(safe.Length == 0 ? "campaign" : safe)}.csv");
    }

    // Step 1 of creating a campaign: a simple details form (name, subject, audience, sender).
    // Collecting these up front — instead of dropping the user into a blank design canvas —
    // keeps the list free of "Untitled" drafts and makes the recipient a first-class choice.
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        await FillTargets();
        // Prefill the sender from the most recent campaign (a workspace usually sends as itself).
        var last = await Db.Campaigns.Where(c => c.TenantId == TenantId && c.FromEmail != "")
            .OrderByDescending(c => c.CreatedAt).FirstOrDefaultAsync();
        var vm = new Campaign
        {
            FromName = string.IsNullOrWhiteSpace(last?.FromName) ? TenantName : last!.FromName,
            FromEmail = last?.FromEmail ?? "",
        };
        return View("Create", vm);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status == CampaignStatus.Sent) { TempData["Err"] = "A sent campaign can't be edited."; return RedirectToAction(nameof(Index)); }
        ViewData["Title"] = "Edit campaign";
        await FillTargets();
        return View("Editor", c);
    }

    // Campaign send settings (target / from / A-B). The drag-drop editor is
    // design-only, so these live on their own page, reachable from the editor.
    [HttpGet]
    public async Task<IActionResult> Settings(int id)
    {
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        ViewData["Title"] = "Campaign settings";
        await FillTargets();
        return View("Settings", c);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSettings(Campaign vm)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == vm.Id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status == CampaignStatus.Sent) { TempData["Err"] = "A sent campaign can't be edited."; return RedirectToAction(nameof(Index)); }
        c.FromName = string.IsNullOrWhiteSpace(vm.FromName) ? TenantName : vm.FromName.Trim();
        c.FromEmail = vm.FromEmail?.Trim() ?? "";
        ApplyTarget(c, Request.Form["target"]);
        ApplyAb(c, vm);
        c.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Campaign settings saved.";
        return RedirectToAction(nameof(Edit), new { id = c.Id });
    }

    private async Task FillTargets()
    {
        ViewBag.Lists = await Db.ContactLists.Where(l => l.TenantId == TenantId).OrderBy(l => l.Name).ToListAsync();
        ViewBag.Segments = await Db.Segments.Where(s => s.TenantId == TenantId).OrderBy(s => s.Name).ToListAsync();
        ViewBag.SavedTemplates = await Db.ContentTemplates.Where(t => t.TenantId == TenantId).OrderByDescending(t => t.CreatedAt)
            .Select(t => new { t.Id, t.Name, t.DesignJson }).ToListAsync();

        // Merge tags for the editor's insert dropdown: built-ins + the tenant's custom fields.
        var fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).OrderBy(f => f.Key).ToListAsync();
        var tags = new List<object>
        {
            new { token = "{{name}}", label = "Name" },
            new { token = "{{email}}", label = "Email" },
        };
        foreach (var f in fields)
            tags.Add(new { token = "{{" + f.Key + "}}", label = string.IsNullOrWhiteSpace(f.Label) ? f.Key : f.Label });
        ViewBag.MergeTags = tags;
    }

    /// <summary>Copies the A/B test settings from the submitted form onto the campaign.</summary>
    private static void ApplyAb(Campaign c, Campaign vm)
    {
        c.IsAbTest = vm.IsAbTest && !string.IsNullOrWhiteSpace(vm.AbSubjectB);
        c.AbSubjectB = vm.AbSubjectB?.Trim() ?? "";
        c.AbTestPercent = Math.Clamp(vm.AbTestPercent == 0 ? 20 : vm.AbTestPercent, 5, 50);
        c.AbWinnerMetric = vm.AbWinnerMetric == "clicks" ? "clicks" : "opens";
        c.AbTestHours = Math.Clamp(vm.AbTestHours == 0 ? 4 : vm.AbTestHours, 1, 72);
    }

    /// <summary>Parses the combined "Send to" control ("", "list:ID", "seg:ID") onto the campaign.</summary>
    private void ApplyTarget(Campaign c, string? target)
    {
        c.ListId = null; c.SegmentId = null;
        if (string.IsNullOrWhiteSpace(target)) return;
        if (target.StartsWith("seg:") && int.TryParse(target.AsSpan(4), out var sid)) c.SegmentId = sid;
        else if (target.StartsWith("list:") && int.TryParse(target.AsSpan(5), out var lid)) c.ListId = lid;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Campaign vm)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(vm.Name) || string.IsNullOrWhiteSpace(vm.Subject))
        {
            TempData["Err"] = "A campaign name and subject line are required.";
            await FillTargets();
            return View("Create", vm);
        }
        var c = new Campaign
        {
            TenantId = TenantId, Name = vm.Name.Trim(), Subject = vm.Subject.Trim(),
            Preheader = vm.Preheader?.Trim() ?? "",
            FromName = string.IsNullOrWhiteSpace(vm.FromName) ? TenantName : vm.FromName.Trim(),
            FromEmail = vm.FromEmail?.Trim() ?? "", BodyHtml = vm.BodyHtml ?? "", DesignJson = vm.DesignJson ?? "",
            SendTimeOptimize = vm.SendTimeOptimize
        };
        ApplyTarget(c, Request.Form["target"]);
        ApplyAb(c, vm);
        Db.Campaigns.Add(c);
        await Db.SaveChangesAsync();
        // Straight into the design editor — the details are already set, so there's no blank "Untitled" draft.
        TempData["Ok"] = "Campaign created — now design your email, then send or schedule it.";
        return RedirectToAction(nameof(Edit), new { id = c.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Campaign vm)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == vm.Id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status == CampaignStatus.Sent) { TempData["Err"] = "A sent campaign can't be edited."; return RedirectToAction(nameof(Index)); }
        if (string.IsNullOrWhiteSpace(vm.Name) || string.IsNullOrWhiteSpace(vm.Subject))
        {
            TempData["Err"] = "A campaign name and subject line are required.";
            await FillTargets();
            return View("Editor", vm);
        }
        c.Name = vm.Name.Trim(); c.Subject = vm.Subject.Trim();
        c.Preheader = vm.Preheader?.Trim() ?? "";
        c.FromName = string.IsNullOrWhiteSpace(vm.FromName) ? TenantName : vm.FromName.Trim();
        c.FromEmail = vm.FromEmail?.Trim() ?? ""; c.BodyHtml = vm.BodyHtml ?? ""; c.DesignJson = vm.DesignJson ?? "";
        c.SendTimeOptimize = vm.SendTimeOptimize;
        ApplyTarget(c, Request.Form["target"]);
        ApplyAb(c, vm);
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Campaign updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id)
    {
        if (Require(Perm.CanSend(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status == CampaignStatus.Sent) { TempData["Err"] = "Already sent."; return RedirectToAction(nameof(Index)); }
        var (qSent, qLimit, qRemaining) = await _quota.MonthAsync(TenantId);
        if (qRemaining <= 0)
        {
            TempData["Err"] = $"You've reached your monthly send limit ({qLimit:N0}). Upgrade your plan to send more.";
            return RedirectToAction(nameof(Index));
        }
        if (c.IsAbTest && !string.IsNullOrWhiteSpace(c.AbSubjectB))
        {
            await _sender.SendAbTestAsync(id);
            TempData["Ok"] = $"A/B test started — the winning subject sends to the rest after {c.AbTestHours}h (or pick a winner early).";
        }
        else if (c.SendTimeOptimize)
        {
            var queued = await _sender.QueueOptimizedAsync(id);
            TempData["Ok"] = $"Send-time optimization on — {queued:N0} emails queued to each subscriber's best hour. They'll go out automatically over the next 24 hours.";
        }
        else
        {
            var (sent, failed) = await _sender.SendAsync(id);
            TempData["Ok"] = $"Campaign sent — {sent} delivered, {failed} failed.";
        }
        await AuditAsync("campaign.sent", $"Sent campaign “{c.Name}”");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>AI subject-line suggestions using the workspace's own connected key.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SuggestSubjects(string? bodyHtml)
    {
        if (!Perm.CanEdit(Role)) return Json(new { ok = false, error = "You don't have permission." });
        var (ok, subjects, error) = await _ai.SuggestAsync(TenantId, bodyHtml);
        return Json(new { ok, subjects, error });
    }

    /// <summary>Pre-send spam-score check — a local heuristic over the subject + body, no external provider.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult SpamCheck(string? subject, string? bodyHtml)
    {
        var r = MailFlows.Services.SpamCheck.Analyze(subject, bodyHtml);
        return Json(new { score = r.Score, rating = r.Rating, issues = r.Issues.Select(i => new { i.Severity, i.Message }) });
    }

    /// <summary>AI: write a full email (subject + editor design) from a short brief, using the workspace's own key.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AiWrite(string? brief, string? tone)
    {
        if (!Perm.CanEdit(Role)) return Json(new { ok = false, error = "You don't have permission." });
        var (ok, subject, designJson, error) = await _ai.WriteEmailAsync(TenantId, brief ?? "", tone);
        return Json(new { ok, subject, design = designJson, error });
    }

    /// <summary>Send the current email to one address as a preview (no tracking, no SendLog, not counted).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TestSend(string to, string? subject, string? bodyHtml, string? fromName, string? fromEmail)
    {
        if (!Perm.CanSend(Role)) return Json(new { ok = false, error = "You don't have permission to send." });
        to = (to ?? "").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(to, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            return Json(new { ok = false, error = "Enter a valid email address." });
        var sample = new Contact { TenantId = TenantId, Email = to, Name = null };
        var html = Personalization.Apply(bodyHtml ?? "", sample);
        html = "<div style=\"background:#fff7ed;color:#9a3412;font:12px/1.5 Arial,sans-serif;padding:8px 12px;text-align:center\">This is a test — merge tags show sample values and links aren't tracked.</div>" + html;
        var subj = "[Test] " + (string.IsNullOrWhiteSpace(subject) ? "(no subject)" : subject.Trim());
        var (ok, err) = await _email.SendAsync(to, subj, html, fromEmail, string.IsNullOrWhiteSpace(fromName) ? TenantName : fromName);
        return Json(new { ok, error = err });
    }

    /// <summary>Re-engage: re-send a sent campaign to people who were delivered but never opened it.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendNonOpeners(int id, string? newSubject)
    {
        if (Require(Perm.CanSend(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status != CampaignStatus.Sent) { TempData["Err"] = "You can only re-send a campaign that's already been sent."; return RedirectToAction(nameof(Details), new { id }); }
        var (qSent, qLimit, qRemaining) = await _quota.MonthAsync(TenantId);
        if (qRemaining <= 0) { TempData["Err"] = $"You've reached your monthly send limit ({qLimit:N0})."; return RedirectToAction(nameof(Details), new { id }); }

        var (sent, failed, candidates) = await _sender.ResendToNonOpenersAsync(id, newSubject);
        TempData[sent > 0 ? "Ok" : "Err"] = candidates == 0
            ? "Everyone who was delivered has already opened this — no one to re-engage."
            : sent > 0 ? $"Re-sent to {sent} non-opener(s)." : "No eligible non-openers to re-send to (all unsubscribed or suppressed).";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FinishAb(int id)
    {
        if (Require(Perm.CanSend(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status != CampaignStatus.Testing) { TempData["Err"] = "This campaign isn't running an A/B test."; return RedirectToAction(nameof(Index)); }
        await _sender.FinalizeAbAsync(id);
        var win = (await Db.Campaigns.FindAsync(id))?.AbWinner;
        TempData["Ok"] = $"Winner picked (variant {win}) and sent to the rest of your audience.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Schedule(int id, string whenUtc, string? recur)
    {
        if (Require(Perm.CanSend(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status == CampaignStatus.Sent || c.Status == CampaignStatus.Sending) { TempData["Err"] = "This campaign has already gone out."; return RedirectToAction(nameof(Index)); }
        if (!DateTime.TryParse(whenUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var when))
        { TempData["Err"] = "Pick a valid date and time."; return RedirectToAction(nameof(Index)); }
        if (when <= DateTime.UtcNow.AddMinutes(-1)) { TempData["Err"] = "Pick a time in the future."; return RedirectToAction(nameof(Index)); }
        c.ScheduledAt = DateTime.SpecifyKind(when, DateTimeKind.Utc);
        c.RecurInterval = recur is "daily" or "weekly" or "monthly" ? recur : "";
        c.Status = CampaignStatus.Scheduled;
        await Db.SaveChangesAsync();
        TempData["Ok"] = string.IsNullOrEmpty(c.RecurInterval) ? "Campaign scheduled." : $"Campaign scheduled to repeat {c.RecurInterval}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Unschedule(int id)
    {
        if (Require(Perm.CanSend(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c == null) return NotFound();
        if (c.Status == CampaignStatus.Scheduled) { c.Status = CampaignStatus.Draft; c.ScheduledAt = null; c.RecurInterval = ""; await Db.SaveChangesAsync(); TempData["Ok"] = "Schedule cancelled — back to draft."; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var c = await Db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (c != null) { var nm = c.Name; Db.Campaigns.Remove(c); await Db.SaveChangesAsync(); await AuditAsync("campaign.deleted", $"Deleted campaign “{nm}”"); }
        return RedirectToAction(nameof(Index));
    }
}
