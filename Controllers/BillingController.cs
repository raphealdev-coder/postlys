using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MailFlows.Controllers;

/// <summary>Customer billing — starts a Squad checkout and applies the plan once Squad confirms payment. Owner only.</summary>
public class BillingController : AppBaseController
{
    private readonly ISquadPayments _squad;
    private readonly IQuotaService _quota;
    public BillingController(AppDbContext db, UserManager<ApplicationUser> users, ISquadPayments squad, IQuotaService quota)
        : base(db, users) { _squad = squad; _quota = quota; }

    /// <summary>Customer billing home: current plan, send-usage this month, and payment/receipt history.</summary>
    [HttpGet("/billing")]
    [HttpGet("/billing/history")]
    public async Task<IActionResult> History()
    {
        ViewData["Title"] = "Billing";
        var t = await Db.Tenants.FindAsync(TenantId);
        ViewBag.Tenant = t;
        ViewBag.Plan = t?.Plan ?? "Free";
        ViewBag.PlanPriceUsd = PlanLimits.PriceUsd(t?.Plan ?? "Free");
        var (used, limit, _) = await _quota.MonthAsync(TenantId);
        ViewBag.Used = used; ViewBag.Limit = limit;
        ViewBag.Payments = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            Db.Payments.Where(p => p.TenantId == TenantId).OrderByDescending(p => p.CreatedAt));
        ViewBag.IsOwner = IsOwner;
        return View();
    }

    /// <summary>A printable receipt for one confirmed payment.</summary>
    [HttpGet("/billing/receipt/{id:int}")]
    public async Task<IActionResult> Receipt(int id)
    {
        var p = await Db.Payments.FindAsync(id);
        if (p == null || p.TenantId != TenantId) return NotFound();
        ViewData["Title"] = "Receipt";
        ViewBag.Payment = p;
        ViewBag.Tenant = await Db.Tenants.FindAsync(TenantId);
        return View();
    }

    [HttpGet("/billing/subscribe")]
    public async Task<IActionResult> Subscribe(string plan)
    {
        if (!IsOwner) { TempData["Err"] = "Only the workspace owner can change the plan."; return Redirect("/pricing"); }

        var canon = PlanLimits.Canonical(plan);
        if (canon == null || !PlanLimits.IsPayable(canon))
        { TempData["Err"] = "Pick a paid plan to upgrade."; return Redirect("/pricing"); }

        var email = User.Identity?.Name ?? "";
        var callback = $"{Request.Scheme}://{Request.Host}/billing/callback";
        var res = await _squad.InitiateAsync(TenantId, canon, email, callback);
        if (!res.Ok || string.IsNullOrWhiteSpace(res.CheckoutUrl))
        { TempData["Err"] = res.Error ?? "Could not start checkout."; return Redirect("/pricing"); }

        return Redirect(res.CheckoutUrl);
    }

    // Squad redirects the customer back here after payment (reference in the query).
    [HttpGet("/billing/callback")]
    public async Task<IActionResult> Callback(string? reference, string? transaction_ref)
    {
        var reff = reference ?? transaction_ref;
        if (string.IsNullOrWhiteSpace(reff)) { TempData["Err"] = "Missing payment reference."; return RedirectToAction("Index", "Dashboard"); }

        var v = await _squad.VerifyAsync(reff);
        TempData[v.Paid ? "Ok" : "Err"] = v.Paid
            ? $"Payment confirmed — your workspace is now on the {v.Plan} plan. 🎉"
            : (v.Error ?? "Payment could not be confirmed.");
        return RedirectToAction("Index", "Dashboard");
    }
}
