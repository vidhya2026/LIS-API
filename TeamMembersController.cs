using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

[Route("Team/Members"), Authorize(Policy = "perm:team.manage")]
public class TeamMembersController : Controller
{
    private readonly TeamService _team;
    private readonly AssignService _assign;
    public TeamMembersController(TeamService team, AssignService assign) { _team = team; _assign = assign; }

    [HttpGet("")]
    [HttpGet("Index")]
    public async Task<IActionResult> Index()
    {
        var coordOnly = TeamScope.CoordOnly(User);
        return View(new MembersIndexVm { CoordOnly = coordOnly, Members = await _team.ListMembersAsync(onlyRole: coordOnly ? TeamService.Coordinator : null) });
    }

    // A Coordinators Head works with coordinators only: someone who is also a telecounsellor belongs to the Team Lead.
    private static bool OutOfReach(bool coordOnly, List<string> roles) => coordOnly && (!roles.Contains(TeamService.Coordinator) || roles.Contains(TeamService.Telecounsellor));

    [HttpGet("Edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id)
    {
        var vm = new MemberEditVm { Id = id, CoordOnly = TeamScope.CoordOnly(User) };
        if (id == 0) { vm.IsTelecounsellor = !vm.CoordOnly; vm.IsCoordinator = vm.CoordOnly; return View(vm); }
        var (m, roles) = await _team.GetAsync(id);
        if (m is null) return NotFound();
        if (OutOfReach(vm.CoordOnly, roles)) { TempData["Msg"] = "That person also works as a telecounsellor, so only a Team Lead can change them."; return RedirectToAction(nameof(Index)); }
        vm.Input = m;
        vm.IsTelecounsellor = roles.Contains(TeamService.Telecounsellor);
        vm.IsCoordinator = roles.Contains(TeamService.Coordinator);
        return View(vm);
    }

    [HttpPost("Edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, MemberEditVm vm)
    {
        var actor = Actor.From(User);
        vm.Id = id;
        vm.CoordOnly = TeamScope.CoordOnly(User);
        if (vm.CoordOnly) { vm.IsCoordinator = true; vm.IsTelecounsellor = false; }
        var roleCodes = new List<string>();
        if (vm.IsTelecounsellor) roleCodes.Add(TeamService.Telecounsellor);
        if (vm.IsCoordinator) roleCodes.Add(TeamService.Coordinator);
        var input = vm.Input;
        input.UserId = id;

        if (id != 0)
        {
            var (existing, oldRoles) = await _team.GetAsync(id);
            if (existing is null) return NotFound();
            if (OutOfReach(vm.CoordOnly, oldRoles)) { TempData["Msg"] = "That person also works as a telecounsellor, so only a Team Lead can change them."; return RedirectToAction(nameof(Index)); }
            input.OwnerId = existing.OwnerId;     // never taken from the form
            input.UserName = existing.UserName;

            // Someone leaving a role (disabled, or the role removed) must not strand their open leads. Each role's leads are held under that role's own owner id.
            var owners = await _team.OwnerIdsAsync(id);
            var leaving = new List<(string Role, string Owner, int Open)>();
            foreach (var (role, selected) in new[] { (TeamService.Telecounsellor, vm.IsTelecounsellor), (TeamService.Coordinator, vm.IsCoordinator) })
            {
                if (!existing.IsActive || !oldRoles.Contains(role) || (input.IsActive && selected) || !owners.TryGetValue(role, out var owner)) continue;
                var (r, l) = await _assign.CountOpenAsync(owner);
                if (r + l > 0) { leaving.Add((role, owner, r + l)); if (role == TeamService.Telecounsellor) { vm.OpenRaw = r; vm.OpenLeads = l; } else vm.OpenCoordLeads = l; }
            }
            if (leaving.Count > 0)
            {
                vm.Targets = (await _team.ListAssigneesAsync(TeamService.Telecounsellor)).Where(a => a.UserId != id).ToList();
                vm.CoordTargets = (await _team.ListAssigneesAsync(TeamService.Coordinator)).Where(a => a.UserId != id).ToList();
                if (vm.LeaverAction is not ("move" or "unassign")) { vm.AskLeaver = true; return View(vm); }
                if (vm.LeaverAction == "move" && ((leaving.Any(x => x.Role == TeamService.Telecounsellor) && vm.MoveTo.Count == 0) || (leaving.Any(x => x.Role == TeamService.Coordinator) && vm.MoveToCoord.Count == 0)))
                { vm.AskLeaver = true; vm.Error = "Choose who takes the leads, or send them back to the unassigned pool."; return View(vm); }
                var ownerClaim = User.FindFirst(AuthService.ClaimUniqueId)?.Value is { Length: > 0 } own ? own : actor.Name;
                var moved = 0;
                foreach (var (role, owner, _) in leaving)
                {
                    var targets = vm.LeaverAction == "move" ? (role == TeamService.Telecounsellor ? vm.MoveTo : vm.MoveToCoord) : new List<int>();
                    var res = await _assign.MoveOpenLeadsAsync(owner, targets, ownerClaim, actor.Name, role, TeamScope.Label(User));
                    if (res.Error is not null) { vm.AskLeaver = true; vm.Error = res.Error; return View(vm); }
                    moved += res.Assigned;
                }
                TempData["Msg"] = $"{moved} open leads moved.";
            }
        }

        vm.Error = await _team.SaveAsync(input, roleCodes, vm.NewPassword, actor.Name);
        if (vm.Error is not null) return View(vm);
        TempData["Msg"] = (TempData["Msg"] is string t ? t + " " : "") + $"Saved {input.UserName}.";
        return RedirectToAction(nameof(Index));
    }
}
