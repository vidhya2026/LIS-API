using System.Security.Claims;
using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Account")]
public class AccountController : Controller
{
    private readonly AuthService _auth;
    public AccountController(AuthService auth) => _auth = auth;

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("Login"), AllowAnonymous]
    public IActionResult Login(string? returnUrl) =>
        User.Identity?.IsAuthenticated == true ? LocalRedirect("/") : View(new LoginVm { ReturnUrl = returnUrl });

    [HttpPost("Login"), AllowAnonymous]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var result = await _auth.LoginAsync(vm.UserName.Trim(), vm.Password, Ip, Request.Headers.UserAgent.ToString());

        // Same message for unknown user / wrong password so usernames can't be probed.
        vm.Error = result.Status switch
        {
            LoginStatus.InvalidCredentials => "Invalid username or password.",
            LoginStatus.Locked => "Too many failed attempts. Try again later.",
            LoginStatus.Disabled => "This account is disabled. Contact the administrator.",
            LoginStatus.NoRoles => "No role is assigned to this account. Contact the administrator.",
            _ => null,
        };
        if (result.Status != LoginStatus.Ok) return View(vm);

        var active = result.Roles!.First(); // default role first
        var principal = await _auth.BuildPrincipalAsync(result.User!, active);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
        await _auth.AuditAsync(result.User!.UserName, result.User.UserId, active.RoleCode, "LOGIN", Ip, Request.Headers.UserAgent.ToString());

        return LocalRedirect(Url.IsLocalUrl(vm.ReturnUrl) ? vm.ReturnUrl! : "/");
    }

    [HttpGet("AccessDenied"), AllowAnonymous]
    public IActionResult AccessDenied() => View();

    [HttpGet("ChangePassword")]
    public IActionResult ChangePassword() => View(new ChangePasswordVm { Forced = User.HasClaim(AuthService.ClaimMustChange, "1") });

    [HttpPost("ChangePassword")]
    public async Task<IActionResult> ChangePassword(ChangePasswordVm vm)
    {
        vm.Forced = User.HasClaim(AuthService.ClaimMustChange, "1");
        if (!ModelState.IsValid || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return View(vm);

        vm.Error = await _auth.ChangePasswordAsync(userId, vm.Current, vm.New);
        if (vm.Error is not null) return View(vm);

        // Re-issue the cookie without the forced-change flag, keeping the same active role.
        var user = await _auth.GetUserAsync(userId);
        var role = (await _auth.GetRolesForUserAsync(userId)).FirstOrDefault(r => r.RoleCode == User.FindFirstValue(AuthService.ClaimRole));
        if (user is null || role is null) return RedirectToAction(nameof(Login));
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, await _auth.BuildPrincipalAsync(user, role));
        await _auth.AuditAsync(user.UserName, userId, role.RoleCode, "PWD_CHANGE", Ip, Request.Headers.UserAgent.ToString());
        return RedirectToAction("Index", "Home");
    }

    [HttpGet("Logout")]
    public IActionResult LogoutGet() => RedirectToAction("Index", "Home");

    [HttpPost("Logout")]
    public async Task<IActionResult> Logout()
    {
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        await _auth.AuditAsync(User.Identity?.Name ?? "", userId == 0 ? null : userId, User.FindFirstValue(AuthService.ClaimRole),
            "LOGOUT", Ip, Request.Headers.UserAgent.ToString());
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("SwitchRole")]
    public IActionResult SwitchRoleGet() => RedirectToAction("Index", "Home");

    /// <summary>Re-issues the cookie for another role the user genuinely holds (checked against the DB, not the old cookie).</summary>
    [HttpPost("SwitchRole")]
    public async Task<IActionResult> SwitchRole(string roleCode)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();

        var user = await _auth.GetUserAsync(userId);
        if (user is null || !user.IsActive) return Forbid();

        var target = (await _auth.GetRolesForUserAsync(userId)).FirstOrDefault(r => r.RoleCode == roleCode);
        if (target is null) return Forbid();

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, await _auth.BuildPrincipalAsync(user, target));
        await _auth.AuditAsync(user.UserName, user.UserId, target.RoleCode, "SWITCH_ROLE", Ip, Request.Headers.UserAgent.ToString());
        return RedirectToAction("Index", "Home");
    }
}
