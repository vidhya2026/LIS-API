using System.Text;
using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

/// <summary>Team Lead and Coordinators Head tools: assigning, merging duplicates, targets, referrals and the team's numbers.</summary>
[Route("Team")]
public class TeamController : Controller
{
    private readonly AssignService _assign;
    private readonly TeamService _team;
    private readonly LeadCreateService _create;
    private readonly DuplicateService _dups;
    private readonly LeadDetailService _leads;
    private readonly TargetService _targets;
    private readonly OverviewService _overview;
    private readonly PerformanceService _perf;
    private readonly ReferralService _refs;
    public TeamController(AssignService assign, TeamService team, LeadCreateService create, DuplicateService dups, LeadDetailService leads, TargetService targets,
        OverviewService overview, PerformanceService perf, ReferralService refs)
    { _assign = assign; _team = team; _create = create; _dups = dups; _leads = leads; _targets = targets; _overview = overview; _perf = perf; _refs = refs; }

    // ---- Overview, performance, leaderboard ------------------------------------------------------------------------------------------

    [HttpGet("Overview"), Authorize(Policy = "perm:team.view")]
    public async Task<IActionResult> Overview() => View(new OverviewVm { Data = await _overview.GetAsync() });

    [HttpGet("Performance"), Authorize(Policy = "perm:team.view")]
    public async Task<IActionResult> Performance(DateTime? from, DateTime? to)
    {
        var vm = new PerformanceVm { From = from, To = to, CoordOnly = TeamScope.CoordOnly(User) };
        (vm.Raw, vm.Leads, vm.Coord) = await _perf.LoadAsync(from, to);
        if (vm.CoordOnly) { vm.Raw = new(); vm.Leads = new(); }
        return View(vm);
    }

    [HttpGet("Leaderboard"), Authorize(Policy = "perm:team.leaderboard")]
    public async Task<IActionResult> Leaderboard(DateTime? day)
    {
        var d = (day is { } x && x.Date <= LeadService.TodayIst() ? x : LeadService.TodayIst()).Date;
        return View(new LeaderboardVm { Day = d, Rows = await _targets.ProgressAsync(d) });
    }

    // ---- The team's leads (read-only) and one lead ----------------------------------------------------------------------------------

    [HttpGet("Leads"), Authorize(Policy = "perm:team.view")]
    public async Task<IActionResult> Leads([Bind(Prefix = "Filter")] AssignFilter? filter = null)
    {
        var vm = new TeamLeadsVm { CoordOnly = TeamScope.CoordOnly(User) };
        if (filter is not null) vm.Filter = filter;
        if (vm.CoordOnly) vm.Filter.Pool = "coord";
        else if (vm.Filter.Pool is not ("leads" or "coord")) vm.Filter.Pool = "raw";
        if (!Request.Query.ContainsKey("Filter.Mode") || vm.Filter.Mode is not ("all" or "assigned" or "unassigned")) vm.Filter.Mode = "all";
        vm.Members = await _team.ListAssigneesAsync(vm.CoordOnly ? TeamService.Coordinator : null);
        vm.Options = await _assign.OptionsAsync(vm.Filter.Pool == "raw");
        (vm.Rows, vm.Total) = await _assign.ListAsync(vm.Filter);
        return View(vm);
    }

    /// <summary>Read-only view of a working lead and its full history, for people who manage the team. Reassigning is done on the Assign page.</summary>
    [HttpGet("Lead/{id}"), Authorize(Policy = "perm:team.view")]
    public async Task<IActionResult> Lead(string id)
    {
        if (await _leads.GetForTeamAsync(id, TeamScope.CoordOnly(User) ? 2 : null) is not { } lead) return NotFound();
        return View(new TeamLeadVm { Id = id, Lead = lead, History = await _leads.HistoryAsync(id) });
    }

    // ---- Assigning -------------------------------------------------------------------------------------------------------------------

