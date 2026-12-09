# Backend: `POST /api/emails/test` (Amazon SES)

The test-send modal POSTs `{ subject, preheader, html, toEmail }` to
`/api/emails/test`. Below is the ASP.NET Core minimal API that sends it through
Amazon SES v2, with rate limiting of **5 test sends per minute per user**.

> Kept as a reference file (not a compiled `.cs`) because the editor isn't mounted
> into the ASP.NET app yet, and the SDK compile-glob would otherwise pull this in
> before `AWSSDK.SimpleEmailV2` is referenced. Move it into the project when you
> wire the editor in.

## 1. Package

```bash
dotnet add package AWSSDK.SimpleEmailV2
```

Credentials resolve via the default AWS chain (IAM role in prod, or
`AWS_ACCESS_KEY_ID` / `AWS_SECRET_ACCESS_KEY` / `AWS_REGION` locally). Set the
sender in config: `Email:TestFrom` (a verified SES identity).

## 2. Program.cs — services

```csharp
using System.Threading.RateLimiting;
using Amazon;
using Amazon.SimpleEmailV2;

// SES client (region where your SES identity lives)
builder.Services.AddSingleton<IAmazonSimpleEmailServiceV2>(_ =>
    new AmazonSimpleEmailServiceV2Client(RegionEndpoint.EUNorth1));

// 5 test sends / minute, partitioned per authenticated user (fallback to IP)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("test-send", httpContext =>
    {
        var key = httpContext.User?.Identity?.Name
                  ?? httpContext.Connection.RemoteIpAddress?.ToString()
                  ?? "anon";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ =>
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
    });
});
```

## 3. Program.cs — middleware + endpoint

```csharp
app.UseRateLimiter();

app.MapPost("/api/emails/test", async (
        TestEmailRequest req,
        IAmazonSimpleEmailServiceV2 ses,
        IConfiguration cfg,
        CancellationToken ct) =>
{
    // --- validate ---
    if (string.IsNullOrWhiteSpace(req.ToEmail) ||
        !System.Net.Mail.MailAddress.TryCreate(req.ToEmail, out _))
        return Results.BadRequest("A valid recipient email is required.");
    if (string.IsNullOrWhiteSpace(req.Html))
        return Results.BadRequest("The email body is empty.");

    var from = cfg["Email:TestFrom"] ?? cfg["Email:From"]
               ?? throw new InvalidOperationException("Email:TestFrom not configured.");
    var subject = string.IsNullOrWhiteSpace(req.Subject) ? "Test email" : req.Subject!;

    // inject the preheader as a hidden span if one was supplied
    var html = req.Html!;
    if (!string.IsNullOrWhiteSpace(req.Preheader))
    {
        var hidden = $"<div style=\"display:none;max-height:0;overflow:hidden;opacity:0\">" +
                     System.Net.WebUtility.HtmlEncode(req.Preheader) + "</div>";
        var idx = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
        var insertAt = idx >= 0 ? html.IndexOf('>', idx) + 1 : 0;
        html = html.Insert(insertAt, hidden);
    }

    var send = new Amazon.SimpleEmailV2.Model.SendEmailRequest
    {
        FromEmailAddress = from,
        Destination = new() { ToAddresses = new() { req.ToEmail! } },
        Content = new()
        {
            Simple = new()
            {
                Subject = new() { Data = subject, Charset = "UTF-8" },
                Body = new() { Html = new() { Data = html, Charset = "UTF-8" } },
            },
        },
    };

    try
    {
        await ses.SendEmailAsync(send, ct);
        return Results.Ok(new { ok = true });
    }
    catch (Exception ex)
    {
        // 502: upstream (SES) failed — the modal surfaces this as an error state
        return Results.Problem($"Could not send the test: {ex.Message}", statusCode: 502);
    }
})
.RequireAuthorization()      // "per user" rate limit needs an authenticated user
.RequireRateLimiting("test-send");

// request shape matches the modal's POST body
record TestEmailRequest(string? Subject, string? Preheader, string? Html, string? ToEmail);
```

---

# Email CRUD API (`/api/emails`) — editor load/save

> **Adapted to Postlys, not the generic spec.** The requested `Email` entity
> already exists here as **`Campaign`** (`Id, TenantId, Name, Subject, Preheader,
> DesignJson, BodyHtml(=Html), CreatedAt`). So we extend `Campaign` with the two
> missing fields and reuse it — no duplicate entity, and the editor stays wired to
> the real send pipeline. Postlys uses `EnsureCreated()` + Program.cs column
> patches, **not EF migrations**, so "the migration" below is the schema patch in
> the shape every other Postlys column uses.

