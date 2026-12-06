using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Dynamic segments — saved filters over contacts, re-evaluated whenever used. Campaigns can target one.</summary>
public class SegmentsController : AppBaseController
{
    private readonly ISegmentService _seg;
    public SegmentsController(AppDbContext db, UserManager<ApplicationUser> users, ISegmentService seg) : base(db, users) { _seg = seg; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Segments";
        var segments = await Db.Segments.Where(s => s.TenantId == TenantId).OrderByDescending(s => s.CreatedAt).ToListAsync();
        var counts = new Dictionary<int, int>();
        foreach (var s in segments) counts[s.Id] = (await _seg.MatchAsync(TenantId, s)).Count;
        ViewBag.Counts = counts;
        ViewBag.Total = await Db.Contacts.CountAsync(c => c.TenantId == TenantId);
        ViewBag.Rfm = await _seg.RfmCountsAsync(TenantId);   // smart-segment counts
        return View(segments);
    }

    /// <summary>One-click create of a ready-made RFM "smart segment" (then it's a normal, targetable segment).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSmart(string key)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var label = MailFlows.Models.Rfm.Of(key);
        var smart = MailFlows.Models.Rfm.SmartSegments.FirstOrDefault(s => s.Key == key);
        if (label == null || smart.Key == null) { TempData["Err"] = "Unknown smart segment."; return RedirectToAction(nameof(Index)); }
        // Don't duplicate if one already exists for this label.
        var existing = await Db.Segments.FirstOrDefaultAsync(s => s.TenantId == TenantId && s.Name == smart.Name);
        if (existing != null) { TempData["Ok"] = $"\"{smart.Name}\" already exists."; return RedirectToAction(nameof(View), new { id = existing.Id }); }
        var rules = System.Text.Json.JsonSerializer.Serialize(new[] { new { field = "rfm", op = "equals", value = key } });
        var seg = new Segment { TenantId = TenantId, Name = smart.Name, Match = "all", RulesJson = rules };
        Db.Segments.Add(seg);
        await Db.SaveChangesAsync();
        TempData["Ok"] = $"Smart segment \"{smart.Name}\" created — target it in any campaign or automation.";
        return RedirectToAction(nameof(View), new { id = seg.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Create() { await FillBuilder(); ViewData["Title"] = "New segment"; return View("Builder", new Segment()); }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var s = await Db.Segments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (s == null) return NotFound();
        await FillBuilder(); ViewData["Title"] = "Edit segment";
        return View("Builder", s);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Segment vm)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(vm.Name)) { TempData["Err"] = "Give the segment a name."; await FillBuilder(); return View("Builder", vm); }
        var match = vm.Match == "any" ? "any" : "all";
        if (vm.Id > 0)
        {
            var s = await Db.Segments.FirstOrDefaultAsync(x => x.Id == vm.Id && x.TenantId == TenantId);
            if (s == null) return NotFound();
            s.Name = vm.Name.Trim(); s.Match = match; s.RulesJson = string.IsNullOrWhiteSpace(vm.RulesJson) ? "[]" : vm.RulesJson;
        }
        else
        {
            Db.Segments.Add(new Segment { TenantId = TenantId, Name = vm.Name.Trim(), Match = match, RulesJson = string.IsNullOrWhiteSpace(vm.RulesJson) ? "[]" : vm.RulesJson });
        }
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Segment saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var s = await Db.Segments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (s != null) { Db.Segments.Remove(s); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> View(int id)
    {
        var s = await Db.Segments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (s == null) return NotFound();
        ViewData["Title"] = s.Name;
        var matches = await _seg.MatchAsync(TenantId, s);
        ViewBag.Segment = s;
        ViewBag.Fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).ToListAsync();
        return View(matches.Take(500).ToList());
    }

    /// <summary>Live count for the builder (AJAX) — evaluates the rules without saving.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Count(string match, string rulesJson)
    {
        var matches = await _seg.MatchRulesAsync(TenantId, match ?? "all", rulesJson ?? "[]");
        return Json(new { count = matches.Count });
    }

    private async Task FillBuilder()
    {
        ViewBag.Lists = await Db.ContactLists.Where(l => l.TenantId == TenantId).OrderBy(l => l.Name).ToListAsync();
        ViewBag.Fields = await Db.ContactFields.Where(f => f.TenantId == TenantId).OrderBy(f => f.Label).ToListAsync();
    }
}
