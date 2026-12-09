using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MailFlows.Data;

namespace MailFlows.Controllers.Api;

// Version history for a campaign's design.
[ApiController, Route("api/emails/{id:int}/versions"), Authorize]
public class EmailVersionsApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _af;
    public EmailVersionsApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af)
    { _db = db; _users = users; _af = af; }

    private async Task<(int tid, ApplicationUser user)?> CtxAsync()
    { var u = await _users.GetUserAsync(User); return u?.TenantId is int t ? (t, u) : null; }

    [HttpGet]
    public async Task<IActionResult> List(int id)
    {
        var ctx = await CtxAsync();
        if (ctx is null) return Unauthorized();
        var tid = ctx.Value.tid;
        return Ok(await _db.EmailVersions.Where(v => v.CampaignId == id && v.TenantId == tid)
            .OrderByDescending(v => v.CreatedAt)
            .Select(v => new { id = v.Id, createdAt = v.CreatedAt, authorName = v.AuthorName, kind = v.Kind })
            .ToListAsync());
    }

    [HttpGet("{vid:int}")]
    public async Task<IActionResult> Get(int id, int vid)
    {
        var ctx = await CtxAsync();
        if (ctx is null) return Unauthorized();
        var tid = ctx.Value.tid;
        var v = await _db.EmailVersions.FirstOrDefaultAsync(x => x.Id == vid && x.CampaignId == id && x.TenantId == tid);
        return v is null ? NotFound() : Ok(new { designJson = v.DesignJson, html = v.Html });
    }

    [HttpPost("{vid:int}/restore")]
    public async Task<IActionResult> Restore(int id, int vid)
    {
        await _af.ValidateRequestAsync(HttpContext);
        var ctx = await CtxAsync();
        if (ctx is null) return Unauthorized();
        var (tid, user) = ctx.Value;
        var v = await _db.EmailVersions.FirstOrDefaultAsync(x => x.Id == vid && x.CampaignId == id && x.TenantId == tid);
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (v is null || c is null) return NotFound();
        c.DesignJson = v.DesignJson; c.BodyHtml = v.Html; c.Version += 1; c.UpdatedAt = DateTime.UtcNow;
        c.UpdatedByName = user.FullName; c.UpdatedByUserId = user.Id;
        _db.EmailVersions.Add(new EmailVersion { CampaignId = id, TenantId = tid, DesignJson = v.DesignJson,
            Html = v.Html, AuthorName = user.FullName, AuthorUserId = user.Id, Kind = "restore" });
        await _db.SaveChangesAsync();
        return Ok(new { version = c.Version, updatedAt = c.UpdatedAt, designJson = c.DesignJson });
    }
}

// Soft edit-lock.
[ApiController, Route("api/emails/{id:int}/lock"), Authorize]
public class EmailLockApiController : ControllerBase
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(90);
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _af;
    public EmailLockApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af)
    { _db = db; _users = users; _af = af; }

    [HttpPost]
    public async Task<IActionResult> Acquire(int id, [FromBody] ForceDto body)
    {
        await _af.ValidateRequestAsync(HttpContext);
        var user = await _users.GetUserAsync(User);
        if (user?.TenantId is not int tid) return Unauthorized();
        var now = DateTime.UtcNow;
        var lk = await _db.EmailLocks.FirstOrDefaultAsync(l => l.CampaignId == id && l.TenantId == tid);
        var heldByOther = lk is not null && lk.UserId != user.Id && lk.HeartbeatAt > now - Fresh;
        if (heldByOther && !body.Force) return Ok(new { heldBy = lk!.UserName, isYou = false });
        if (lk is null) { lk = new EmailLock { CampaignId = id, TenantId = tid }; _db.EmailLocks.Add(lk); }
        lk.UserId = user.Id; lk.UserName = string.IsNullOrWhiteSpace(user.FullName) ? "You" : user.FullName;
        lk.HeartbeatAt = now;
        await _db.SaveChangesAsync();
        return Ok(new { heldBy = (string?)null, isYou = true });
    }

    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat(int id)
    {
        var user = await _users.GetUserAsync(User);
        if (user?.TenantId is not int tid) return Unauthorized();
        var lk = await _db.EmailLocks.FirstOrDefaultAsync(l => l.CampaignId == id && l.TenantId == tid && l.UserId == user.Id);
        if (lk is not null) { lk.HeartbeatAt = DateTime.UtcNow; await _db.SaveChangesAsync(); }
        return Ok(new { heldBy = (string?)null, isYou = lk is not null });
    }

    [HttpDelete]
    public async Task<IActionResult> Release(int id)
    {
        var user = await _users.GetUserAsync(User);
        if (user?.TenantId is not int tid) return Unauthorized();
        var lk = await _db.EmailLocks.FirstOrDefaultAsync(l => l.CampaignId == id && l.TenantId == tid && l.UserId == user.Id);
        if (lk is not null) { _db.EmailLocks.Remove(lk); await _db.SaveChangesAsync(); }
        return NoContent();
    }
}
public record ForceDto(bool Force);