## 1. Entity additions (`Data/Domain.cs`, class `Campaign`)

```csharp
public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
public int Version { get; set; } = 1;   // optimistic-concurrency counter
```

## 2. "The migration" — schema patch (`Program.cs`, the EnsureCreated block)

In the **SQLite** branch (`db.Database.IsSqlite()`):

```csharp
try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"UpdatedAt\" TEXT NOT NULL DEFAULT '2024-01-01 00:00:00';"); } catch { /* exists */ }
try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"Version\" INTEGER NOT NULL DEFAULT 1;"); } catch { /* exists */ }
```

In the **Npgsql** branch (`db.Database.IsNpgsql()`):

```csharp
db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamptz NOT NULL DEFAULT now();");
db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"Version\" integer NOT NULL DEFAULT 1;");
```

> `DesignJson` is already stored as text. If you want it as real `jsonb` in
> Postgres, add `[Column(TypeName="jsonb")]` to the property and
> `ALTER TABLE "Campaigns" ALTER COLUMN "DesignJson" TYPE jsonb USING "DesignJson"::jsonb;`
> (guarded). Text works fine for load/save; jsonb only matters if you query inside it.

## 3. DTOs

```csharp
public record EmailDto(int Id, string Name, string Subject, string Preheader,
                       string DesignJson, string Html, int Version, DateTime UpdatedAt);
public record EmailListItemDto(int Id, string Name, string Subject, DateTime UpdatedAt);
public record CreateEmailDto(string? Name);
public record SaveEmailDto(string? Name, string? Subject, string? Preheader,
                           string? DesignJson, string? Html, int Version);
```

ASP.NET's web JSON defaults are camelCase, so these serialize as `designJson`,
`html`, `version`, `updatedAt` — exactly what the frontend client expects.

## 4. HTML sanitizer — allowlist (stored AND rendered HTML)

Use a real parser-based allowlist sanitizer (`Ganss.Xss` / `HtmlSanitizer`), not
regex — regex can't defend against mXSS. Configure an email-safe allowlist of
tags + attributes, permit only `http/https/mailto/tel` URL schemes (which blocks
`javascript:`/`data:` on links), and run it on **every** stored and rendered
field (`BodyHtml`, Custom HTML blocks, templates).

```bash
dotnet add package HtmlSanitizer
```

```csharp
using Ganss.Xss;

public static class EmailHtmlSanitizer
{
    private static readonly HtmlSanitizer S = Build();

    private static HtmlSanitizer Build()
    {
        var s = new HtmlSanitizer();
        s.AllowedTags.Clear();
        foreach (var t in new[] {
            "a","p","div","span","br","hr","strong","b","em","i","u","s",
            "h1","h2","h3","h4","h5","h6","ul","ol","li","blockquote",
            "img","table","thead","tbody","tr","td","th","center","font" })
            s.AllowedTags.Add(t);

        s.AllowedAttributes.Clear();
        foreach (var a in new[] {
            "href","src","alt","title","width","height","align","valign",
            "border","cellpadding","cellspacing","role","target",
            "style","class","bgcolor","data-merge-tag","data-fallback","dir" })
            s.AllowedAttributes.Add(a);

        // URL schemes: this excludes javascript:, data:, vbscript:, file:…
        s.AllowedSchemes.Clear();
        foreach (var sc in new[] { "http", "https", "mailto", "tel" }) s.AllowedSchemes.Add(sc);

        // inline CSS allowlist (email needs these; everything else is dropped)
        s.AllowedCssProperties.Clear();
        foreach (var p in new[] {
            "color","background","background-color","font-family","font-size","font-weight",
            "font-style","line-height","text-align","text-decoration","padding","padding-top",
            "padding-right","padding-bottom","padding-left","margin","border","border-radius",
            "border-bottom","width","max-width","height","display","vertical-align" })
            s.AllowedCssProperties.Add(p);

        s.KeepChildNodes = true; // unwrap a disallowed tag instead of deleting its text
        return s;
    }

    public static string Clean(string? html) => string.IsNullOrEmpty(html) ? "" : S.Sanitize(html);
}
```

> Keep `data-merge-tag` / `data-fallback` + Liquid markers (`{% %}` / `{{ }}`) in
> the allowlist/output — they're processed server-side at send and are not active
> content. Liquid braces survive sanitization since they're text, not tags.

## 5. Controller (`Controllers/Api/EmailsApiController.cs`)

