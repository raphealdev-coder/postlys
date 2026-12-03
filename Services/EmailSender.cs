using System.Net;
using System.Net.Mail;

namespace MailFlows.Services;

public class SmtpOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;   // STARTTLS on 587
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "Postlys";
    /// <summary>When SMTP isn't configured, write .eml files here so sends still "work" for local dev/demo.</summary>
    public string PickupDirectory { get; set; } = "App_Data/sent";
}

public interface IEmailSender
{
    Task<(bool ok, string? error)> SendAsync(string toEmail, string subject, string html,
        string? fromEmail = null, string? fromName = null,
        IDictionary<string, string>? headers = null, CancellationToken ct = default);
    /// <summary>True when a live relay is configured (DB settings, or appsettings/env fallback).</summary>
    Task<bool> IsLiveAsync(CancellationToken ct = default);
}

public class EmailSender : IEmailSender
{
    private readonly IPlatformSettings _settings;
    private readonly ILogger<EmailSender> _log;
    private readonly IWebHostEnvironment _env;

    public EmailSender(IPlatformSettings settings, ILogger<EmailSender> log, IWebHostEnvironment env)
    {
        _settings = settings;
        _log = log;
        _env = env;
    }

    private static bool IsLive(SmtpOptions o) =>
        o.Enabled && !string.IsNullOrWhiteSpace(o.Host) && !string.IsNullOrWhiteSpace(o.FromAddress);

    public async Task<bool> IsLiveAsync(CancellationToken ct = default) => IsLive(await _settings.GetSmtpAsync(ct));

    public async Task<(bool ok, string? error)> SendAsync(string toEmail, string subject, string html,
        string? fromEmail = null, string? fromName = null,
        IDictionary<string, string>? headers = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(toEmail)) return (false, "No recipient.");
        var o = await _settings.GetSmtpAsync(ct);                         // live, DB-first config
        var from = !string.IsNullOrWhiteSpace(fromEmail) ? fromEmail! : o.FromAddress;
        var fromDisplay = !string.IsNullOrWhiteSpace(fromName) ? fromName! : o.FromName;

        if (!IsLive(o))
        {
            // No SMTP configured → write the message to a pickup folder so the demo still works end-to-end.
            try
            {
                var dir = Path.Combine(_env.ContentRootPath, o.PickupDirectory);
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Sanitize(toEmail)}.html");
                await File.WriteAllTextAsync(file,
                    $"<!-- To: {toEmail} | From: {fromDisplay} <{from}> | Subject: {subject} -->\n{html}", ct);
                _log.LogInformation("Email written to pickup (SMTP off): {File}", file);
                return (true, null);
            }
            catch (Exception ex) { return (false, "pickup write failed: " + ex.Message); }
        }

        try
        {
            using var msg = new MailMessage
            {
                From = new MailAddress(from, fromDisplay),
                Subject = subject,
                Body = html,
                IsBodyHtml = true,
            };
            msg.To.Add(new MailAddress(toEmail));
            if (headers != null)
                foreach (var h in headers)
                    if (!string.IsNullOrWhiteSpace(h.Key) && !string.IsNullOrEmpty(h.Value))
                        try { msg.Headers[h.Key] = h.Value; } catch { /* reserved header — skip */ }
            using var client = new SmtpClient(o.Host, o.Port)
            {
                EnableSsl = o.EnableSsl,
                Credentials = new NetworkCredential(o.Username, o.Password),
            };
            await client.SendMailAsync(msg, ct);
            return (true, null);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "SMTP send failed to {To}", toEmail);
            return (false, ex.Message);
        }
    }

    private static string Sanitize(string s) => new string(s.Where(c => char.IsLetterOrDigit(c) || c == '@' || c == '.').ToArray());
}
