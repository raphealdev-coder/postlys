using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MailFlows.Data;

namespace MailFlows.Controllers.Api;

/// <summary>Load/save endpoints for the drag-and-drop email editor. Backed by the
/// existing Campaign entity; tenant comes from the signed-in user, never the body.</summary>
[ApiController]
[Route("api/emails")]
[Authorize]
public class EmailsApiController : ControllerBase
{
    private const int MaxJsonBytes = 1_000_000; // 1 MB

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _antiforgery;

    public EmailsApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery antiforgery)
    {
        _db = db;
        _users = users;
        _antiforgery = antiforgery;
    }

    private async Task<ApplicationUser?> UserAsync() => await _users.GetUserAsync(User);

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var u = await UserAsync();
        if (u?.TenantId is not int tid) return Unauthorized();
        var items = await _db.Campaigns
            .Where(c => c.TenantId == tid && !c.Archived)
            .OrderByDescending(c => c.UpdatedAt)
            .Select(c => new EmailListItemDto(c.Id, c.Name, c.Subject, c.UpdatedAt))
            .ToListAsync();
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var u = await UserAsync();
        if (u?.TenantId is not int tid) return Unauthorized();
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        return c is null ? NotFound() : Ok(ToDto(c));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateEmailDto dto)
    {
        await _antiforgery.ValidateRequestAsync(HttpContext);
        var u = await UserAsync();
        if (u?.TenantId is not int tid) return Unauthorized();
        var now = DateTime.UtcNow;
        var c = new Campaign
        {
            TenantId = tid,
            Name = string.IsNullOrWhiteSpace(dto.Name) ? "Untitled email" : dto.Name!.Trim(),
            DesignJson = "",
            BodyHtml = "",
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1,
            UpdatedByName = u.FullName,
            UpdatedByUserId = u.Id,
        };
        _db.Campaigns.Add(c);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = c.Id }, ToDto(c));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveEmailDto dto)
    {
        await _antiforgery.ValidateRequestAsync(HttpContext);
        var u = await UserAsync();
        if (u?.TenantId is not int tid) return Unauthorized();

        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (c is null) return NotFound();

        // optimistic concurrency: another tab/client saved first
        if (dto.Version != c.Version)
            return Conflict(new { serverVersion = c.Version, message = "This email was changed elsewhere." });

        var json = dto.DesignJson ?? "";
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxJsonBytes)
            return BadRequest("Design is too large (max 1 MB).");
        try { using var _ = System.Text.Json.JsonDocument.Parse(json); }
        catch { return BadRequest("Design JSON is malformed."); }

        c.Name = (dto.Name ?? c.Name).Trim();
        c.Subject = dto.Subject ?? c.Subject;
        c.Preheader = dto.Preheader ?? c.Preheader;
        c.DesignJson = json;
        c.BodyHtml = EmailHtmlSanitizer.Clean(dto.Html);
        c.UpdatedAt = DateTime.UtcNow;
        c.Version += 1;
        c.UpdatedByName = u.FullName;
        c.UpdatedByUserId = u.Id;
        await _db.SaveChangesAsync();
        return Ok(new { version = c.Version, updatedAt = c.UpdatedAt });
    }

    private static EmailDto ToDto(Campaign c) =>
        new(c.Id, c.Name, c.Subject, c.Preheader, c.DesignJson, c.BodyHtml, c.Version,
            c.UpdatedAt, c.UpdatedByName);
}

public record EmailDto(int Id, string Name, string Subject, string Preheader, string DesignJson,
    string Html, int Version, DateTime UpdatedAt, string LastEditedBy);
public record EmailListItemDto(int Id, string Name, string Subject, DateTime UpdatedAt);
public record CreateEmailDto(string? Name);
public record SaveEmailDto(string? Name, string? Subject, string? Preheader, string? DesignJson,
    string? Html, int Version, string? Kind);