```csharp
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/emails")]
[Authorize]                      // same cookie session as the rest of the app
public class EmailsApiController : ControllerBase
{
    private const int MaxJsonBytes = 1_000_000; // 1 MB

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAntiforgery _antiforgery;

    public EmailsApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery antiforgery)
    { _db = db; _users = users; _antiforgery = antiforgery; }

    // Tenant comes from the signed-in user — NEVER from the request body.
    private async Task<int?> TenantIdAsync()
        => (await _users.GetUserAsync(User))?.TenantId;

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var tid = await TenantIdAsync(); if (tid is null) return Unauthorized();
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
        var tid = await TenantIdAsync(); if (tid is null) return Unauthorized();
        var c = await _db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        return c is null ? NotFound() : Ok(ToDto(c));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateEmailDto dto)
    {
        await _antiforgery.ValidateRequestAsync(HttpContext);
        var tid = await TenantIdAsync(); if (tid is null) return Unauthorized();
        var now = DateTime.UtcNow;
        var c = new Campaign
        {
            TenantId = tid.Value,
            Name = string.IsNullOrWhiteSpace(dto.Name) ? "Untitled email" : dto.Name!.Trim(),
            DesignJson = "", BodyHtml = "",
            CreatedAt = now, UpdatedAt = now, Version = 1,
        };
        _db.Campaigns.Add(c);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = c.Id }, ToDto(c));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveEmailDto dto)
    {
        await _antiforgery.ValidateRequestAsync(HttpContext);
        var tid = await TenantIdAsync(); if (tid is null) return Unauthorized();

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
        await _db.SaveChangesAsync();
        return Ok(new { version = c.Version, updatedAt = c.UpdatedAt });
    }

    private static EmailDto ToDto(Campaign c) =>
        new(c.Id, c.Name, c.Subject, c.Preheader, c.DesignJson, c.BodyHtml, c.Version, c.UpdatedAt);
}
```

## 6. Antiforgery + host wiring

The client sends the token in a `RequestVerificationToken` header, read from a
meta tag the editor page renders. Configure the header name once:

```csharp
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
```

In the Razor page that hosts the editor (`Views/Campaigns/Editor.cshtml`):

```cshtml
@inject Microsoft.AspNetCore.Antiforgery.IAntiforgery Antiforgery
@{ var tokens = Antiforgery.GetAndStoreTokens(Context); }
<meta name="af-token" content="@tokens.RequestToken" />
<script>
  window.__POSTLYS_EDITOR__ = {
    emailId: @Model.Id,
    mergeTags: @Html.Raw(System.Text.Json.JsonSerializer.Serialize(Model.MergeTags)),
  };
</script>
<div id="root"></div>
<link rel="stylesheet" href="~/js/builder/email-builder.css" />
<script type="module" src="~/js/builder/email-builder.js"></script>
```

## Notes

- **409** → the editor shows "changed elsewhere" with **Retry** and **Reload**.
- **401** → the editor shows "session has expired".
- Every query is filtered by the signed-in user's `TenantId`; the body's tenant
  (if any) is ignored.
- **429** (test send) → the modal shows "Too many test sends — try again in a minute."

---

# Reuse: Brand kit, Saved blocks, Templates

All tenant-scoped (tenant from the signed-in user). Frontend calls already exist
in `src/api/client.ts` (getBrandKit/saveBrandKit, listSavedBlocks/createSavedBlock
Api/renameSavedBlockApi/deleteSavedBlockApi, listTemplates/createTemplate/deleteTemplate).

## Brand kit — maps to the existing Tenant

Postlys's `Tenant` already has `BrandLogoUrl, BrandPrimary, BrandSecondary,
BrandHeadingFont, BrandBodyFont`. Add the button + footer fields:

```csharp
// Data/Domain.cs, class Tenant
public string BrandButtonBg { get; set; } = "#ea580c";
public string BrandButtonTextColor { get; set; } = "#ffffff";
public int BrandButtonRadius { get; set; } = 6;
public string BrandFooterText { get; set; } = "";
```

Schema patch (SQLite / Npgsql), same pattern as before:

```csharp
// SQLite
try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandButtonBg\" TEXT NOT NULL DEFAULT '#ea580c';"); } catch { }
try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandButtonTextColor\" TEXT NOT NULL DEFAULT '#ffffff';"); } catch { }
try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandButtonRadius\" INTEGER NOT NULL DEFAULT 6;"); } catch { }
try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandFooterText\" TEXT NOT NULL DEFAULT '';"); } catch { }
// Npgsql
db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN IF NOT EXISTS \"BrandButtonBg\" text NOT NULL DEFAULT '#ea580c';");
db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN IF NOT EXISTS \"BrandButtonTextColor\" text NOT NULL DEFAULT '#ffffff';");
db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN IF NOT EXISTS \"BrandButtonRadius\" integer NOT NULL DEFAULT 6;");
db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN IF NOT EXISTS \"BrandFooterText\" text NOT NULL DEFAULT '';");
```

```csharp
public record BrandKitDto(string LogoUrl, string Primary, string Secondary,
    string HeadingFont, string BodyFont, string ButtonBg, string ButtonTextColor,
    int ButtonRadius, string FooterText);