    [HttpGet("Assign"), Authorize(Policy = "perm:team.assign")]
    public async Task<IActionResult> Assign([Bind(Prefix = "Filter")] AssignFilter? filter = null)
    {
        var vm = new AssignVm();
        if (filter is not null) vm.Filter = filter;
        await LoadAssignAsync(vm);
        return View(vm);
    }

    [HttpPost("Assign"), Authorize(Policy = "perm:team.assign")]
    public async Task<IActionResult> AssignSave(string pool, List<string> ids, List<int> memberIds, string? returnQuery, [Bind(Prefix = "Filter")] AssignFilter? filter = null)
    {
        var actor = Actor.From(User);
        if (TeamScope.CoordOnly(User)) pool = "coord";
        var res = await _assign.AssignAsync(pool, ids, memberIds, User.FindFirst(AuthService.ClaimUniqueId)?.Value is { Length: > 0 } own ? own : actor.Name, actor.Name, TeamScope.Label(User));
        if (res.Error is not null)
        {
            var vm = new AssignVm { Error = res.Error };
            if (filter is not null) vm.Filter = filter;
            await LoadAssignAsync(vm);
            return View("Assign", vm);
        }
        TempData["Msg"] = $"{res.Assigned} lead{(res.Assigned == 1 ? "" : "s")} assigned" + (res.Skipped > 0 ? $", {res.Skipped} skipped (already with that person, or no longer available)." : ".");
        var q = returnQuery is { Length: > 0 } && returnQuery.StartsWith('?') ? returnQuery : "";
        return Redirect("/Team/Assign" + q);
    }

    private async Task LoadAssignAsync(AssignVm vm)
    {
        vm.CoordOnly = TeamScope.CoordOnly(User);
        if (vm.CoordOnly) vm.Filter.Pool = "coord";
        else if (vm.Filter.Pool is not ("leads" or "coord")) vm.Filter.Pool = "raw";
        if (vm.Filter.Mode != "assigned") vm.Filter.Mode = "unassigned";
        vm.Members = await _team.ListAssigneesAsync(vm.Filter.Pool == "coord" ? TeamService.Coordinator : TeamService.Telecounsellor);
        vm.Options = await _assign.OptionsAsync(vm.Filter.Pool == "raw");
        (vm.Rows, vm.Total) = await _assign.ListAsync(vm.Filter);
    }

    // ---- Adding leads ----------------------------------------------------------------------------------------------------------------

    [HttpGet("AddLeads"), Authorize(Policy = "perm:team.assign")]
    public async Task<IActionResult> AddLeads() => View(new AddLeadsVm { Options = await _create.OptionsAsync() });

    [HttpPost("AddLeads/Add"), Authorize(Policy = "perm:team.assign")]
    public async Task<IActionResult> AddLeadsAdd([Bind(Prefix = "Input")] NewLead input)
    {
        var (id, error) = await _create.CreateAsync(input, null, funnel: 2, createdBy: Actor.From(User).Name);
        if (error is null) { TempData["Msg"] = $"Lead {id} added. It is unassigned until you assign it to a coordinator."; return RedirectToAction(nameof(AddLeads)); }
        return View("AddLeads", new AddLeadsVm { Input = input, Error = error, Options = await _create.OptionsAsync() });
    }

    [HttpPost("AddLeads/Upload"), Authorize(Policy = "perm:team.assign")]
    [RequestSizeLimit(LeadCreateService.MaxUploadBytes + 1024 * 64)]
    public async Task<IActionResult> AddLeadsUpload(IFormFile? file)
    {
        var vm = new AddLeadsVm { Options = await _create.OptionsAsync() };
        if (file is null || file.Length == 0) { vm.Result = new(0, 0, new(), "Choose a file first."); return View("AddLeads", vm); }
        if (file.Length > LeadCreateService.MaxUploadBytes) { vm.Result = new(0, 0, new(), "The file is larger than 5 MB."); return View("AddLeads", vm); }
        using var stream = file.OpenReadStream();
        vm.Result = await _create.UploadAsync(stream, Path.GetFileName(file.FileName), null, funnel: 2, createdBy: Actor.From(User).Name);
        return View("AddLeads", vm);
    }

