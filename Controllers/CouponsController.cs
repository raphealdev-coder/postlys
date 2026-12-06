using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

/// <summary>Discount-code pools. The merchant creates matching discount rules in their store, then uploads or
/// generates the codes here; the {{coupon}} merge tag hands out a unique one per recipient.</summary>
public class CouponsController : AppBaseController
{
    public CouponsController(AppDbContext db, UserManager<ApplicationUser> users) : base(db, users) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Coupons";
        var pools = await Db.CouponPools.Where(p => p.TenantId == TenantId).OrderByDescending(p => p.Id).ToListAsync();
        var stats = new Dictionary<int, (int total, int used)>();
        foreach (var p in pools)
        {
            var total = await Db.CouponCodes.CountAsync(c => c.PoolId == p.Id && c.TenantId == TenantId);
            var used = await Db.CouponCodes.CountAsync(c => c.PoolId == p.Id && c.TenantId == TenantId && c.AssignedEmail != "");
            stats[p.Id] = (total, used);
        }
        ViewBag.Stats = stats;
        ViewBag.CanEdit = Perm.CanEdit(Role);
        return View(pools);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePool(string name)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        if (string.IsNullOrWhiteSpace(name)) { TempData["Err"] = "Name the pool."; return RedirectToAction(nameof(Index)); }
        Db.CouponPools.Add(new CouponPool { TenantId = TenantId, Name = name.Trim() });
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Pool created — now add or generate codes.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddCodes(int poolId, string? codes)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var pool = await Db.CouponPools.FirstOrDefaultAsync(p => p.Id == poolId && p.TenantId == TenantId);
        if (pool == null) return NotFound();
        var list = (codes ?? "").Split(new[] { '\n', '\r', ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var existing = (await Db.CouponCodes.Where(c => c.TenantId == TenantId).Select(c => c.Code).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0;
        foreach (var code in list)
            if (existing.Add(code)) { Db.CouponCodes.Add(new CouponCode { TenantId = TenantId, PoolId = poolId, Code = code }); added++; }
        await Db.SaveChangesAsync();
        TempData["Ok"] = $"Added {added} code(s).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateCodes(int poolId, int count, string? prefix)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var pool = await Db.CouponPools.FirstOrDefaultAsync(p => p.Id == poolId && p.TenantId == TenantId);
        if (pool == null) return NotFound();
        count = Math.Clamp(count, 1, 5000);
        var pre = new string((prefix ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (pre.Length > 12) pre = pre[..12];
        var existing = (await Db.CouponCodes.Where(c => c.TenantId == TenantId).Select(c => c.Code).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no ambiguous chars
        var rng = Random.Shared;
        int added = 0;
        for (int i = 0; i < count; i++)
        {
            string code; int guard = 0;
            do { code = pre + new string(Enumerable.Range(0, 8).Select(_ => alphabet[rng.Next(alphabet.Length)]).ToArray()); }
            while (!existing.Add(code) && ++guard < 5);
            Db.CouponCodes.Add(new CouponCode { TenantId = TenantId, PoolId = poolId, Code = code }); added++;
        }
        await Db.SaveChangesAsync();
        TempData["Ok"] = $"Generated {added} code(s). Make sure matching discount rules exist in your store.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePool(int id)
    {
        if (Require(Perm.CanEdit(Role)) is { } deny) return deny;
        var pool = await Db.CouponPools.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == TenantId);
        if (pool == null) return NotFound();
        var codes = Db.CouponCodes.Where(c => c.PoolId == id && c.TenantId == TenantId);
        Db.CouponCodes.RemoveRange(codes);
        Db.CouponPools.Remove(pool);
        await Db.SaveChangesAsync();
        TempData["Ok"] = "Pool deleted.";
        return RedirectToAction(nameof(Index));
    }
}
