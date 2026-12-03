using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

public class DashboardController : AppBaseController
{
    public DashboardController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Overview";
        ViewBag.Contacts = await Db.Contacts.CountAsync(c => c.TenantId == TenantId && c.Subscribed);
        ViewBag.Lists = await Db.ContactLists.CountAsync(l => l.TenantId == TenantId);
        ViewBag.Campaigns = await Db.Campaigns.CountAsync(c => c.TenantId == TenantId);
        ViewBag.Sent = await Db.SendLogs.CountAsync(s => s.TenantId == TenantId && s.Ok);
        ViewBag.Recent = await Db.Campaigns.Where(c => c.TenantId == TenantId)
            .OrderByDescending(c => c.CreatedAt).Take(5).ToListAsync();
        ViewBag.ApiKey = await Db.ApiKeys.Where(k => k.TenantId == TenantId && !k.Revoked)
            .Select(k => k.Key).FirstOrDefaultAsync();
        return View();
    }
}
