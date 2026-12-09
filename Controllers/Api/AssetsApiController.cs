using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MailFlows.Data;

namespace MailFlows.Controllers.Api;

/// <summary>Media library. Images are already resized + re-encoded to WebP (and
/// EXIF-stripped) client-side; here we validate and store them in the DB, served
/// publicly at /assets/media/{id} so they load in recipients' inboxes.</summary>
[ApiController, Route("api/assets"), Authorize]
public class AssetsApiController : ControllerBase
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private static readonly HashSet<string> Allowed = new() { "image/webp", "image/jpeg", "image/png", "image/gif" };

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _af;
    public AssetsApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af)
    { _db = db; _users = users; _af = af; }
    private async Task<int?> TidAsync() => (await _users.GetUserAsync(User))?.TenantId;

    [HttpGet]
    public async Task<IActionResult> List()
    {
        if (await TidAsync() is not int tid) return Unauthorized();
        return Ok(await _db.MediaAssets.Where(a => a.TenantId == tid).OrderByDescending(a => a.CreatedAt)
            .Select(a => new { id = a.Id, name = a.Name, url = $"/assets/media/{a.Id}", folder = a.Folder, width = a.Width, height = a.Height })
            .ToListAsync());
    }

    [HttpPost, RequestSizeLimit(MaxBytes + 4096)]
    public async Task<IActionResult> Upload([FromForm] IFormFile? file, [FromForm] string? name, [FromForm] string? folder)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        if (file is null || file.Length == 0) return BadRequest("No file.");
        if (file.Length > MaxBytes) return BadRequest("File too large.");
        if (!Allowed.Contains(file.ContentType)) return BadRequest("Unsupported image type.");
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var a = new MediaAsset
        {
            TenantId = tid, Name = string.IsNullOrWhiteSpace(name) ? file.FileName : name!.Trim(),
            Folder = folder ?? "", ContentType = file.ContentType, Bytes = ms.ToArray(),
        };
        _db.MediaAssets.Add(a);
        await _db.SaveChangesAsync();
        return Ok(new { id = a.Id, name = a.Name, url = $"/assets/media/{a.Id}", folder = a.Folder, width = a.Width, height = a.Height });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Rename(int id, [FromBody] NameDto d)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        var a = await _db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (a is null) return NotFound();
        a.Name = d.Name?.Trim() ?? a.Name; await _db.SaveChangesAsync(); return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _af.ValidateRequestAsync(HttpContext);
        if (await TidAsync() is not int tid) return Unauthorized();
        var a = await _db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (a is null) return NotFound();
        _db.MediaAssets.Remove(a); await _db.SaveChangesAsync(); return NoContent();
    }
}

/// <summary>Public image serving for media-library assets (referenced in emails).</summary>
[ApiController]
public class MediaServeController : ControllerBase
{
    private readonly AppDbContext _db;
    public MediaServeController(AppDbContext db) { _db = db; }

    [AllowAnonymous]
    [HttpGet("/assets/media/{id:int}")]
    public async Task<IActionResult> Serve(int id)
    {
        var a = await _db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(a.Bytes, string.IsNullOrEmpty(a.ContentType) ? "image/webp" : a.ContentType);
    }
}
