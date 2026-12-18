using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Admin")]
public class AdminController : Controller
{
    private readonly AdminService _admin;
    private readonly ReportAccessService _access;
    public AdminController(AdminService admin, ReportAccessService access) { _admin = admin; _access = access; }

    [HttpGet("Audit"), Authorize(Policy = "perm:audit.view")]
    public async Task<IActionResult> Audit(string? u) =>
        View(new AuditVm { U = u, Logins = await _admin.RecentLoginsAsync(u), Changes = await _admin.RecentAdminChangesAsync() });

    [HttpGet("Settings"), Authorize(Policy = "perm:settings.manage")]
    public async Task<IActionResult> Settings(bool saved = false) =>
        View(new SettingsVm { Saved = saved, Settings = await _admin.ListSettingsAsync() });

    [HttpPost("Settings"), Authorize(Policy = "perm:settings.manage")]
    public async Task<IActionResult> SettingsSave()
    {
        // Only keys that already exist are updated; the service ignores anything else.
        var values = Request.Form.Where(kv => kv.Key.StartsWith("s_")).ToDictionary(kv => kv.Key[2..], kv => (string?)kv.Value.ToString());
        await _admin.SaveSettingsAsync(values, User.Identity!.Name!);
        return RedirectToAction(nameof(Settings), new { saved = true });
    }

    // ---- Which reports each role and user may open -----------------------------------------------------------------------------------

    [HttpGet("Reports"), Authorize(Policy = "perm:reports.manage")]
    public async Task<IActionResult> Reports()
    {
        var (reports, roles, users, access) = await _access.LoadAsync();
        return View(new ReportAccessVm { Reports = reports, Roles = roles, Users = users, Access = access });
    }

    [HttpPost("Reports"), Authorize(Policy = "perm:reports.manage")]
    public async Task<IActionResult> ReportsSave()
    {
        var (reports, _, _, _) = await _access.LoadAsync();
        List<int> Ids(string key) => Request.Form[key].Select(v => int.TryParse(v, out var n) ? n : 0).Where(n => n > 0).ToList();
        var grants = reports.ToDictionary(r => r.Code, r => (Ids("role_" + r.Code), Ids("user_" + r.Code)));
        await _access.SaveAsync(grants, Actor.From(User).Name);
        TempData["Msg"] = "Report access saved.";
        return RedirectToAction(nameof(Reports));
    }
}
