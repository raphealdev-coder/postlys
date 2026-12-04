using System.Security.Cryptography;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Team management — OWNER ONLY. The signup account controls who's in the workspace.</summary>
public class TeamController : AppBaseController
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IEmailSender _email;

    public TeamController(AppDbContext db, UserManager<ApplicationUser> users, IEmailSender email)
        : base(db, users) { _users = users; _email = email; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Team";
        var members = await Db.Users.Where(u => u.TenantId == TenantId)
            .OrderBy(u => u.WorkspaceRole).ThenBy(u => u.Email)
            .Select(u => new { u.Id, u.Email, u.FullName, u.WorkspaceRole }).ToListAsync();
        var invites = await Db.TeamInvites.Where(i => i.TenantId == TenantId && !i.Accepted)
            .OrderByDescending(i => i.CreatedAt).ToListAsync();

        var seats = PlanLimits.TeamSeats(TenantPlan);
        var used = members.Count(m => m.WorkspaceRole != WorkspaceRole.Owner) + invites.Count;

        ViewBag.IsOwner = IsOwner;
        ViewBag.Members = members;
        ViewBag.Invites = invites;
        ViewBag.Plan = TenantPlan;
        ViewBag.Seats = seats;
        ViewBag.Used = used;
        ViewBag.CurrentUserId = CurrentUserId;
        ViewBag.Audit = await Db.AuditEntries.Where(a => a.TenantId == TenantId)
            .OrderByDescending(a => a.CreatedAt).Take(50).ToListAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(string email, WorkspaceRole role)
    {
        if (Require(IsOwner) is { } deny) return deny;

        email = (email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        { TempData["Err"] = "Enter a valid email address."; return RedirectToAction(nameof(Index)); }
        if (role == WorkspaceRole.Owner) role = WorkspaceRole.Viewer;   // can't mint another owner

        // Plan gate
        var seats = PlanLimits.TeamSeats(TenantPlan);
        if (seats == 0)
        { TempData["Err"] = $"Your {TenantPlan} plan doesn't include team members. Upgrade to invite teammates."; return RedirectToAction(nameof(Index)); }

        var memberCount = await Db.Users.CountAsync(u => u.TenantId == TenantId && u.WorkspaceRole != WorkspaceRole.Owner);
        var pending = await Db.TeamInvites.CountAsync(i => i.TenantId == TenantId && !i.Accepted);
        if (memberCount + pending >= seats)
        { TempData["Err"] = $"You've used all {seats} team seat(s) on the {TenantPlan} plan. Upgrade for more."; return RedirectToAction(nameof(Index)); }

        if (await _users.FindByEmailAsync(email) != null)
        { TempData["Err"] = "That email already has an account."; return RedirectToAction(nameof(Index)); }
        if (await Db.TeamInvites.AnyAsync(i => i.TenantId == TenantId && i.Email == email && !i.Accepted))
        { TempData["Err"] = "That email is already invited."; return RedirectToAction(nameof(Index)); }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)).ToLowerInvariant();
        Db.TeamInvites.Add(new TeamInvite
        {
            TenantId = TenantId, Email = email, Role = role, Token = token,
            InvitedByEmail = User.Identity?.Name ?? "",
        });
        await Db.SaveChangesAsync();

        var link = $"{Request.Scheme}://{Request.Host}/account/acceptinvite?token={token}";
        var (ok, _) = await _email.SendAsync(email, $"You're invited to {TenantName} on Postlys",
            $"<div style='font-family:sans-serif'><h2>Join {System.Net.WebUtility.HtmlEncode(TenantName)}</h2>" +
            $"<p>You've been invited as <b>{role}</b>. Click to set your password and get started:</p>" +
            $"<p><a href='{link}'>Accept your invite →</a></p></div>");

        await AuditAsync("team.invited", $"Invited {email} as {role}");
        TempData["Ok"] = ok
            ? $"Invite sent to {email}. Share this link too if needed: {link}"
            : $"Invite created. Send this link to {email}: {link}";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string id, WorkspaceRole role)
    {
        if (Require(IsOwner) is { } deny) return deny;
        var u = await Db.Users.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (u == null || u.WorkspaceRole == WorkspaceRole.Owner || role == WorkspaceRole.Owner)
        { TempData["Err"] = "That role change isn't allowed."; return RedirectToAction(nameof(Index)); }
        u.WorkspaceRole = role;
        await Db.SaveChangesAsync();
        TempData["Ok"] = $"{u.Email} is now {role}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string id)
    {
        if (Require(IsOwner) is { } deny) return deny;
        var u = await Db.Users.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (u == null || u.WorkspaceRole == WorkspaceRole.Owner)
        { TempData["Err"] = "You can't remove the owner."; return RedirectToAction(nameof(Index)); }
        await _users.DeleteAsync(u);
        TempData["Ok"] = $"Removed {u.Email} from the team.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(int id)
    {
        if (Require(IsOwner) is { } deny) return deny;
        var inv = await Db.TeamInvites.FirstOrDefaultAsync(i => i.Id == id && i.TenantId == TenantId);
        if (inv != null) { Db.TeamInvites.Remove(inv); await Db.SaveChangesAsync(); TempData["Ok"] = "Invite revoked."; }
        return RedirectToAction(nameof(Index));
    }
}
