using MailFlows.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>One workspace a user can switch to (for the sidebar switcher).</summary>
public class WorkspaceItem { public int Id { get; set; } public string Name { get; set; } = ""; public bool Active { get; set; } }

/// <summary>Base for the customer workspace. Resolves the signed-in user's TenantId and scopes all data to it.</summary>
[Authorize(Roles = "Customer")]
public abstract class AppBaseController : Controller
{
    protected readonly AppDbContext Db;
    private readonly UserManager<ApplicationUser> _users;
    protected int TenantId { get; private set; }
    protected string TenantName { get; private set; } = "";
    protected string TenantPlan { get; private set; } = "Free";
    protected WorkspaceRole Role { get; private set; } = WorkspaceRole.Owner;
    protected string CurrentUserId { get; private set; } = "";
    protected string CurrentUserEmail { get; private set; } = "";
    protected bool IsOwner => Role == WorkspaceRole.Owner;

    /// <summary>Records a notable action in this workspace's audit log (who did what).</summary>
    protected async Task AuditAsync(string action, string detail)
    {
        Db.AuditEntries.Add(new AuditEntry { TenantId = TenantId, UserEmail = CurrentUserEmail, Action = action, Detail = detail });
        await Db.SaveChangesAsync();
    }

    protected AppBaseController(AppDbContext db, UserManager<ApplicationUser> users) { Db = db; _users = users; }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = await _users.GetUserAsync(User);
        if (user?.TenantId == null) { context.Result = RedirectToAction("Login", "Account"); return; }
        TenantId = user.TenantId.Value;
        Role = user.WorkspaceRole;
        CurrentUserId = user.Id;
        CurrentUserEmail = user.Email ?? "";
        var tenant = await Db.Tenants.FindAsync(TenantId);
        TenantName = tenant?.Name ?? "";
        TenantPlan = tenant?.Plan ?? "Free";

        // Onboarding gate: a workspace that hasn't finished (or skipped) the post-signup wizard is sent into it
        // for any app route. The Onboarding controller itself is exempt (or it would loop).
        var ctrl = context.RouteData.Values["controller"]?.ToString() ?? "";
        if (tenant != null && tenant.OnboardingCompletedAt == null
            && !string.Equals(ctrl, "Onboarding", StringComparison.OrdinalIgnoreCase))
        {
            context.Result = RedirectToAction("Index", "Onboarding");
            return;
        }
        ViewData["TenantName"] = TenantName;
        ViewData["UserName"] = user.FullName;
        ViewData["Role"] = Role;
        ViewData["EmailConfirmed"] = user.EmailConfirmed;

        // Monthly send usage, shown in the top bar on every page (like the reference product's meter).
        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var usageLimit = tenant?.MonthlySendLimit is int ml and > 0 ? ml : 2000;
        var usageUsed = await Db.SendLogs.CountAsync(s => s.TenantId == TenantId && s.Ok && s.SentAt >= monthStart);
        ViewData["UsageUsed"] = usageUsed;
        ViewData["UsageLimit"] = usageLimit;

        // Ensure this user has a membership row for their active workspace (backfills existing accounts),
        // then load all their workspaces for the sidebar switcher.
        if (!await Db.WorkspaceMemberships.AnyAsync(m => m.UserId == user.Id && m.TenantId == TenantId))
        {
            Db.WorkspaceMemberships.Add(new WorkspaceMembership { UserId = user.Id, TenantId = TenantId, Role = Role });
            await Db.SaveChangesAsync();
        }
        var tids = await Db.WorkspaceMemberships.Where(m => m.UserId == user.Id).Select(m => m.TenantId).ToListAsync();
        ViewData["Workspaces"] = await Db.Tenants.Where(t => tids.Contains(t.Id))
            .OrderBy(t => t.Name)
            .Select(t => new WorkspaceItem { Id = t.Id, Name = t.Name, Active = t.Id == TenantId }).ToListAsync();

        await next();
    }

    /// <summary>Blocks an action unless the member's role allows it (redirects back with a message).</summary>
    protected IActionResult? Require(bool allowed)
    {
        if (allowed) return null;
        TempData["Err"] = "You don't have permission to do that.";
        return RedirectToAction("Index");
    }
}