    // ---- Duplicates ------------------------------------------------------------------------------------------------------------------

    [HttpGet("Duplicates"), Authorize(Policy = "perm:team.merge")]
    public async Task<IActionResult> Duplicates(string pool = "raw", int pageNo = 1)
    {
        var vm = new DuplicatesVm { Pool = pool, PageNo = pageNo };
        await LoadDuplicatesAsync(vm);
        return View(vm);
    }

    [HttpPost("Duplicates/Merge"), Authorize(Policy = "perm:team.merge")]
    public async Task<IActionResult> DuplicatesMerge(string pool, string? survivorId, List<string> duplicateIds, int pageNo)
    {
        var vm = new DuplicatesVm { Pool = ScopedPool(pool), PageNo = pageNo };
        if (string.IsNullOrWhiteSpace(survivorId)) { vm.Error = "Choose the lead to keep."; await LoadDuplicatesAsync(vm); return View("Duplicates", vm); }
        var (merged, error) = await _dups.MergeAsync(vm.Pool, survivorId, duplicateIds, Actor.From(User).Name, TeamScope.Label(User));
        if (error is not null) { vm.Error = error; await LoadDuplicatesAsync(vm); return View("Duplicates", vm); }
        TempData["Msg"] = $"{merged} lead{(merged == 1 ? "" : "s")} merged into {survivorId}.";
        return RedirectToAction(nameof(Duplicates), new { pool = vm.Pool, pageNo });
    }

    [HttpPost("Duplicates/Undo"), Authorize(Policy = "perm:team.merge")]
    public async Task<IActionResult> DuplicatesUndo(int mergeId, string pool)
    {
        var vm = new DuplicatesVm { Pool = ScopedPool(pool) };
        var error = await _dups.UndoAsync(mergeId, Actor.From(User).Name, TeamScope.Label(User), TeamScope.CoordOnly(User) ? "coord" : null);
        if (error is not null) { vm.Error = error; await LoadDuplicatesAsync(vm); return View("Duplicates", vm); }
        TempData["Msg"] = "Merge undone.";
        return RedirectToAction(nameof(Duplicates), new { pool = vm.Pool });
    }

    private string ScopedPool(string? pool) => TeamScope.CoordOnly(User) ? "coord" : pool is "leads" or "coord" ? pool : "raw";

    private async Task LoadDuplicatesAsync(DuplicatesVm vm)
    {
        vm.CoordOnly = TeamScope.CoordOnly(User);
        vm.Pool = ScopedPool(vm.Pool);
        (vm.Groups, vm.TotalGroups) = await _dups.FindAsync(vm.Pool, vm.PageNo);
        vm.Recent = await _dups.RecentAsync(onlyPool: vm.CoordOnly ? "coord" : null);
    }

    // ---- Targets ---------------------------------------------------------------------------------------------------------------------

    [HttpGet("Targets"), Authorize(Policy = "perm:team.targets")]
    public async Task<IActionResult> Targets()
    {
        var vm = new TargetsVm();
        await LoadTargetsAsync(vm);
        return View(vm);
    }

    [HttpPost("Targets"), Authorize(Policy = "perm:team.targets")]
    public async Task<IActionResult> TargetsSave(int defCalls, int defAnswered, int defActive)
    {
        var actor = Actor.From(User).Name;
        var error = await _targets.SaveDefaultsAsync(new(defCalls, defAnswered, defActive), actor);
        if (error is null)
        {
            int? Num(string key) => int.TryParse(Request.Form[key].ToString(), out var n) ? n : null;
            var map = new Dictionary<string, TargetOverride>();
            foreach (var m in await _team.ListAssigneesAsync(TeamService.Telecounsellor))
                map[m.OwnerId] = new(Num("c_" + m.OwnerId), Num("a_" + m.OwnerId), Num("n_" + m.OwnerId));
            error = await _targets.SaveOverridesAsync(map, actor);
        }
        if (error is not null)
        {
            var vm = new TargetsVm { Error = error };
            await LoadTargetsAsync(vm);
            return View("Targets", vm);
        }
        TempData["Msg"] = "Targets saved.";
        return RedirectToAction(nameof(Targets));
    }

