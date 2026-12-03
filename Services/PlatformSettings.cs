using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>
/// Reads/writes platform-wide settings from the DB, layered over appsettings/env as a fallback.
/// The SMTP relay here is platform-level: every workspace's mail is delivered through it.
/// </summary>
public interface IPlatformSettings
{
    Task<Dictionary<string, string>> AllAsync(CancellationToken ct = default);
    Task SetAsync(IDictionary<string, string> values, CancellationToken ct = default);
    Task<SmtpOptions> GetSmtpAsync(CancellationToken ct = default);
}

public class PlatformSettingsStore : IPlatformSettings
{
    public const string Prefix = "smtp.";
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public PlatformSettingsStore(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<Dictionary<string, string>> AllAsync(CancellationToken ct = default) =>
        await _db.PlatformSettings.ToDictionaryAsync(s => s.Key, s => s.Value, ct);

    public async Task SetAsync(IDictionary<string, string> values, CancellationToken ct = default)
    {
        foreach (var kv in values)
        {
            var row = await _db.PlatformSettings.FindAsync(new object?[] { kv.Key }, ct);
            if (row == null) _db.PlatformSettings.Add(new PlatformSetting { Key = kv.Key, Value = kv.Value ?? "" });
            else row.Value = kv.Value ?? "";
        }
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Effective SMTP: start from appsettings/env, then let any DB-stored value win.</summary>
    public async Task<SmtpOptions> GetSmtpAsync(CancellationToken ct = default)
    {
        var o = _config.GetSection("Smtp").Get<SmtpOptions>() ?? new SmtpOptions();
        var db = await AllAsync(ct);

        string? V(string k) => db.TryGetValue(Prefix + k, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;

        if (db.TryGetValue(Prefix + "enabled", out var en)) o.Enabled = en == "true";
        o.Host = V("host") ?? o.Host;
        if (int.TryParse(V("port"), out var port)) o.Port = port;
        if (db.TryGetValue(Prefix + "ssl", out var ssl)) o.EnableSsl = ssl != "false";
        o.Username = V("username") ?? o.Username;
        o.Password = V("password") ?? o.Password;
        o.FromAddress = V("from_address") ?? o.FromAddress;
        o.FromName = V("from_name") ?? o.FromName;
        return o;
    }
}
