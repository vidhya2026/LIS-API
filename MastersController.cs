using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Masters"), Authorize(Policy = "perm:masters.manage")]
public class MastersController : Controller
{
    private readonly MasterService _masters;
    public MastersController(MasterService masters) => _masters = masters;

    [HttpGet("")]
    [HttpGet("Index")]
    public IActionResult Index() => View(new MastersIndexVm());

    [HttpGet("Manage/{key}")]
    public async Task<IActionResult> Manage(string key, string? q, int? edit)
    {
        var vm = new MasterManageVm { Key = key, Q = q, Edit = edit };
        return await LoadAsync(vm) ? View(vm) : NotFound();
    }

    [HttpPost("Manage/{key}")]
    public async Task<IActionResult> ManageSave(string key, string? q, int? edit)
    {
        if (MasterService.Find(key) is not { } def) return NotFound();
        var input = def.Cols.ToDictionary(c => c.Name, c => (string?)Request.Form["v_" + c.Name].ToString());
        // An unticked checkbox isn't posted at all, so a Bool column falls back to false.
        var error = await _masters.SaveAsync(def, edit, input, User.Identity!.Name!);
        if (error is null) return RedirectToAction(nameof(Manage), new { key, q });
        var vm = new MasterManageVm { Key = key, Q = q, Edit = edit, Error = error };
        await LoadAsync(vm);
        return View("Manage", vm);
    }

    private async Task<bool> LoadAsync(MasterManageVm vm)
    {
        if (MasterService.Find(vm.Key) is not { } def) return false;
        vm.Def = def;
        vm.Rows = await _masters.ListAsync(def, vm.Q);
        if (vm.Edit is { } id) vm.Current = await _masters.GetAsync(def, id);
        foreach (var lk in def.Cols.Where(c => c.Type == ColType.Lookup).Select(c => c.Lookup!).Distinct())
            vm.Lookups[lk] = await _masters.LookupAsync(lk);
        return true;
    }
}
