using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Admin/Menu"), Authorize(Policy = "perm:menu.manage")]
public class AdminMenuController : Controller
{
    private readonly MenuService _menu;
    private readonly AdminService _admin;
    public AdminMenuController(MenuService menu, AdminService admin) { _menu = menu; _admin = admin; }

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index() => View(new MenuIndexVm { Items = await _menu.ListAsync() });

    [HttpPost("Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        await _menu.DeleteAsync(id, User.Identity!.Name!);
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id)
    {
        var vm = new MenuEditVm { Id = id, Permissions = await _admin.ListPermissionsAsync() };
        if (id == 0) return View(vm);
        var item = await _menu.GetAsync(id);
        if (item is null) return NotFound();
        vm.Item = item;
        return View(vm);
    }

    [HttpPost("Edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Item")] MenuItem item)
    {
        var error = await _menu.SaveAsync(item with { MenuId = id }, User.Identity!.Name!);
        if (error is null) return RedirectToAction(nameof(Index));
        return View(new MenuEditVm { Id = id, Item = item, Error = error, Permissions = await _admin.ListPermissionsAsync() });
    }
}
