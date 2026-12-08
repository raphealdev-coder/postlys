using MailFlows.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Public ingest for the onsite web-tracking pixel (wwwroot/js/pl.js). No auth — it's called from the
/// merchant's own website by a browser, identified only by the workspace's PUBLIC PixelKey (never the secret
/// pl_live_ API key). Events arrive as a fire-and-forget GET beacon (no CORS/preflight needed), and the response
/// is a 1×1 gif so the pixel can use a plain <c>new Image().src</c>. Records a SiteEvent per hit; once the site
/// calls <c>postlys.identify(email)</c> the visitor is tied to a contact. Foundation for abandoned-browse.</summary>
[Route("px")]
public class PixelController : Controller
{
    private readonly AppDbContext _db;
    public PixelController(AppDbContext db) { _db = db; }

    // 1×1 transparent GIF
    private static readonly byte[] Gif =
    {
        0x47,0x49,0x46,0x38,0x39,0x61,0x01,0x00,0x01,0x00,0x80,0x00,0x00,0x00,0x00,0x00,
        0xff,0xff,0xff,0x21,0xf9,0x04,0x01,0x00,0x00,0x00,0x00,0x2c,0x00,0x00,0x00,0x00,
        0x01,0x00,0x01,0x00,0x00,0x02,0x02,0x44,0x01,0x00,0x3b
    };

    private static string Cut(string? s, int max) => string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..max]);

    /// <summary>The tracking beacon. <c>k</c>=PixelKey, <c>v</c>=visitor id, <c>t</c>=type (page|identify|…),
    /// <c>u</c>=url, <c>ti</c>=title, <c>e</c>=email (set by identify). Always returns a 1×1 gif, even on a miss,
    /// so a bad key never surfaces an error to the visitor.</summary>
    [HttpGet("e")]
    public async Task<IActionResult> Event(string? k, string? v, string? t, string? u, string? ti, string? e)
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, private";
        Response.Headers["Pragma"] = "no-cache";

        var key = (k ?? "").Trim();
        var visitor = Cut((v ?? "").Trim(), 64);
        if (key.Length is > 0 and <= 64 && visitor.Length > 0)
        {
            var tenantId = await _db.Tenants.Where(x => x.PixelKey == key).Select(x => (int?)x.Id).FirstOrDefaultAsync();
            if (tenantId is int tid)
            {
                var email = Cut((e ?? "").Trim().ToLowerInvariant(), 254);
                if (email.Length > 0 && !email.Contains('@')) email = "";
                var type = Cut((t ?? "page").Trim().ToLowerInvariant(), 32);
                if (type.Length == 0) type = "page";
                _db.SiteEvents.Add(new SiteEvent
                {
                    TenantId = tid,
                    VisitorId = visitor,
                    Email = email.Length > 0 ? email : null,
                    Type = type,
                    Url = Cut((u ?? "").Trim(), 500),
                    Title = Cut((ti ?? "").Trim(), 200),
                    OccurredAt = DateTime.UtcNow
                });
                try { await _db.SaveChangesAsync(); } catch { /* never fail the beacon */ }
            }
        }
        return File(Gif, "image/gif");
    }
}
