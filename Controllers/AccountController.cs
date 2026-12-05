using System.ComponentModel.DataAnnotations;
using System.Text;
using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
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
    private readonly IEmailSender _email;

    public AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signin, AppDbContext db, IEmailSender email)
    { _users = users; _signin = signin; _db = db; _email = email; }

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

        // 2. The owner user (the signup account — controls the team). Email starts unconfirmed; we send a
        //    verification link but DON'T block login (a non-blocking banner nudges them to confirm).
        var user = new ApplicationUser { UserName = vm.Email, Email = vm.Email, EmailConfirmed = false, FullName = vm.FullName, TenantId = tenant.Id, WorkspaceRole = WorkspaceRole.Owner };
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

        await SendVerificationEmailAsync(user);
        await _signin.SignInAsync(user, isPersistent: true);
        return RedirectToAction("Index", "Dashboard");
    }

    private async Task SendVerificationEmailAsync(ApplicationUser user)
    {
        try
        {
            var token = await _users.GenerateEmailConfirmationTokenAsync(user);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var link = $"{Request.Scheme}://{Request.Host}/account/confirmemail?userId={Uri.EscapeDataString(user.Id)}&code={code}";
            var html = $@"<div style=""font:15px/1.6 Arial,sans-serif;color:#1c1917"">
<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName ?? "there")}, welcome to Postlys!</p>
<p>Please confirm your email so your sending reputation stays healthy:</p>
<p><a href=""{link}"" style=""display:inline-block;background:#ea580c;color:#fff;text-decoration:none;font-weight:600;padding:11px 20px;border-radius:8px"">Confirm my email</a></p>
<p style=""color:#a8a29e;font-size:12px"">Or paste this link:<br>{link}</p></div>";
            await _email.SendAsync(user.Email ?? "", "Confirm your Postlys email", html, null, "Postlys");
        }
        catch { /* non-blocking — signup still succeeds if the email can't be sent */ }
    }

    [HttpGet]
    public async Task<IActionResult> ConfirmEmail(string? userId, string? code)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code)) { TempData["Err"] = "This confirmation link is invalid."; return RedirectToAction("Index", "Dashboard"); }
        var user = await _users.FindByIdAsync(userId);
        if (user == null) { TempData["Err"] = "This confirmation link is invalid."; return RedirectToAction("Index", "Dashboard"); }
        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code)); }
        catch { TempData["Err"] = "This confirmation link is invalid or expired."; return RedirectToAction("Index", "Dashboard"); }
        var res = await _users.ConfirmEmailAsync(user, token);
        TempData[res.Succeeded ? "Ok" : "Err"] = res.Succeeded ? "Your email is confirmed — thank you!" : "This confirmation link is invalid or expired.";
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendConfirmation()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));
        if (!await _users.IsEmailConfirmedAsync(user)) { await SendVerificationEmailAsync(user); TempData["Ok"] = "Confirmation email sent — check your inbox."; }
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet] public IActionResult Login() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var res = await _signin.PasswordSignInAsync(vm.Email, vm.Password, isPersistent: true, lockoutOnFailure: true);
        if (res.IsLockedOut)
        { ModelState.AddModelError("", "Too many failed attempts — this account is locked for 15 minutes. Reset your password or try again later."); return View(vm); }
        if (res.RequiresTwoFactor) return RedirectToAction(nameof(LoginTwoFactor));
        if (!res.Succeeded) { ModelState.AddModelError("", "Wrong email or password."); return View(vm); }

        var user = await _users.FindByEmailAsync(vm.Email);
        if (user?.IsPlatformAdmin == true) return RedirectToAction("Index", "Admin");
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout() { await _signin.SignOutAsync(); return RedirectToAction("Index", "Home"); }

    /// <summary>End an admin impersonation session and sign back in as the original admin.</summary>
    [Microsoft.AspNetCore.Authorization.Authorize]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StopImpersonating()
    {
        var adminId = User.FindFirst("ImpersonatorAdminId")?.Value;
        if (string.IsNullOrEmpty(adminId)) return RedirectToAction("Index", "Dashboard");
        var admin = await _users.FindByIdAsync(adminId);
        if (admin == null) { await _signin.SignOutAsync(); return RedirectToAction(nameof(Login)); }
        await _signin.SignInAsync(admin, isPersistent: true);
        return Redirect("/admin");
    }

    // ── Two-factor login step (after the password is accepted) ────────────────────
    [HttpGet]
    public async Task<IActionResult> LoginTwoFactor(bool useRecovery = false)
    {
        var user = await _signin.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));
        ViewBag.UseRecovery = useRecovery;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginTwoFactor(string code, bool useRecoveryCode = false)
    {
        var user = await _signin.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));

        Microsoft.AspNetCore.Identity.SignInResult res;
        if (useRecoveryCode)
        {
            // Recovery codes contain a dash that is part of the code — only trim whitespace.
            var recovery = (code ?? "").Trim();
            res = await _signin.TwoFactorRecoveryCodeSignInAsync(recovery);
        }
        else
        {
            var totp = (code ?? "").Replace(" ", "").Replace("-", "");
            res = await _signin.TwoFactorAuthenticatorSignInAsync(totp, isPersistent: true, rememberClient: false);
        }

        if (res.IsLockedOut) { ModelState.AddModelError("", "Too many attempts — try again later."); return View(); }
        if (!res.Succeeded) { ModelState.AddModelError("", useRecoveryCode ? "That recovery code isn't valid." : "That code didn't match. Try again."); ViewBag.UseRecovery = useRecoveryCode; return View(); }

        if (user.IsPlatformAdmin) return RedirectToAction("Index", "Admin");
        return RedirectToAction("Index", "Dashboard");
    }

    // ── Forgot / reset password ──────────────────────────────────────────────────
    [HttpGet] public IActionResult ForgotPassword() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        email = (email ?? "").Trim();
        // Always show the same confirmation, whether or not the account exists (don't leak which emails are registered).
        ViewBag.Sent = true;
        ViewBag.Email = email;
        if (!string.IsNullOrWhiteSpace(email) && email.Contains('@'))
        {
            var user = await _users.FindByEmailAsync(email);
            if (user != null)
            {
                var token = await _users.GeneratePasswordResetTokenAsync(user);
                var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                var link = $"{Request.Scheme}://{Request.Host}/account/resetpassword?email={Uri.EscapeDataString(email)}&code={code}";
                var html = $@"<div style=""font:15px/1.6 Arial,sans-serif;color:#1c1917"">
<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName ?? "there")},</p>
<p>We got a request to reset your Postlys password. Click below to choose a new one — the link is valid for a little while and can be used once.</p>
<p><a href=""{link}"" style=""display:inline-block;background:#ea580c;color:#fff;text-decoration:none;font-weight:600;padding:11px 20px;border-radius:8px"">Reset my password</a></p>
<p style=""color:#78716c;font-size:13px"">If you didn't ask for this, you can safely ignore this email — your password won't change.</p>
<p style=""color:#a8a29e;font-size:12px"">Or paste this link into your browser:<br>{link}</p>
</div>";
                await _email.SendAsync(email, "Reset your Postlys password", html, null, "Postlys");
            }
        }
        return View();
    }

    [HttpGet]
    public IActionResult ResetPassword(string? email, string? code)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
        { ViewBag.Invalid = true; return View(); }
        ViewBag.Email = email;
        ViewBag.Code = code;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string email, string code, string password, string confirmPassword)
    {
        ViewBag.Email = email; ViewBag.Code = code;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
        { ViewBag.Invalid = true; return View(); }
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        { ModelState.AddModelError("", "Password must be at least 8 characters."); return View(); }
        if (password != confirmPassword)
        { ModelState.AddModelError("", "The passwords don't match."); return View(); }

        var user = await _users.FindByEmailAsync(email.Trim());
        if (user == null)   // same generic failure as a bad token — don't reveal the account
        { ModelState.AddModelError("", "This reset link is invalid or has expired. Request a new one."); return View(); }

        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code)); }
        catch { ModelState.AddModelError("", "This reset link is invalid or has expired. Request a new one."); return View(); }

        var res = await _users.ResetPasswordAsync(user, token, password);
        if (!res.Succeeded)
        {
            // Token errors come back here too; keep the message generic.
            var msg = res.Errors.Any(e => e.Code.Contains("Token") || e.Code.Contains("Invalid"))
                ? "This reset link is invalid or has expired. Request a new one."
                : string.Join(" ", res.Errors.Select(e => e.Description));
            ModelState.AddModelError("", msg);
            return View();
        }
        // A successful reset also clears any lockout so a locked-out user regains access.
        await _users.ResetAccessFailedCountAsync(user);
        await _users.SetLockoutEndDateAsync(user, null);
        ViewBag.Done = true;
        return View();
    }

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
