using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>The workspace Inbox: two-way email conversations with contacts. Inbound messages arrive via
/// <see cref="InboundController"/>; staff reply from here (sent through the normal email sender).</summary>
public class InboxController : AppBaseController
{
    private readonly IEmailSender _email;
    public InboxController(AppDbContext db, UserManager<ApplicationUser> users, IEmailSender email)
        : base(db, users) { _email = email; }

    public async Task<IActionResult> Index(int? id)
    {
        ViewData["Title"] = "Inbox";
        var threads = await Db.InboxThreads.Where(t => t.TenantId == TenantId)
            .OrderByDescending(t => t.Unread).ThenByDescending(t => t.LastMessageAt).Take(200).ToListAsync();
        ViewBag.Threads = threads;
        ViewBag.UnreadCount = threads.Count(t => t.Unread);

        var open = id != null ? threads.FirstOrDefault(t => t.Id == id) : threads.FirstOrDefault();
        ViewBag.Open = open;
        if (open != null)
        {
            if (open.Unread) { open.Unread = false; await Db.SaveChangesAsync(); }
            ViewBag.Messages = await Db.InboxMessages.Where(m => m.ThreadId == open.Id)
                .OrderBy(m => m.CreatedAt).ToListAsync();
        }
        else ViewBag.Messages = new List<InboxMessage>();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(int id, string body)
    {
        if (Require(Perm.CanSend(Role)) is { } deny) return deny;
        var t = await Db.InboxThreads.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (t == null) return NotFound();
        body = (body ?? "").Trim();
        if (body.Length == 0) { TempData["Err"] = "Write a message first."; return RedirectToAction(nameof(Index), new { id }); }

        var html = $"<div style=\"font:15px/1.6 Arial,sans-serif;color:#1c1917\">{System.Net.WebUtility.HtmlEncode(body).Replace("\n", "<br>")}</div>";
        var subject = t.Subject.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? t.Subject : "Re: " + t.Subject;
        var (ok, err) = await _email.SendAsync(t.ContactEmail, subject, html,
            string.IsNullOrWhiteSpace(t.OurAddress) ? null : t.OurAddress, TenantName, null, TenantId);
        if (!ok) { TempData["Err"] = "Couldn't send: " + err; return RedirectToAction(nameof(Index), new { id }); }

        Db.InboxMessages.Add(new InboxMessage { TenantId = TenantId, ThreadId = t.Id, Direction = "out", BodyText = body });
        t.LastMessageAt = DateTime.UtcNow; t.Unread = false;
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Reply sent.";
        return RedirectToAction(nameof(Index), new { id });
    }
}
