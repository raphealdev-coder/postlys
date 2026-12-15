using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Customer workspace: lifecycle automations / workflows — list, build, publish, enrol.</summary>
public class AutomationsController : AppBaseController
{
    private readonly IAutomationEnroller _enroller;
    public AutomationsController(AppDbContext db, UserManager<ApplicationUser> users, IAutomationEnroller enroller)
        : base(db, users) { _enroller = enroller; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Automations";
        ViewBag.Automations = await Db.Automations.Where(a => a.TenantId == TenantId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id, a.Name, a.TriggerType, a.Status, a.Enrolled, a.Sent, a.CreatedAt,
                Active = Db.AutomationEnrollments.Count(e => e.AutomationId == a.Id && e.Status == "active"),
                Delivered = Db.SendLogs.Count(s => s.AutomationId == a.Id && s.Ok),
                Opened = Db.SendLogs.Count(s => s.AutomationId == a.Id && s.OpenedAt != null),
                Clicked = Db.SendLogs.Count(s => s.AutomationId == a.Id && s.ClickedAt != null)
            })
            .ToListAsync();
        ViewBag.Lists = await Db.ContactLists.Where(l => l.TenantId == TenantId).OrderBy(l => l.Name)
            .Select(l => new { l.Id, l.Name }).ToListAsync();
        ViewBag.Segments = await Db.Segments.Where(s => s.TenantId == TenantId).OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name }).ToListAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? name, string? template)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var tpl = MailFlows.Models.AutomationTemplates.Find(template) ?? MailFlows.Models.AutomationTemplates.Find("welcome")!;
        var a = new Automation
        {
            TenantId = TenantId,
            Name = string.IsNullOrWhiteSpace(name) ? (tpl.Key == "blank" ? "Untitled automation" : tpl.Name) : name.Trim(),
            TriggerType = tpl.Trigger,
            StepsJson = tpl.StepsJson
        };
        Db.Automations.Add(a);
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Builder), new { id = a.Id });
    }

    public async Task<IActionResult> Builder(int id)
    {
        var a = await Db.Automations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (a == null) return NotFound();
        ViewData["Title"] = "Edit automation";
        ViewData["HideChrome"] = true;
        ViewBag.Automation = a;
        ViewBag.Lists = await Db.ContactLists.Where(l => l.TenantId == TenantId).Select(l => new { l.Id, l.Name }).ToListAsync();
        ViewBag.DateFields = await Db.ContactFields.Where(f => f.TenantId == TenantId && f.Type == "date").Select(f => new { f.Key, f.Label }).ToListAsync();
        ViewBag.Segments = await Db.Segments.Where(s => s.TenantId == TenantId).Select(s => new { s.Id, s.Name }).ToListAsync();
        ViewBag.CanEdit = Perm.CanEdit(Role);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string name, string triggerType, string stepsJson, string? dateField, int dateOffsetDays, int? segmentId)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var a = await Db.Automations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (a == null) return NotFound();
        a.Name = string.IsNullOrWhiteSpace(name) ? a.Name : name.Trim();
        a.TriggerType = triggerType is "manual" or "purchase" or "date" or "segment" or "cart.abandoned" or "browse.abandoned" or "email.clicked" ? triggerType : "contact.created";
        a.DateField = triggerType == "date" ? dateField : null;
        a.DateOffsetDays = triggerType == "date" ? Math.Clamp(dateOffsetDays, 0, 365) : 0;
        a.SegmentId = triggerType == "segment" ? segmentId : null;
        a.StepsJson = string.IsNullOrWhiteSpace(stepsJson) ? "[]" : stepsJson;
        await Db.SaveChangesAsync();
        return Json(new { ok = true });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var a = await Db.Automations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (a == null) return NotFound();
        a.Status = AutomationStatus.Active;
        await Db.SaveChangesAsync();
        TempData["Ok"] = $"“{a.Name}” is live — new contacts will enter it.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Pause(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var a = await Db.Automations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (a != null) { a.Status = AutomationStatus.Draft; await Db.SaveChangesAsync(); TempData["Ok"] = "Automation paused."; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var a = await Db.Automations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (a != null)
        {
            Db.AutomationEnrollments.RemoveRange(Db.AutomationEnrollments.Where(e => e.AutomationId == id));
            Db.Automations.Remove(a);
            await Db.SaveChangesAsync();
            TempData["Ok"] = "Automation deleted.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll(int id, string? target)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var a = await Db.Automations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (a == null) return NotFound();
        if (a.Status != AutomationStatus.Active) { TempData["Err"] = "Publish the automation before enrolling contacts."; return RedirectToAction(nameof(Index)); }

        int added;
        if (!string.IsNullOrEmpty(target) && target.StartsWith("seg:") && int.TryParse(target.AsSpan(4), out var sid))
            added = await _enroller.EnrollSegmentAsync(id, sid);
        else
        {
            int? listId = !string.IsNullOrEmpty(target) && target.StartsWith("list:") && int.TryParse(target.AsSpan(5), out var lid) ? lid : null;
            added = await _enroller.EnrollListAsync(id, listId);
        }
        TempData["Ok"] = added > 0 ? $"Enrolled {added} contact(s) into “{a.Name}”." : "No new contacts to enrol.";
        return RedirectToAction(nameof(Index));
    }
}
