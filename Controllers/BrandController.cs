using MailFlows.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MailFlows.Controllers;

/// <summary>Serves a workspace's uploaded brand logo publicly, so it loads inside the emails recipients open
/// (email clients fetch images anonymously — this must not require a login).</summary>
[AllowAnonymous]
[Route("brand")]
public class BrandController : Controller
{
    private readonly AppDbContext _db;
    public BrandController(AppDbContext db) { _db = db; }

    [HttpGet("logo/{tenantId:int}")]
    public async Task<IActionResult> Logo(int tenantId)
    {
        var t = await _db.Tenants.FindAsync(tenantId);
        if (t?.BrandLogoBytes == null || t.BrandLogoBytes.Length == 0) return NotFound();
        Response.Headers["Cache-Control"] = "public, max-age=86400";
        return File(t.BrandLogoBytes, string.IsNullOrWhiteSpace(t.BrandLogoType) ? "image/png" : t.BrandLogoType);
    }
}
