using MailFlows.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>
/// Authenticates an API request by its <c>X-Api-Key</c> header (or <c>?api_key=</c>), resolves the owning
/// tenant, and stashes the tenant id in <c>HttpContext.Items["TenantId"]</c>. Put on the /api controllers.
/// This is how Sterlin Glams (and any client) connects to Postlys.
/// </summary>
public class ApiKeyAuthAttribute : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext ctx)
    {
        var http = ctx.HttpContext;
        var provided = http.Request.Headers["X-Api-Key"].FirstOrDefault()
                       ?? http.Request.Query["api_key"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(provided))
        {
            ctx.Result = new UnauthorizedObjectResult(new { error = "Missing API key. Send it in the X-Api-Key header." });
            return;
        }

        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.Key == provided && !k.Revoked);
        if (key == null)
        {
            ctx.Result = new UnauthorizedObjectResult(new { error = "Invalid or revoked API key." });
            return;
        }

        key.LastUsedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        http.Items["TenantId"] = key.TenantId;
    }
}

public static class ApiKeyGen
{
    public static string New() => "pl_live_" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8];
}