[ApiController, Route("api/brand-kit"), Authorize]
public class BrandKitApiController(AppDbContext db, UserManager<ApplicationUser> users,
    IAntiforgery antiforgery) : ControllerBase
{
    private async Task<Tenant?> TenantAsync()
        => await db.Tenants.FindAsync((await users.GetUserAsync(User))?.TenantId);

    [HttpGet] public async Task<IActionResult> Get()
    {
        var t = await TenantAsync(); if (t is null) return Unauthorized();
        return Ok(new BrandKitDto(t.BrandLogoUrl, t.BrandPrimary, t.BrandSecondary,
            t.BrandHeadingFont, t.BrandBodyFont, t.BrandButtonBg, t.BrandButtonTextColor,
            t.BrandButtonRadius, t.BrandFooterText));
    }

    [HttpPut] public async Task<IActionResult> Put([FromBody] BrandKitDto d)
    {
        await antiforgery.ValidateRequestAsync(HttpContext);
        var t = await TenantAsync(); if (t is null) return Unauthorized();
        t.BrandLogoUrl = d.LogoUrl; t.BrandPrimary = d.Primary; t.BrandSecondary = d.Secondary;
        t.BrandHeadingFont = d.HeadingFont; t.BrandBodyFont = d.BodyFont;
        t.BrandButtonBg = d.ButtonBg; t.BrandButtonTextColor = d.ButtonTextColor;
        t.BrandButtonRadius = d.ButtonRadius; t.BrandFooterText = d.FooterText;
        await db.SaveChangesAsync();
        return NoContent();
    }
}
```

## SavedBlock + Template entities (new tables)

```csharp
public class SavedBlock
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "block"; // "block" | "section"
    public string Json { get; set; } = "";       // serialized block/section
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Template
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "Newsletter";
    public string DesignJson { get; set; } = "";
    public string Html { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

Register `DbSet<SavedBlock> SavedBlocks` and `DbSet<Template> Templates` on
`AppDbContext`. Tables are created by `EnsureCreated()` on a fresh DB; for
existing DBs, patch them in Program.cs:

```csharp
// SQLite
db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"SavedBlocks\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SavedBlocks\" PRIMARY KEY AUTOINCREMENT, \"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"Kind\" TEXT NOT NULL, \"Json\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"Templates\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Templates\" PRIMARY KEY AUTOINCREMENT, \"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"Category\" TEXT NOT NULL, \"DesignJson\" TEXT NOT NULL, \"Html\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
// Npgsql
db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"SavedBlocks\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"Name\" text NOT NULL, \"Kind\" text NOT NULL, \"Json\" text NOT NULL, \"CreatedAt\" timestamptz NOT NULL);");
db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"Templates\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"Name\" text NOT NULL, \"Category\" text NOT NULL, \"DesignJson\" text NOT NULL, \"Html\" text NOT NULL, \"CreatedAt\" timestamptz NOT NULL);");
```

## SavedBlock + Template controllers

```csharp
public record SavedBlockDto(int Id, string Name, string Kind, string Json);
public record CreateSavedBlockDto(string Name, string Kind, string Json);
public record RenameDto(string Name);

[ApiController, Route("api/saved-blocks"), Authorize]
public class SavedBlocksApiController(AppDbContext db, UserManager<ApplicationUser> users,
    IAntiforgery af) : ControllerBase
{
    private async Task<int?> TidAsync() => (await users.GetUserAsync(User))?.TenantId;

    [HttpGet] public async Task<IActionResult> List()
    {
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        return Ok(await db.SavedBlocks.Where(x => x.TenantId == tid)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new SavedBlockDto(x.Id, x.Name, x.Kind, x.Json)).ToListAsync());
    }

    [HttpPost] public async Task<IActionResult> Create([FromBody] CreateSavedBlockDto d)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        if (System.Text.Encoding.UTF8.GetByteCount(d.Json ?? "") > 1_000_000) return BadRequest("Too large.");
        var b = new SavedBlock { TenantId = tid.Value, Name = d.Name?.Trim() ?? "Saved block",
            Kind = d.Kind == "section" ? "section" : "block", Json = d.Json ?? "" };
        db.SavedBlocks.Add(b); await db.SaveChangesAsync();
        return Ok(new SavedBlockDto(b.Id, b.Name, b.Kind, b.Json));
    }

    [HttpPut("{id:int}")] public async Task<IActionResult> Rename(int id, [FromBody] RenameDto d)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        var b = await db.SavedBlocks.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (b is null) return NotFound();
        b.Name = d.Name?.Trim() ?? b.Name; await db.SaveChangesAsync(); return NoContent();
    }

    [HttpDelete("{id:int}")] public async Task<IActionResult> Delete(int id)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        var b = await db.SavedBlocks.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (b is null) return NotFound();
        db.SavedBlocks.Remove(b); await db.SaveChangesAsync(); return NoContent();
    }
}

public record TemplateDto(int Id, string Name, string Category, string DesignJson, string Html);
public record CreateTemplateDto(string Name, string Category, string DesignJson, string Html);

[ApiController, Route("api/templates"), Authorize]
public class TemplatesApiController(AppDbContext db, UserManager<ApplicationUser> users,
    IAntiforgery af) : ControllerBase
{
    private async Task<int?> TidAsync() => (await users.GetUserAsync(User))?.TenantId;

    [HttpGet] public async Task<IActionResult> List()
    {
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        return Ok(await db.Templates.Where(x => x.TenantId == tid)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new TemplateDto(x.Id, x.Name, x.Category, x.DesignJson, x.Html)).ToListAsync());
    }

    [HttpPost] public async Task<IActionResult> Create([FromBody] CreateTemplateDto d)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        if (System.Text.Encoding.UTF8.GetByteCount(d.DesignJson ?? "") > 1_000_000) return BadRequest("Too large.");
        try { using var _ = System.Text.Json.JsonDocument.Parse(d.DesignJson ?? ""); }
        catch { return BadRequest("Malformed design JSON."); }
        var t = new Template { TenantId = tid.Value, Name = d.Name?.Trim() ?? "Template",
            Category = d.Category ?? "Newsletter", DesignJson = d.DesignJson ?? "",
            Html = EmailHtmlSanitizer.Clean(d.Html) };
        db.Templates.Add(t); await db.SaveChangesAsync();
        return Ok(new TemplateDto(t.Id, t.Name, t.Category, t.DesignJson, t.Html));
    }

    [HttpDelete("{id:int}")] public async Task<IActionResult> Delete(int id)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        var t = await db.Templates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (t is null) return NotFound();
        db.Templates.Remove(t); await db.SaveChangesAsync(); return NoContent();
    }
}
```

The 6 starter templates ship in the frontend (`src/reuse/templates.ts`) and don't
need DB rows; the Templates table holds only tenant-saved templates.

---

# Assets (media library) — `POST /api/assets` to S3 + CDN

The editor resizes to 1200px + re-encodes to WebP **before** upload, so the
server receives a small file; it still validates and strips EXIF as
defense-in-depth.

```csharp
public class Asset
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";   // "" = unfiled
    public string Url { get; set; } = "";       // CDN URL
    public string Key { get; set; } = "";       // S3 object key
    public int Width { get; set; }
    public int Height { get; set; }
    public long Bytes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

Schema patch (CREATE TABLE IF NOT EXISTS, both providers — same shape as the
SavedBlocks/Templates patches above). Register `DbSet<Asset> Assets`.

```csharp
// Program.cs — S3-compatible client (Cloudflare R2 / AWS S3 / MinIO)
builder.Services.AddSingleton<IAmazonS3>(_ =>
{
    var cfg = new AmazonS3Config { ServiceURL = builder.Configuration["Assets:S3Endpoint"], ForcePathStyle = true };
    return new AmazonS3Client(builder.Configuration["Assets:AccessKey"],
        builder.Configuration["Assets:Secret"], cfg);
});
```

```csharp
[ApiController, Route("api/assets"), Authorize]
public class AssetsApiController(AppDbContext db, UserManager<ApplicationUser> users,
    IAmazonS3 s3, IConfiguration cfg, IAntiforgery af) : ControllerBase
{
    private static readonly HashSet<string> Allowed = new() { "image/webp", "image/jpeg", "image/png", "image/gif" };
    private const long MaxBytes = 5 * 1024 * 1024; // 5 MB after client-side resize
    private async Task<int?> TidAsync() => (await users.GetUserAsync(User))?.TenantId;

    [HttpGet] public async Task<IActionResult> List()
    {
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        return Ok(await db.Assets.Where(a => a.TenantId == tid).OrderByDescending(a => a.CreatedAt)
            .Select(a => new { a.Id, a.Name, a.Url, a.Folder, a.Width, a.Height }).ToListAsync());
    }

    [HttpPost, RequestSizeLimit(MaxBytes + 1024)]
    public async Task<IActionResult> Upload([FromForm] IFormFile file, [FromForm] string? name, [FromForm] string? folder)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        if (file is null || file.Length == 0) return BadRequest("No file.");
        if (file.Length > MaxBytes) return BadRequest("File too large.");
        if (!Allowed.Contains(file.ContentType)) return BadRequest("Unsupported image type.");

        // Re-encode through ImageSharp to STRIP EXIF/metadata and confirm it's a real image.
        using var input = file.OpenReadStream();
        using var image = await SixLabors.ImageSharp.Image.LoadAsync(input); // throws on non-image
        image.Metadata.ExifProfile = null;
        image.Metadata.IptcProfile = null;
        image.Metadata.XmpProfile = null;
        using var outStream = new MemoryStream();
        await image.SaveAsWebpAsync(outStream);
        outStream.Position = 0;

        var key = $"assets/{tid}/{Guid.NewGuid():N}.webp";
        await s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = cfg["Assets:Bucket"],
            Key = key,
            InputStream = outStream,
            ContentType = "image/webp",
            DisablePayloadSigning = true,
        });

        var asset = new Asset
        {
            TenantId = tid.Value, Name = (name ?? file.FileName), Folder = folder ?? "",
            Key = key, Url = $"{cfg["Assets:CdnBase"]}/{key}",
            Width = image.Width, Height = image.Height, Bytes = outStream.Length,
        };
        db.Assets.Add(asset); await db.SaveChangesAsync();
        return Ok(new { asset.Id, asset.Name, asset.Url, asset.Folder, asset.Width, asset.Height });
    }

    [HttpPut("{id:int}")] public async Task<IActionResult> Rename(int id, [FromBody] RenameDto d)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (a is null) return NotFound();
        a.Name = d.Name?.Trim() ?? a.Name; await db.SaveChangesAsync(); return NoContent();
    }

    [HttpDelete("{id:int}")] public async Task<IActionResult> Delete(int id)
    {
        await af.ValidateRequestAsync(HttpContext);
        var tid = await TidAsync(); if (tid is null) return Unauthorized();
        var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (a is null) return NotFound();
        await s3.DeleteObjectAsync(cfg["Assets:Bucket"], a.Key);
        db.Assets.Remove(a); await db.SaveChangesAsync(); return NoContent();
    }
}
```

> ImageSharp note: Postlys is pinned to ImageSharp 2.1.x (Apache). `LoadAsync` /
> `SaveAsWebpAsync` + clearing the metadata profiles strips EXIF there too.

---

# Link tracking — UTM + click redirect

The editor already appends UTM to links in the stored HTML (unsubscribe
excluded). The **send pipeline** rewrites each trackable link to a signed
redirect and logs the click.

```csharp
public class ClickEvent
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CampaignId { get; set; }
    public int ContactId { get; set; }
    public string Url { get; set; } = "";
    public DateTime ClickedAt { get; set; } = DateTime.UtcNow;
}
```

**At send time**, per recipient, rewrite `href`s to `/r/{token}` where the token
encodes {campaignId, contactId, url}. Never rewrite the unsubscribe link.

```csharp
public static string RewriteLinks(string html, int campaignId, int contactId, Func<string,string> tokenFor)
{
    return Regex.Replace(html, "href=\"([^\"]+)\"", m =>
    {
        var url = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
        if (url.StartsWith("#") || url.StartsWith("mailto:") || url.StartsWith("tel:")
            || url.Contains("{{") || Regex.IsMatch(url, "unsub", RegexOptions.IgnoreCase))
            return m.Value; // leave unsubscribe + non-http links alone
        return $"href=\"/r/{tokenFor(url)}\"";
    });
}
```

The token is an HMAC-signed, URL-safe payload (so it can't be forged); store the
signing key in config. The redirect endpoint logs then 302s:

```csharp
app.MapGet("/r/{token}", async (string token, AppDbContext db, LinkTokenService tokens, HttpContext ctx) =>
{
    if (!tokens.TryDecode(token, out var t))   // verifies HMAC, returns {TenantId,CampaignId,ContactId,Url}
        return Results.NotFound();
    db.ClickEvents.Add(new ClickEvent
    {
        TenantId = t.TenantId, CampaignId = t.CampaignId, ContactId = t.ContactId, Url = t.Url,
    });
    await db.SaveChangesAsync();
    return Results.Redirect(t.Url);          // 302 to the real destination (UTM already on it)
});
```

- The unsubscribe link bypasses rewrite, so it is never logged as a click.
- `tokenFor` can cache per (campaign,url) when `contactId` isn't needed for a
  given report, to keep tokens short.
- Postlys already has `Tenant.UtmTracking` / `Tenant.UtmSource`; the editor's
  per-campaign UTM (in `settings.utm`) overrides/augments those at render.

---

# Version history + soft locking

## Entities

```csharp
public class EmailVersion
{
    public int Id { get; set; }
    public int CampaignId { get; set; }   // the email
    public int TenantId { get; set; }
    public string DesignJson { get; set; } = "";
    public string Html { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public string? AuthorUserId { get; set; }
    public string Kind { get; set; } = "manual"; // manual | auto | restore
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class EmailLock
{
    public int Id { get; set; }
    public int CampaignId { get; set; }   // unique index
    public int TenantId { get; set; }
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
    public DateTime HeartbeatAt { get; set; } = DateTime.UtcNow;
}
```

Add to `Campaign`: `UpdatedByName` + `UpdatedByUserId` (for "Last edited by X").
Register both DbSets; CREATE-TABLE patches as before (unique index on
`EmailLocks.CampaignId`).

## Snapshot on save

Augment the existing `PUT /api/emails/{id}` (section above): after applying the
update, write a snapshot — **always for a manual save**, and for autosave only if
the newest `auto` snapshot is older than 5 minutes. Then prune to the last 50.

```csharp
// after c.Version += 1; and setting UpdatedByName = user.FullName:
var isManual = dto.Kind != "auto";          // client sends kind:"auto" on autosave
var lastAuto = await db.EmailVersions
    .Where(v => v.CampaignId == id && v.Kind == "auto")
    .OrderByDescending(v => v.CreatedAt).FirstOrDefaultAsync();
if (isManual || lastAuto is null || lastAuto.CreatedAt < DateTime.UtcNow.AddMinutes(-5))
{
    db.EmailVersions.Add(new EmailVersion {
        CampaignId = id, TenantId = tid.Value, DesignJson = c.DesignJson, Html = c.BodyHtml,
        AuthorName = user.FullName ?? "Unknown", AuthorUserId = user.Id, Kind = isManual ? "manual" : "auto",
    });
    await db.SaveChangesAsync();
    // prune to last 50
    var old = await db.EmailVersions.Where(v => v.CampaignId == id)
        .OrderByDescending(v => v.CreatedAt).Skip(50).ToListAsync();
    if (old.Count > 0) { db.EmailVersions.RemoveRange(old); await db.SaveChangesAsync(); }
}
```

(The frontend already sends the design + html on every autosave; add a `kind`
field to the PUT body — `"auto"` from `saveNow` when triggered by autosave,
`"manual"` from the Save button — if you want the 5-minute throttle. The current
client sends neither and would snapshot every save; add the field to throttle.)

## Version endpoints

```csharp
[ApiController, Route("api/emails/{id:int}/versions"), Authorize]
public class EmailVersionsApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af) : ControllerBase
{
    private async Task<(int tid, ApplicationUser user)?> CtxAsync()
    { var u = await users.GetUserAsync(User); return u?.TenantId is int t ? (t, u) : null; }