    private async Task LoadTargetsAsync(TargetsVm vm)
    {
        vm.Defaults = await _targets.DefaultsAsync();
        vm.Overrides = await _targets.OverridesAsync();
        vm.Members = await _team.ListAssigneesAsync(TeamService.Telecounsellor);
    }

    // ---- Referrals -------------------------------------------------------------------------------------------------------------------

    [HttpGet("Referrals"), Authorize(Policy = "perm:referrals.manage")]
    public async Task<IActionResult> Referrals(string? type, string? q) =>
        View(new ReferralsVm { Type = type, Q = q, Rows = await _refs.ListAsync(type, q) });

    [HttpGet("Referrals/Download"), Authorize(Policy = "perm:referrals.manage")]
    public async Task<IActionResult> ReferralsDownload(string? type, string? q)
    {
        var rows = await _refs.ListAsync(type, q);
        var sb = new StringBuilder("Reference Code,Reference Type,Reference Name,Active,Leads\r\n");
        foreach (var r in rows) sb.Append(string.Join(',', new[] { Csv(r.RefCode), Csv(r.RefType), Csv(r.RefName), r.IsActive ? "Yes" : "No", r.Leads.ToString() })).Append("\r\n");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv; charset=utf-8", $"referrals-{DateTime.UtcNow.AddMinutes(330):yyyyMMdd}.csv");
    }

    // Text that starts with = + - @ is prefixed so a spreadsheet never runs it as a formula.
    private static string Csv(string? v)
    {
        v ??= "";
        if (v.Length > 1 && "=+-@".Contains(v[0])) v = "'" + v;
        return v.Contains(',') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    [HttpPost("Referrals/Add"), Authorize(Policy = "perm:referrals.manage")]
    public async Task<IActionResult> ReferralsAdd(string? code, string? type, string? name)
    {
        var error = await _refs.AddAsync(code, type, name, Actor.From(User).Name);
        if (error is null) { TempData["Msg"] = $"Added {code?.Trim()}."; return RedirectToAction(nameof(Referrals)); }
        return View("Referrals", new ReferralsVm { Error = error, Rows = await _refs.ListAsync(null, null) });
    }

    /// <summary>The list filter travels in the query string (Type, Q); the row's own values come from the form.</summary>
    [HttpPost("Referrals/Save"), Authorize(Policy = "perm:referrals.manage")]
    public async Task<IActionResult> ReferralsSave(int id, string? type, string? name, bool active)
    {
        await _refs.UpdateAsync(id, type, name, active, Actor.From(User).Name);
        TempData["Msg"] = "Saved.";
        return RedirectToAction(nameof(Referrals), new { type = Request.Query["Type"].ToString(), q = Request.Query["Q"].ToString() });
    }

    [HttpPost("Referrals/Upload"), Authorize(Policy = "perm:referrals.manage")]
    [RequestSizeLimit(LeadCreateService.MaxUploadBytes + 1024 * 64)]
    public async Task<IActionResult> ReferralsUpload(IFormFile? file)
    {
        var vm = new ReferralsVm();
        if (file is null || file.Length == 0) vm.Result = new(0, 0, new(), "Choose a file first.");
        else if (file.Length > LeadCreateService.MaxUploadBytes) vm.Result = new(0, 0, new(), "The file is larger than 5 MB.");
        else
        {
            using var stream = file.OpenReadStream();
            vm.Result = await _refs.UploadAsync(stream, Path.GetFileName(file.FileName), Actor.From(User).Name);
        }
        vm.Rows = await _refs.ListAsync(null, null);
        return View("Referrals", vm);
    }
}
