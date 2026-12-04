using MailFlows.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MailFlows.Controllers;

/// <summary>The signed-in user's own account: name, email, password and profile picture.
/// Workspace-level settings live in <see cref="SettingsController"/>; this is the person, not the workspace.</summary>
public class ProfileController : AppBaseController
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signin;
    public ProfileController(AppDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signin)
        : base(db, users) { _users = users; _signin = signin; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "My account";
        ViewBag.User = await _users.GetUserAsync(User);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveProfile(string fullName)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        user.FullName = (fullName ?? "").Trim();
        await _users.UpdateAsync(user);
        TempData["Ok"] = "Your name has been updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeEmail(string email)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        email = (email ?? "").Trim();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        { TempData["Err"] = "Enter a valid email address."; return RedirectToAction(nameof(Index)); }
        if (string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase))
        { TempData["Ok"] = "That's already your email."; return RedirectToAction(nameof(Index)); }

        var existing = await _users.FindByEmailAsync(email);
        if (existing != null && existing.Id != user.Id)
        { TempData["Err"] = "That email is already in use by another account."; return RedirectToAction(nameof(Index)); }

        user.Email = email; user.UserName = email;
        var res = await _users.UpdateAsync(user);
        if (!res.Succeeded) { TempData["Err"] = string.Join(" ", res.Errors.Select(e => e.Description)); return RedirectToAction(nameof(Index)); }
        await _signin.RefreshSignInAsync(user);
        TempData["Ok"] = "Your sign-in email has been changed.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
        { TempData["Err"] = "New password must be at least 8 characters."; return RedirectToAction(nameof(Index)); }
        if (newPassword != confirmPassword)
        { TempData["Err"] = "The new passwords don't match."; return RedirectToAction(nameof(Index)); }

        var res = await _users.ChangePasswordAsync(user, currentPassword ?? "", newPassword);
        if (!res.Succeeded) { TempData["Err"] = string.Join(" ", res.Errors.Select(e => e.Description)); return RedirectToAction(nameof(Index)); }
        await _signin.RefreshSignInAsync(user);
        TempData["Ok"] = "Your password has been changed.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadAvatar(IFormFile? file)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        if (file == null || file.Length == 0) { TempData["Err"] = "Pick an image to upload."; return RedirectToAction(nameof(Index)); }
        if (file.Length > 2 * 1024 * 1024) { TempData["Err"] = "Image too large — keep it under 2 MB."; return RedirectToAction(nameof(Index)); }

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();
        var type = SniffImage(bytes);
        if (type == null) { TempData["Err"] = "That doesn't look like a JPEG, PNG, GIF or WebP image."; return RedirectToAction(nameof(Index)); }

        user.Avatar = bytes; user.AvatarContentType = type;
        await _users.UpdateAsync(user);
        TempData["Ok"] = "Profile picture updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveAvatar()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        user.Avatar = null; user.AvatarContentType = null;
        await _users.UpdateAsync(user);
        TempData["Ok"] = "Profile picture removed.";
        return RedirectToAction(nameof(Index));
    }

    // ── Two-factor authentication (TOTP authenticator app) ───────────────────────
    [HttpGet]
    public async Task<IActionResult> TwoFactor()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        ViewData["Title"] = "Two-factor authentication";
        ViewBag.Enabled = await _users.GetTwoFactorEnabledAsync(user);
        if (!ViewBag.Enabled)
        {
            // Fresh authenticator secret to set up.
            var key = await _users.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrEmpty(key)) { await _users.ResetAuthenticatorKeyAsync(user); key = await _users.GetAuthenticatorKeyAsync(user); }
            ViewBag.Key = key;
            ViewBag.OtpUri = $"otpauth://totp/Postlys:{Uri.EscapeDataString(user.Email ?? "")}?secret={key}&issuer=Postlys&digits=6";
        }
        ViewBag.RecoveryLeft = await _users.CountRecoveryCodesAsync(user);
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EnableTwoFactor(string code)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        var clean = (code ?? "").Replace(" ", "").Replace("-", "");
        var ok = await _users.VerifyTwoFactorTokenAsync(user, _users.Options.Tokens.AuthenticatorTokenProvider, clean);
        if (!ok) { TempData["Err"] = "That code didn't match. Make sure your device's clock is correct and try again."; return RedirectToAction(nameof(TwoFactor)); }
        await _users.SetTwoFactorEnabledAsync(user, true);
        var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        TempData["RecoveryCodes"] = string.Join(" ", codes ?? Enumerable.Empty<string>());
        TempData["Ok"] = "Two-factor authentication is on. Save your recovery codes somewhere safe.";
        return RedirectToAction(nameof(TwoFactor));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableTwoFactor()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        await _users.SetTwoFactorEnabledAsync(user, false);
        await _users.ResetAuthenticatorKeyAsync(user);
        TempData["Ok"] = "Two-factor authentication turned off.";
        return RedirectToAction(nameof(TwoFactor));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegenerateRecoveryCodes()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        if (!await _users.GetTwoFactorEnabledAsync(user)) { TempData["Err"] = "Enable 2FA first."; return RedirectToAction(nameof(TwoFactor)); }
        var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        TempData["RecoveryCodes"] = string.Join(" ", codes ?? Enumerable.Empty<string>());
        TempData["Ok"] = "New recovery codes generated — your old ones no longer work.";
        return RedirectToAction(nameof(TwoFactor));
    }

    /// <summary>Serves the signed-in user's avatar bytes. 404 when none (the UI falls back to initials).</summary>
    [HttpGet("/profile/avatar")]
    public async Task<IActionResult> Avatar()
    {
        var user = await _users.GetUserAsync(User);
        if (user?.Avatar == null || user.Avatar.Length == 0) return NotFound();
        Response.Headers["Cache-Control"] = "private, max-age=60";
        return File(user.Avatar, user.AvatarContentType ?? "image/png");
    }

    /// <summary>Validates an upload by its magic bytes and returns the content type, or null if unsupported.</summary>
    private static string? SniffImage(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
        if (b.Length >= 6 && b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x38) return "image/gif";
        if (b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46
            && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return "image/webp";
        return null;
    }
}
