using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

/// <summary>A telecounsellor's or coordinator's own leads: the lists, one lead, adding, uploading and the personal reports.</summary>
[Route("Leads")]
public class LeadsController : Controller
{
    private readonly LeadService _leads;
    private readonly LeadDetailService _detail;
    private readonly LeadCreateService _create;
    private readonly DashboardService _dashboard;
    private readonly TargetService _targets;
    private readonly ReportService _reports;
    public LeadsController(LeadService leads, LeadDetailService detail, LeadCreateService create, DashboardService dashboard, TargetService targets, ReportService reports)
    { _leads = leads; _detail = detail; _create = create; _dashboard = dashboard; _targets = targets; _reports = reports; }

    private string? Owner => User.FindFirst(AuthService.ClaimUniqueId)?.Value;
    private int Funnel => User.FindFirst(AuthService.ClaimRole)?.Value == TeamService.Coordinator ? 2 : 1;

    // ---- The lists -------------------------------------------------------------------------------------------------------------------

    [HttpGet("")]
    [HttpGet("{view}")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> Index(string view = "today", [Bind(Prefix = "Filter")] LeadFilter? filter = null)
    {
        var vm = new LeadsIndexVm { View = view, Filter = filter ?? new() };
        if (LeadService.Find(view) is not { } found) return NotFound();
        vm.Current = found;

        // Leads are assigned by the legacy user id; an account without one has no leads, so don't run an unscoped query.
        if (string.IsNullOrWhiteSpace(Owner)) { vm.NotLinked = true; return View(vm); }

        vm.Options = await _leads.FilterOptionsAsync();
        vm.Result = await _leads.ListAsync(found, Owner, vm.Filter);
        return View(vm);
    }

    // ---- One lead --------------------------------------------------------------------------------------------------------------------

    [HttpGet("Details/{id}")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> Details(string id, string? back, bool saved = false)
    {
        var vm = new LeadDetailsVm { Id = id, Back = back, Saved = saved };
        return await LoadDetailsAsync(vm) ? View(vm) : NotFound();
    }

    [HttpPost("Details/{id}")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> Details(string id, string? back, [Bind(Prefix = "Input")] LeadUpdate input)
    {
        if (string.IsNullOrWhiteSpace(Owner) || !CanUpdate) return Forbid();
        input.LeadId = id;
        var vm = new LeadDetailsVm { Id = id, Back = back, Input = input };
        vm.Error = await _detail.UpdateAsync(input, Owner);
        if (vm.Error is null) return RedirectToAction(nameof(Details), new { id, back, saved = true });
        return await LoadDetailsAsync(vm) ? View(vm) : NotFound();
    }

    [HttpPost("Details/{id}/Course")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> DetailsCourse(string id, string? back, [Bind(Prefix = "CourseInput")] CourseUpdate courseInput)
    {
        if (string.IsNullOrWhiteSpace(Owner) || !CanUpdate) return Forbid();
        var vm = new LeadDetailsVm { Id = id, Back = back, CourseInput = courseInput };
        vm.CourseError = await _detail.UpdateCourseAsync(id, courseInput, Owner, User.FindFirst(AuthService.ClaimRole)?.Value == "COORDINATOR" ? "Co-ordinator" : "Tele Counsellor");
        if (vm.CourseError is null) return RedirectToAction(nameof(Details), new { id, back, saved = true });
        return await LoadDetailsAsync(vm) ? View("Details", vm) : NotFound();
    }

    private bool CanUpdate => User.HasClaim(AuthService.ClaimPerm, "leads.update.own");

    private async Task<bool> LoadDetailsAsync(LeadDetailsVm vm)
    {
        // Only leads assigned to the signed-in user load; others return null, which the page reports as not found.
        if (string.IsNullOrWhiteSpace(Owner)) return false;
        if (await _detail.GetAsync(vm.Id, Owner) is not { } lead) return false;
        vm.Lead = lead;
        vm.History = await _detail.HistoryAsync(vm.Id);
        vm.Options = await _detail.OptionsAsync();
        (vm.Courses, vm.Branches) = await _detail.CourseOptionsAsync();
        if (vm.CourseInput.Course is null) vm.CourseInput = new CourseUpdate { Course = lead.CourseId, CourseMode = lead.CourseMode, CourseType = lead.CourseTypeValue, Branch1 = lead.Branch1Id, Branch2 = lead.Branch2Id, Branch3 = lead.Branch3Id };
        vm.BackUrl = Url.IsLocalUrl(vm.Back) ? vm.Back! : "/Leads/today";
        vm.CanUpdate = CanUpdate;
        return true;
    }

    // ---- Adding and uploading --------------------------------------------------------------------------------------------------------

    [HttpGet("Add")]
    [Authorize(Policy = "perm:leads.create.own")]
    public async Task<IActionResult> Add() => View(new LeadAddVm { Options = await _create.OptionsAsync() });

    [HttpPost("Add")]
    [Authorize(Policy = "perm:leads.create.own")]
    public async Task<IActionResult> Add([Bind(Prefix = "Input")] NewLead input)
    {
        if (string.IsNullOrWhiteSpace(Owner)) return Forbid();
        var (id, error) = await _create.CreateAsync(input, Owner, Funnel);
        if (error is null) return RedirectToAction(nameof(Details), new { id });
        return View(new LeadAddVm { Input = input, Error = error, Options = await _create.OptionsAsync() });
    }

    [HttpGet("Upload")]
    [Authorize(Policy = "perm:leads.create.own")]
    public IActionResult Upload() => View(new UploadVm());

    [HttpPost("Upload")]
    [Authorize(Policy = "perm:leads.create.own")]
    [RequestSizeLimit(LeadCreateService.MaxUploadBytes + 1024 * 64)]
    public async Task<IActionResult> Upload(IFormFile? file)
    {
        if (string.IsNullOrWhiteSpace(Owner)) return Forbid();
        if (file is null || file.Length == 0) return View(new UploadVm { Result = new(0, 0, new(), "Choose a file first.") });
        if (file.Length > LeadCreateService.MaxUploadBytes) return View(new UploadVm { Result = new(0, 0, new(), "The file is larger than 5 MB.") });
        using var stream = file.OpenReadStream();
        return View(new UploadVm { Result = await _create.UploadAsync(stream, Path.GetFileName(file.FileName), Owner, Funnel) });
    }

    // ---- Dashboard, targets and reports ----------------------------------------------------------------------------------------------

    [HttpGet("Dashboard")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> Dashboard()
    {
        if (string.IsNullOrWhiteSpace(Owner)) return View(new LeadDashboardVm { NotLinked = true });
        return View(new LeadDashboardVm { Data = await _dashboard.GetAsync(Owner) });
    }

    [HttpGet("MyDay")]
    [Authorize(Policy = "perm:targets.view.own")]
    public async Task<IActionResult> MyDay()
    {
        var all = await _targets.ProgressAsync(LeadService.TodayIst());
        return View(new MyDayVm { Total = all.Count, Mine = string.IsNullOrEmpty(Owner) ? null : all.FirstOrDefault(p => p.OwnerId == Owner) });
    }

    [HttpGet("Reports")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> Reports([Bind(Prefix = "Filter")] ReportFilter? filter = null)
    {
        var vm = new LeadReportsVm { Filter = filter ?? new() };
        if (string.IsNullOrWhiteSpace(Owner)) { vm.NotLinked = true; return View(vm); }
        var a = await _leads.FilterOptionsAsync();
        var b = await _create.OptionsAsync();
        vm.Options = new() { ["source"] = a["source"], ["leadStatus"] = a["leadStatus"], ["admissionLevel"] = a["admissionLevel"], ["state"] = b["state"], ["course"] = b["course"], ["branch"] = b["branch"] };
        vm.Data = await _reports.GetAsync(Owner, vm.Filter);
        return View(vm);
    }

    [HttpGet("Reports/Export")]
    [Authorize(Policy = "perm:leads.view.own")]
    public async Task<IActionResult> ReportsExport([Bind(Prefix = "Filter")] ReportFilter? filter = null)
    {
        if (string.IsNullOrWhiteSpace(Owner)) return Forbid();
        var bytes = await _reports.ExportCsvAsync(Owner, filter ?? new());
        return File(bytes, "text/csv", $"my-leads-{LeadService.TodayIst():yyyyMMdd}.csv");
    }
}
