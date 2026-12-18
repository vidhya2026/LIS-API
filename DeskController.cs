using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

/// <summary>The front desk: check a walk-in, register the visit, print the slip.</summary>
[Route("Desk")]
public class DeskController : ReportControllerBase
{
    private readonly DeskService _desk;
    private readonly LeadDetailService _leads;
    public DeskController(MgmtReportService svc, DeskService desk, LeadDetailService leads) : base(svc) { _desk = desk; _leads = leads; }

    [HttpGet("Check"), Authorize(Policy = "perm:desk.use")]
    public IActionResult Check() => View(new DeskCheckVm());

    [HttpPost("Check"), Authorize(Policy = "perm:desk.use")]
    public async Task<IActionResult> Check(DeskCheckVm vm)
    {
        vm.Result = await _desk.CheckAsync(vm.Mobile, vm.Email, Actor.From(User).Name);
        return View(vm);
    }

    [HttpGet("Register"), Authorize(Policy = "perm:desk.use")]
    public async Task<IActionResult> Register(string? mobile, string? email)
    {
        var vm = new DeskRegisterVm { Input = { Mobile = mobile, Email = email } };
        await LoadAsync(vm);
        return View(vm);
    }

    [HttpPost("Register"), Authorize(Policy = "perm:desk.use")]
    public async Task<IActionResult> Register([Bind(Prefix = "Input")] RegInput input)
    {
        var (res, error) = await _desk.RegisterAsync(input, Actor.From(User).Name);
        if (res is not null) return RedirectToAction(nameof(Slip), new { id = res.VisitId, registered = true });
        var vm = new DeskRegisterVm { Input = input, Error = error };
        await LoadAsync(vm);
        return View(vm);
    }

    [HttpGet("Slip/{id:int}"), Authorize(Policy = "perm:desk.use")]
    public async Task<IActionResult> Slip(int id, bool registered = false)
    {
        if (await _desk.SlipAsync(id) is not { } s) return NotFound();
        return View(new SlipVm { Slip = s, Registered = registered });
    }

    [HttpGet("Today"), Authorize(Policy = "perm:desk.use")]
    public async Task<IActionResult> Today() => View(new TodayVm { Visits = await _desk.TodayAsync() });

    [HttpGet("Footfall"), Authorize(Policy = "perm:desk.reports")]
    public Task<IActionResult> Footfall(ReportQuery q) => ReportAsync(q, "Footfall report", _desk.FootfallAsync, showFunnel: false);

    [HttpGet("Registrations"), Authorize(Policy = "perm:desk.reports")]
    public Task<IActionResult> Registrations(ReportQuery q) => ReportAsync(q, "Desk registrations", _desk.RegistrationsAsync, showFunnel: false);

    private async Task LoadAsync(DeskRegisterVm vm)
    {
        vm.Options = await _desk.OptionsAsync();
        (vm.Courses, vm.Branches) = await _leads.CourseOptionsAsync();
    }
}
