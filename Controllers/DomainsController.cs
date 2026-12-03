using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Sending-domain authentication: add a domain, publish SPF/DKIM/DMARC, and verify via live DNS.</summary>
public class DomainsController : AppBaseController
{
    private readonly IDnsVerifier _dns;
    public DomainsController(AppDbContext db, UserManager<ApplicationUser> users, IDnsVerifier dns) : base(db, users) { _dns = dns; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Sending domains";
        return View(await Db.SendingDomains.Where(d => d.TenantId == TenantId).OrderByDescending(d => d.CreatedAt).ToListAsync());
    }

    public async Task<IActionResult> Detail(int id)
    {
        var d = await Db.SendingDomains.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (d == null) return NotFound();
        ViewData["Title"] = d.Domain;
        return View(d);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string domain, string? spfInclude)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var clean = Normalize(domain);
        if (!Regex.IsMatch(clean, @"^(?=.{1,253}$)([a-z0-9](-?[a-z0-9])*\.)+[a-z]{2,}$"))
        { TempData["Err"] = "Enter a valid domain, e.g. yourbrand.com"; return RedirectToAction(nameof(Index)); }
        if (await Db.SendingDomains.AnyAsync(x => x.TenantId == TenantId && x.Domain == clean))
        { TempData["Err"] = "That domain is already added."; return RedirectToAction(nameof(Index)); }

        using var rsa = RSA.Create(2048);
        var pub = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());
        var priv = Convert.ToBase64String(rsa.ExportPkcs8PrivateKey());

        var d = new SendingDomain
        {
            TenantId = TenantId, Domain = clean,
            SpfInclude = string.IsNullOrWhiteSpace(spfInclude) ? "amazonses.com" : spfInclude.Trim().ToLower(),
            DkimSelector = "postlys", DkimPublicKey = pub, DkimPrivateKey = priv
        };
        Db.SendingDomains.Add(d);
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Detail), new { id = d.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(int id)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var d = await Db.SendingDomains.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (d == null) return NotFound();

        // SPF — a TXT at the root that includes the provider.
        var spf = await _dns.TxtAsync(d.Domain);
        d.SpfVerified = spf.Any(t => t.StartsWith("v=spf1", StringComparison.OrdinalIgnoreCase)
            && t.Contains("include:" + d.SpfInclude, StringComparison.OrdinalIgnoreCase));

        // DKIM — a TXT at selector._domainkey carrying our public key.
        var dkim = await _dns.TxtAsync($"{d.DkimSelector}._domainkey.{d.Domain}");
        var wantPub = d.DkimPublicKey.Replace(" ", "");
        d.DkimVerified = dkim.Any(t => Strip(t).Contains(wantPub, StringComparison.OrdinalIgnoreCase));

        // DMARC — any valid policy record.
        var dmarc = await _dns.TxtAsync($"_dmarc.{d.Domain}");
        d.DmarcVerified = dmarc.Any(t => t.StartsWith("v=DMARC1", StringComparison.OrdinalIgnoreCase));

        d.LastCheckedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        TempData[d.FullyVerified ? "Ok" : "Err"] = d.FullyVerified
            ? "Domain verified — SPF and DKIM are live. 🎉"
            : "Checked your DNS — some records aren't visible yet. DNS can take a while to propagate; try again shortly.";
        return RedirectToAction(nameof(Detail), new { id = d.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (Require(Perm.CanManageKeys(Role)) is { } deny) return deny;
        var d = await Db.SendingDomains.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == TenantId);
        if (d != null) { Db.SendingDomains.Remove(d); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    private static string Normalize(string? s) =>
        Regex.Replace((s ?? "").Trim().ToLowerInvariant(), @"^https?://", "").Replace("www.", "").TrimEnd('/').Split('/')[0];
    private static string Strip(string s) => s.Replace(" ", "").Replace("\t", "");
}