    [HttpGet] public async Task<IActionResult> List(int id)
    {
        var ctx = await CtxAsync(); if (ctx is null) return Unauthorized();
        return Ok(await db.EmailVersions.Where(v => v.CampaignId == id && v.TenantId == ctx.Value.tid)
            .OrderByDescending(v => v.CreatedAt)
            .Select(v => new { v.Id, v.CreatedAt, v.AuthorName, v.Kind }).ToListAsync());
    }

    [HttpGet("{vid:int}")] public async Task<IActionResult> Get(int id, int vid)
    {
        var ctx = await CtxAsync(); if (ctx is null) return Unauthorized();
        var v = await db.EmailVersions.FirstOrDefaultAsync(x => x.Id == vid && x.CampaignId == id && x.TenantId == ctx.Value.tid);
        return v is null ? NotFound() : Ok(new { v.DesignJson, v.Html });
    }

    [HttpPost("{vid:int}/restore")] public async Task<IActionResult> Restore(int id, int vid)
    {
        await af.ValidateRequestAsync(HttpContext);
        var ctx = await CtxAsync(); if (ctx is null) return Unauthorized();
        var (tid, user) = ctx.Value;
        var v = await db.EmailVersions.FirstOrDefaultAsync(x => x.Id == vid && x.CampaignId == id && x.TenantId == tid);
        var c = await db.Campaigns.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (v is null || c is null) return NotFound();
        // restore = write a NEW current version from the old snapshot
        c.DesignJson = v.DesignJson; c.BodyHtml = v.Html; c.Version += 1; c.UpdatedAt = DateTime.UtcNow;
        c.UpdatedByName = user.FullName; 
        db.EmailVersions.Add(new EmailVersion { CampaignId = id, TenantId = tid, DesignJson = v.DesignJson,
            Html = v.Html, AuthorName = user.FullName ?? "Unknown", AuthorUserId = user.Id, Kind = "restore" });
        await db.SaveChangesAsync();
        return Ok(new { version = c.Version, updatedAt = c.UpdatedAt, designJson = c.DesignJson });
    }
}
```

## Lock endpoints

A lock is "held by someone else" only if its `HeartbeatAt` is within the last
~90 s; older locks are stale and can be taken silently.

```csharp
[ApiController, Route("api/emails/{id:int}/lock"), Authorize]
public class EmailLockApiController(AppDbContext db, UserManager<ApplicationUser> users, IAntiforgery af) : ControllerBase
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(90);

