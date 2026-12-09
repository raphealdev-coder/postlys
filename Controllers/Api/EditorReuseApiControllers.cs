using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MailFlows.Data;

namespace MailFlows.Controllers.Api;

// Brand kit — maps onto the tenant's existing brand columns.
[ApiController, Route("api/brand-kit"), Authorize]
public class BrandKitApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _af;
    public BrandKitApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af)
    { _db = db; _users = users; _af = af; }

    private async Task<Tenant?> TenantAsync()
        => (await _users.GetUserAsync(User))?.TenantId is int tid ? await _db.Tenants.FindAsync(tid) : null;

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var t = await TenantAsync();
        if (t is null) return Unauthorized();
        return Ok(new BrandKitDto(t.BrandLogoUrl, t.BrandPrimary, t.BrandSecondary, t.BrandHeadingFont,
            t.BrandBodyFont, t.BrandButtonBg, t.BrandButtonTextColor, t.BrandButtonRadius, t.BrandFooterText));
    }

    [HttpPut]
    public async Task<IActionResult> Put([FromBody] BrandKitDto d)
    {
        await _af.ValidateRequestAsync(HttpContext);
        var t = await TenantAsync();
        if (t is null) return Unauthorized();
        t.BrandLogoUrl = d.LogoUrl ?? ""; t.BrandPrimary = d.Primary ?? t.BrandPrimary;
        t.BrandSecondary = d.Secondary ?? t.BrandSecondary; t.BrandHeadingFont = d.HeadingFont ?? t.BrandHeadingFont;
        t.BrandBodyFont = d.BodyFont ?? t.BrandBodyFont; t.BrandButtonBg = d.ButtonBg ?? t.BrandButtonBg;
        t.BrandButtonTextColor = d.ButtonTextColor ?? t.BrandButtonTextColor;
        t.BrandButtonRadius = d.ButtonRadius; t.BrandFooterText = d.FooterText ?? "";
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
public record BrandKitDto(string? LogoUrl, string? Primary, string? Secondary, string? HeadingFont,
    string? BodyFont, string? ButtonBg, string? ButtonTextColor, int ButtonRadius, string? FooterText);

// Saved blocks.
[ApiController, Route("api/saved-blocks"), Authorize]
public class SavedBlocksApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _af;
    public SavedBlocksApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af)
    { _db = db; _users = users; _af = af; }
    private async Task<int?> TidAsync() => (await _users.GetUserAsync(User))?.TenantId;

    [HttpGet]
    public async Task<IActionResult> List()
    {
        if (await TidAsync() is not int tid) return Unauthorized();
        return Ok(await _db.SavedBlocks.Where(x => x.TenantId == tid).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.Name, x.Kind, x.Json }).ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateSavedBlockDto d)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        if (System.Text.Encoding.UTF8.GetByteCount(d.Json ?? "") > 1_000_000) return BadRequest("Too large.");
        var b = new SavedBlock { TenantId = tid, Name = d.Name?.Trim() ?? "Saved block",
            Kind = d.Kind == "section" ? "section" : "block", Json = d.Json ?? "" };
        _db.SavedBlocks.Add(b); await _db.SaveChangesAsync();
        return Ok(new { b.Id, b.Name, b.Kind, b.Json });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Rename(int id, [FromBody] NameDto d)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        var b = await _db.SavedBlocks.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (b is null) return NotFound();
        b.Name = d.Name?.Trim() ?? b.Name; await _db.SaveChangesAsync(); return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        var b = await _db.SavedBlocks.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (b is null) return NotFound();
        _db.SavedBlocks.Remove(b); await _db.SaveChangesAsync(); return NoContent();
    }
}
public record CreateSavedBlockDto(string? Name, string? Kind, string? Json);
public record NameDto(string? Name);

// Templates — the tenant-saved ones, on the existing ContentTemplate entity.
[ApiController, Route("api/templates"), Authorize]
public class TemplatesApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _af;
    public TemplatesApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af)
    { _db = db; _users = users; _af = af; }
    private async Task<int?> TidAsync() => (await _users.GetUserAsync(User))?.TenantId;

    [HttpGet]
    public async Task<IActionResult> List()
    {
        if (await TidAsync() is not int tid) return Unauthorized();
        return Ok(await _db.ContentTemplates.Where(x => x.TenantId == tid).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { id = x.Id, name = x.Name, category = x.Category, designJson = x.DesignJson, html = x.BodyHtml })
            .ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateTemplateDto d)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        if (System.Text.Encoding.UTF8.GetByteCount(d.DesignJson ?? "") > 1_000_000) return BadRequest("Too large.");
        try { using var _ = System.Text.Json.JsonDocument.Parse(d.DesignJson ?? ""); }
        catch { return BadRequest("Malformed design JSON."); }
        var t = new ContentTemplate { TenantId = tid, Name = d.Name?.Trim() ?? "Template",
            Category = d.Category ?? "", DesignJson = d.DesignJson ?? "", BodyHtml = EmailHtmlSanitizer.Clean(d.Html) };
        _db.ContentTemplates.Add(t); await _db.SaveChangesAsync();
        return Ok(new { id = t.Id, name = t.Name, category = t.Category, designJson = t.DesignJson, html = t.BodyHtml });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        var t = await _db.ContentTemplates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (t is null) return NotFound();
        _db.ContentTemplates.Remove(t); await _db.SaveChangesAsync(); return NoContent();
    }
}
public record CreateTemplateDto(string? Name, string? Category, string? DesignJson, string? Html);
