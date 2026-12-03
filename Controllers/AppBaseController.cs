using MailFlows.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MailFlows.Controllers;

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
    protected bool IsOwner => Role == WorkspaceRole.Owner;

    protected AppBaseController(AppDbContext db, UserManager<ApplicationUser> users) { Db = db; _users = users; }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = await _users.GetUserAsync(User);
        if (user?.TenantId == null) { context.Result = RedirectToAction("Login", "Account"); return; }
        TenantId = user.TenantId.Value;
        Role = user.WorkspaceRole;
        CurrentUserId = user.Id;
        var tenant = await Db.Tenants.FindAsync(TenantId);
        TenantName = tenant?.Name ?? "";
        TenantPlan = tenant?.Plan ?? "Free";
        ViewData["TenantName"] = TenantName;
        ViewData["UserName"] = user.FullName;
        ViewData["Role"] = Role;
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