    [HttpPost] public async Task<IActionResult> Acquire(int id, [FromBody] ForceDto body)
    {
        await af.ValidateRequestAsync(HttpContext);
        var user = await users.GetUserAsync(User); if (user?.TenantId is not int tid) return Unauthorized();
        var now = DateTime.UtcNow;
        var lk = await db.EmailLocks.FirstOrDefaultAsync(l => l.CampaignId == id && l.TenantId == tid);
        var heldByOther = lk is not null && lk.UserId != user.Id && lk.HeartbeatAt > now - Fresh;
        if (heldByOther && !body.Force)
            return Ok(new { heldBy = lk!.UserName, isYou = false });
        if (lk is null) { lk = new EmailLock { CampaignId = id, TenantId = tid }; db.EmailLocks.Add(lk); }
        lk.UserId = user.Id; lk.UserName = user.FullName ?? "You"; lk.HeartbeatAt = now;
        await db.SaveChangesAsync();
        return Ok(new { heldBy = (string?)null, isYou = true });
    }

    [HttpPost("heartbeat")] public async Task<IActionResult> Heartbeat(int id)
    {
        var user = await users.GetUserAsync(User); if (user?.TenantId is not int tid) return Unauthorized();
        var lk = await db.EmailLocks.FirstOrDefaultAsync(l => l.CampaignId == id && l.TenantId == tid && l.UserId == user.Id);
        if (lk is not null) { lk.HeartbeatAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
        return Ok(new { heldBy = (string?)null, isYou = lk is not null });
    }

    [HttpDelete] public async Task<IActionResult> Release(int id)
    {
        var user = await users.GetUserAsync(User); if (user?.TenantId is not int tid) return Unauthorized();
        var lk = await db.EmailLocks.FirstOrDefaultAsync(l => l.CampaignId == id && l.TenantId == tid && l.UserId == user.Id);
        if (lk is not null) { db.EmailLocks.Remove(lk); await db.SaveChangesAsync(); }
        return NoContent();
    }
}
public record ForceDto(bool Force);
```

- `GET /api/emails/{id}` should also return `lastEditedBy` (= `UpdatedByName`) and
  `lastEditedAt` (= `UpdatedAt`) so the "Last edited by X" indicator fills on load.
- The editor heartbeats every 30 s and releases on tab close (keepalive DELETE).
- The modal already fills merge tags with sample data (`{{first_name}}` → "Alex")
  before POSTing, so the test matches what a recipient would see.
- SES sandbox: until production access is granted, both the From **and** the To
  must be verified identities. This is the current Postlys SES-sandbox blocker —
  an interim SMTP relay (MailBaby/Brevo) can back this same endpoint by swapping
  the `IAmazonSimpleEmailServiceV2` call for the existing `EmailSender`.
```
