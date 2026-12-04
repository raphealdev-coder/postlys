using MailFlows.Data;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace MailFlows.Services;

public class SmtpOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;   // STARTTLS on 587 (SES: email-smtp.<region>.amazonaws.com:587)
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "Postlys";
    /// <summary>When SMTP isn't configured, write .eml files here so sends still "work" for local dev/demo.</summary>
    public string PickupDirectory { get; set; } = "App_Data/sent";
}

public interface IEmailSender
{
    /// <summary>Sends one email. When <paramref name="tenantId"/> is given and the From domain has a DKIM key set up
    /// (Sending domains), the message is DKIM-signed with that key.</summary>
    Task<(bool ok, string? error)> SendAsync(string toEmail, string subject, string html,
        string? fromEmail = null, string? fromName = null,
        IDictionary<string, string>? headers = null, int? tenantId = null, CancellationToken ct = default);
    /// <summary>True when a live relay is configured (DB settings, or appsettings/env fallback).</summary>
    Task<bool> IsLiveAsync(CancellationToken ct = default);
}

public class EmailSender : IEmailSender
{
    private readonly IPlatformSettings _settings;
    private readonly AppDbContext _db;
    private readonly ILogger<EmailSender> _log;
    private readonly IWebHostEnvironment _env;

    public EmailSender(IPlatformSettings settings, AppDbContext db, ILogger<EmailSender> log, IWebHostEnvironment env)
    { _settings = settings; _db = db; _log = log; _env = env; }

    private static bool IsLive(SmtpOptions o) =>
        o.Enabled && !string.IsNullOrWhiteSpace(o.Host) && !string.IsNullOrWhiteSpace(o.FromAddress);

    public async Task<bool> IsLiveAsync(CancellationToken ct = default) => IsLive(await _settings.GetSmtpAsync(ct));

    public async Task<(bool ok, string? error)> SendAsync(string toEmail, string subject, string html,
        string? fromEmail = null, string? fromName = null,
        IDictionary<string, string>? headers = null, int? tenantId = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(toEmail)) return (false, "No recipient.");
        var o = await _settings.GetSmtpAsync(ct);
        var from = !string.IsNullOrWhiteSpace(fromEmail) ? fromEmail!.Trim() : o.FromAddress;
        var fromDisplay = !string.IsNullOrWhiteSpace(fromName) ? fromName! : o.FromName;

        MimeMessage msg;
        try
        {
            msg = new MimeMessage();
            msg.From.Add(new MailboxAddress(fromDisplay, from));
            msg.To.Add(MailboxAddress.Parse(toEmail));
            msg.Subject = subject ?? "";
            msg.Date = DateTimeOffset.UtcNow;
            msg.MessageId = MimeKit.Utils.MimeUtils.GenerateMessageId(from.Contains('@') ? from.Split('@')[1] : "postlys");
            var bb = new BodyBuilder { HtmlBody = html ?? "" };
            var text = HtmlToText(html ?? "");          // plain-text alternative → multipart/alternative, better deliverability
            if (!string.IsNullOrWhiteSpace(text)) bb.TextBody = text;
            msg.Body = bb.ToMessageBody();
            if (headers != null)
                foreach (var h in headers)
                    if (!string.IsNullOrWhiteSpace(h.Key) && !string.IsNullOrEmpty(h.Value))
                        try { msg.Headers.Add(h.Key, h.Value); } catch { /* reserved header */ }
            if (tenantId is int tt) msg.Headers.Add("X-Postlys-Tenant", tt.ToString());   // echoed in SES bounce/complaint notifications
        }
        catch (Exception ex) { return (false, "Could not build the message: " + ex.Message); }

        // DKIM-sign with the sending domain's key, if one is set up for this From domain.
        var signed = await TrySignAsync(msg, from, tenantId, ct);

        if (!IsLive(o))
        {
            try
            {
                var dir = Path.Combine(_env.ContentRootPath, o.PickupDirectory);
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Sanitize(toEmail)}.eml");
                await msg.WriteToAsync(file, ct);
                _log.LogInformation("Email written to pickup (SMTP off): {File}{Dkim}", file, signed ? " [DKIM-signed]" : "");
                return (true, null);
            }
            catch (Exception ex) { return (false, "pickup write failed: " + ex.Message); }
        }

        try
        {
            using var client = new SmtpClient();
            var secure = o.Port == 465 ? SecureSocketOptions.SslOnConnect
                       : o.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
            await client.ConnectAsync(o.Host, o.Port, secure, ct);
            if (!string.IsNullOrEmpty(o.Username)) await client.AuthenticateAsync(o.Username, o.Password, ct);
            await client.SendAsync(msg, ct);
            await client.DisconnectAsync(true, ct);
            return (true, null);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "SMTP send failed to {To}", toEmail);
            return (false, ex.Message);
        }
    }

    /// <summary>DKIM-signs the message if the tenant has a sending domain + key matching the From domain. Returns true if signed.</summary>
    private async Task<bool> TrySignAsync(MimeMessage msg, string from, int? tenantId, CancellationToken ct)
    {
        if (tenantId is not int tid || !from.Contains('@')) return false;
        var domain = from.Split('@')[1].Trim().ToLowerInvariant();
        var sd = await _db.SendingDomains.AsNoTracking()
            .FirstOrDefaultAsync(d => d.TenantId == tid && d.Domain == domain && d.DkimPrivateKey != "", ct);
        if (sd == null) return false;
        try
        {
            Dkim.Sign(msg, sd.DkimPrivateKey, sd.Domain, sd.DkimSelector);
            if (_env.IsDevelopment())
                _log.LogInformation("DKIM signed d={Domain} s={Selector} self-verify={Ok}", sd.Domain, sd.DkimSelector, Dkim.Verify(msg, sd.DkimPublicKey));
            return true;
        }
        catch (Exception ex) { _log.LogWarning("DKIM signing failed for {Domain}: {Msg}", domain, ex.Message); return false; }
    }

    private static string Sanitize(string s) => new string(s.Where(c => char.IsLetterOrDigit(c) || c == '@' || c == '.').ToArray());

    /// <summary>A readable plain-text version of an HTML email body for the multipart/alternative text part.</summary>
    private static string HtmlToText(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var s = html;
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<(script|style|head)[^>]*>.*?</\1>", " ", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Hidden preheader block adds nothing to text; drop any display:none div.
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<div[^>]*display:\s*none[^>]*>.*?</div>", " ", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Keep link targets: "text (url)".
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<a\b[^>]*href\s*=\s*[""']([^""']+)[""'][^>]*>(.*?)</a>", "$2 ($1)", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<br\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"</(p|div|tr|h[1-6]|li|table)>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<[^>]+>", " ");           // strip remaining tags
        s = System.Net.WebUtility.HtmlDecode(s);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"[ \t]+", " ");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\n\s*\n\s*\n+", "\n\n");   // collapse blank runs
        return s.Trim();
    }
}
