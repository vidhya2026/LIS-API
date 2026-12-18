using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Admin/Users"), Authorize(Policy = "perm:users.manage")]
public class AdminUsersController : Controller
{
    private readonly AdminService _admin;
    public AdminUsersController(AdminService admin) => _admin = admin;

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index(string? q) =>
        View(new UsersIndexVm { Q = q, Users = await _admin.ListUsersAsync(q, Actor.From(User).IsSuperAdmin) });

    [HttpGet("Edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id)
    {
        var vm = new UserEditVm { Id = id, Roles = await LoadRolesAsync() };
        if (id == 0) return View(vm);
        var (user, roleIds, def, owners) = await _admin.GetUserAsync(id);
        if (user is null) return NotFound();
        // A Super Admin account is invisible to anyone who isn't one.
        if (!Actor.From(User).IsSuperAdmin && vm.Roles.Count > 0 && (await _admin.ListRolesAsync()).Any(r => r.RoleCode == "SUPER_ADMIN" && roleIds.Contains(r.RoleId))) return NotFound();
        vm.Input = user; vm.SelectedRoleIds = roleIds; vm.DefaultRoleId = def; vm.OwnerIds = owners;
        return View(vm);
    }

    [HttpPost("Edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Input")] UserEdit input, List<int> selectedRoleIds, int? defaultRoleId, string? newPassword)
    {
        input.UserId = id;
        var vm = new UserEditVm { Id = id, Input = input, SelectedRoleIds = selectedRoleIds ?? new(), DefaultRoleId = defaultRoleId, NewPassword = newPassword };
        // Read the per-role owner ids by hand: dictionary model binding throws on a form that lacks them.
        vm.OwnerIds = Request.Form.Keys.Where(k => k.StartsWith("OwnerIds[") && k.EndsWith("]") && int.TryParse(k[9..^1], out _))
            .ToDictionary(k => int.Parse(k[9..^1]), k => (string?)Request.Form[k].ToString());
        vm.Error = await _admin.SaveUserAsync(input, vm.SelectedRoleIds, defaultRoleId, newPassword, Actor.From(User), vm.OwnerIds);
        if (vm.Error is null) return RedirectToAction(nameof(Index));
        vm.Roles = await LoadRolesAsync();
        return View(vm);
    }

    /// <summary>The roles this person may hand out: Super Admin only for a Super Admin.</summary>
    private async Task<List<RoleInfo>> LoadRolesAsync() =>
        (await _admin.ListRolesAsync()).Where(r => Actor.From(User).IsSuperAdmin || r.RoleCode != "SUPER_ADMIN").ToList();
}
