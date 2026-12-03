using System.ComponentModel.DataAnnotations;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Controllers;

public class RegisterVm
{
    [Required] public string FullName { get; set; } = "";
    [Required] public string Company { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, MinLength(8)] public string Password { get; set; } = "";
}

public class LoginVm
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signin;
    private readonly AppDbContext _db;

    public AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signin, AppDbContext db)
    { _users = users; _signin = signin; _db = db; }

    [HttpGet] public IActionResult Register() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        if (await _users.FindByEmailAsync(vm.Email) != null)
        { ModelState.AddModelError("", "That email already has an account."); return View(vm); }

        // 1. Create the workspace (tenant)
        var tenant = new Tenant { Name = vm.Company };
        _db.Tenants.Add(tenant);
        await _db.SaveChangesAsync();

        // 2. The owner user (the signup account — controls the team)
        var user = new ApplicationUser { UserName = vm.Email, Email = vm.Email, EmailConfirmed = true, FullName = vm.FullName, TenantId = tenant.Id, WorkspaceRole = WorkspaceRole.Owner };
        var res = await _users.CreateAsync(user, vm.Password);
        if (!res.Succeeded)
        {
            _db.Tenants.Remove(tenant); await _db.SaveChangesAsync();
            foreach (var e in res.Errors) ModelState.AddModelError("", e.Description);
            return View(vm);
        }
        await _users.AddToRoleAsync(user, "Customer");

        // 3. A first API key so they can connect a site immediately
        _db.ApiKeys.Add(new ApiKey { TenantId = tenant.Id, Key = ApiKeyGen.New(), Label = "Default" });
        // 4. A starter list
        _db.ContactLists.Add(new ContactList { TenantId = tenant.Id, Name = "Subscribers" });
        await _db.SaveChangesAsync();

        await _signin.SignInAsync(user, isPersistent: true);
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet] public IActionResult Login() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var res = await _signin.PasswordSignInAsync(vm.Email, vm.Password, isPersistent: true, lockoutOnFailure: false);
        if (!res.Succeeded) { ModelState.AddModelError("", "Wrong email or password."); return View(vm); }

        var user = await _users.FindByEmailAsync(vm.Email);
        if (user?.IsPlatformAdmin == true) return RedirectToAction("Index", "Admin");
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout() { await _signin.SignOutAsync(); return RedirectToAction("Index", "Home"); }

    // ── Accepting a team invite (invitee sets their own password) ────────────────
    [HttpGet]
    public async Task<IActionResult> AcceptInvite(string token)
    {
        var inv = await _db.TeamInvites.FirstOrDefaultAsync(i => i.Token == token && !i.Accepted);
        if (inv == null) { ViewBag.Invalid = true; return View(); }
        var tenant = await _db.Tenants.FindAsync(inv.TenantId);
        ViewBag.Email = inv.Email;
        ViewBag.Role = inv.Role.ToString();
        ViewBag.Workspace = tenant?.Name ?? "the workspace";
        ViewBag.Token = token;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptInvite(string token, string fullName, string password)
    {
        var inv = await _db.TeamInvites.FirstOrDefaultAsync(i => i.Token == token && !i.Accepted);
        if (inv == null) { ViewBag.Invalid = true; return View(); }

        var tenant = await _db.Tenants.FindAsync(inv.TenantId);
        ViewBag.Email = inv.Email; ViewBag.Role = inv.Role.ToString();
        ViewBag.Workspace = tenant?.Name ?? "the workspace"; ViewBag.Token = token;

        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        { ModelState.AddModelError("", "Password must be at least 8 characters."); return View(); }
        if (await _users.FindByEmailAsync(inv.Email) != null)
        { ModelState.AddModelError("", "That email already has an account."); return View(); }

        var user = new ApplicationUser
        {
            UserName = inv.Email, Email = inv.Email, EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(fullName) ? inv.Email : fullName.Trim(),
            TenantId = inv.TenantId, WorkspaceRole = inv.Role,
        };
        var res = await _users.CreateAsync(user, password);
        if (!res.Succeeded)
        { foreach (var e in res.Errors) ModelState.AddModelError("", e.Description); return View(); }
        await _users.AddToRoleAsync(user, "Customer");

        inv.Accepted = true;
        await _db.SaveChangesAsync();

        await _signin.SignInAsync(user, isPersistent: true);
        return RedirectToAction("Index", "Dashboard");
    }
}
