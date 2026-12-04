using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Create and switch between workspaces. A user can own/belong to several; switching changes the
/// active workspace (ApplicationUser.TenantId), which scopes everything else.</summary>
public class WorkspaceController : AppBaseController
{
    private readonly UserManager<ApplicationUser> _users;
    public WorkspaceController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { _users = users; }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) { TempData["Err"] = "Enter a name for the new workspace."; return RedirectToAction("Index", "Dashboard"); }
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var t = new Tenant { Name = name };   // Free plan defaults
        Db.Tenants.Add(t);
        await Db.SaveChangesAsync();
        Db.WorkspaceMemberships.Add(new WorkspaceMembership { UserId = user.Id, TenantId = t.Id, Role = WorkspaceRole.Owner });
        await Db.SaveChangesAsync();

        user.TenantId = t.Id; user.WorkspaceRole = WorkspaceRole.Owner;   // switch to the new one
        await _users.UpdateAsync(user);
        TempData["Ok"] = $"Workspace “{name}” created — you're now in it.";
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Switch(int tenantId)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        var m = await Db.WorkspaceMemberships.FirstOrDefaultAsync(x => x.UserId == user.Id && x.TenantId == tenantId);
        if (m == null) { TempData["Err"] = "You don't have access to that workspace."; return RedirectToAction("Index", "Dashboard"); }
        user.TenantId = m.TenantId; user.WorkspaceRole = m.Role;
        await _users.UpdateAsync(user);
        return RedirectToAction("Index", "Dashboard");
    }
}
