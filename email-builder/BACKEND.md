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

## Notes

- **429** → the modal shows "Too many test sends — try again in a minute."
- The modal already fills merge tags with sample data (`{{first_name}}` → "Alex")
  before POSTing, so the test matches what a recipient would see.
- SES sandbox: until production access is granted, both the From **and** the To
  must be verified identities. This is the current Postlys SES-sandbox blocker —
  an interim SMTP relay (MailBaby/Brevo) can back this same endpoint by swapping
  the `IAmazonSimpleEmailServiceV2` call for the existing `EmailSender`.
```
