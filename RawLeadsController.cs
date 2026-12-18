using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("RawLeads"), Authorize(Policy = "perm:rawleads.view.own")]
public class RawLeadsController : Controller
{
    private readonly RawLeadService _raw;
    public RawLeadsController(RawLeadService raw) => _raw = raw;

    private string? Owner => User.FindFirst(AuthService.ClaimUniqueId)?.Value;
    private bool CanUpdate => User.HasClaim(AuthService.ClaimPerm, "rawleads.update.own");

    [HttpGet("")]
    [HttpGet("{view}")]
    public async Task<IActionResult> Index(string view = "today", [Bind(Prefix = "Filter")] RawFilter? filter = null)
    {
        var vm = new RawIndexVm { View = view, Filter = filter ?? new() };
        if (RawLeadService.Find(view) is not { } found) return NotFound();
        vm.Current = found;
        if (string.IsNullOrWhiteSpace(Owner)) { vm.NotLinked = true; return View(vm); }
        vm.Options = await _raw.FilterOptionsAsync();
        (vm.Rows, vm.Total) = await _raw.ListAsync(found, Owner, vm.Filter);
        return View(vm);
    }

    [HttpPost("Reopen")]
    public async Task<IActionResult> Reopen(int sno, string view = "today")
    {
        if (string.IsNullOrWhiteSpace(Owner)) return Forbid();
        var error = await _raw.ReopenAsync(sno, Owner);
        TempData[error is null ? "Msg" : "Err"] = error ?? $"Raw lead {sno} reopened. It is due for a call today.";
        return RedirectToAction(nameof(Index), new { view });
    }

    [HttpGet("Details/{sno:int}")]
    public async Task<IActionResult> Details(int sno, string? back, bool saved = false, bool promoted = false)
    {
        var vm = new RawDetailsVm { Sno = sno, Back = back, Saved = saved, Promoted = promoted };
        if (!await LoadAsync(vm)) return NotFound();
        // Pre-fill the editable student fields with what is stored.
        var l = vm.Lead;
        vm.Input = new RawLeadUpdate
        {
            Name = l.Name, EmailId = l.EmailId, PhoneNo = l.PhoneNo, AlternateMobileNo = l.AlternateMobileNo, State = l.State, City = l.City,
            ClassStudy = l.ClassStudy, School = l.School, GroupName = l.GroupName, LeadStatus = l.LeadStatus, DuplicateRemarks = l.DuplicateRemarks,
        };
        return View(vm);
    }

    [HttpPost("Details/{sno:int}")]
    public async Task<IActionResult> Details(int sno, string? back, [Bind(Prefix = "Input")] RawLeadUpdate input)
    {
        // The permission is checked here because the read permission on the class covers both pages.
        if (!CanUpdate || string.IsNullOrWhiteSpace(Owner)) return Forbid();
        input.Sno = sno;
        var wasActive = (await _raw.GetAsync(sno, Owner))?.LeadStatus == "Active";
        var vm = new RawDetailsVm { Sno = sno, Back = back, Input = input };
        vm.Error = await _raw.UpdateAsync(input, Owner);
        if (vm.Error is null) return RedirectToAction(nameof(Details), new { sno, back, saved = true, promoted = input.LeadStatus == "Active" && !wasActive });
        return await LoadAsync(vm) ? View(vm) : NotFound();
    }

    private async Task<bool> LoadAsync(RawDetailsVm vm)
    {
        if (string.IsNullOrWhiteSpace(Owner)) return false;
        if (await _raw.GetAsync(vm.Sno, Owner) is not { } lead) return false;
        vm.Lead = lead;
        vm.History = await _raw.HistoryAsync(vm.Sno);
        vm.Options = await _raw.FilterOptionsAsync();
        vm.BackUrl = Url.IsLocalUrl(vm.Back) ? vm.Back! : "/RawLeads/today";
        vm.CanUpdate = CanUpdate;
        return true;
    }
}
