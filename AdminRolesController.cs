using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Admin/Roles"), Authorize(Policy = "perm:roles.manage")]
public class AdminRolesController : Controller
{
    private readonly AdminService _admin;
    public AdminRolesController(AdminService admin) => _admin = admin;

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index() => View(new RolesIndexVm { Roles = await _admin.ListRolesAsync() });

    [HttpGet("Permissions/{id:int}")]
    public async Task<IActionResult> Permissions(int id)
    {
        var vm = new RolePermissionsVm { Id = id };
        if (!await LoadAsync(vm)) return NotFound();
        vm.Selected = (await _admin.GetRolePermissionIdsAsync(id)).ToList();
        return View(vm);
    }

    [HttpPost("Permissions/{id:int}")]
    public async Task<IActionResult> Permissions(int id, List<int> selected)
    {
        var vm = new RolePermissionsVm { Id = id, Selected = selected ?? new() };
        vm.Error = await _admin.SaveRolePermissionsAsync(id, vm.Selected, Actor.From(User));
        if (vm.Error is null) return RedirectToAction(nameof(Index));
        await LoadAsync(vm);
        return View(vm);
    }

    private async Task<bool> LoadAsync(RolePermissionsVm vm)
    {
        vm.Role = await _admin.GetRoleAsync(vm.Id);
        vm.Permissions = await _admin.ListPermissionsAsync();
        return vm.Role is not null;
    }
}
