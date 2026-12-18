using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

/// <summary>Management reports. Each one is the same filter bar over a different set of tables.</summary>
[Route("Mgmt")]
public class MgmtController : ReportControllerBase
{
    public MgmtController(MgmtReportService svc) : base(svc) { }

    [HttpGet("Admissions"), Authorize(Policy = "perm:rpt.admissions")]
    public Task<IActionResult> Admissions(ReportQuery q) => ReportAsync(q, "Admission count", Svc.AdmissionsAsync);

    [HttpGet("Admitted"), Authorize(Policy = "perm:rpt.admitted")]
    public Task<IActionResult> Admitted(ReportQuery q) => ReportAsync(q, "Admitted students", Svc.AdmittedAsync);

    [HttpGet("Applications"), Authorize(Policy = "perm:rpt.applications")]
    public Task<IActionResult> Applications(ReportQuery q) => ReportAsync(q, "Applications", Svc.ApplicationsAsync);

    [HttpGet("Courses"), Authorize(Policy = "perm:rpt.courses")]
    public Task<IActionResult> Courses(ReportQuery q) => ReportAsync(q, "Course and branch report", Svc.CoursesAsync);

    [HttpGet("Daily"), Authorize(Policy = "perm:rpt.daily")]
    public Task<IActionResult> Daily(ReportQuery q) => ReportAsync(q, "Daily report", Svc.DailyAsync, showFunnel: false);

    [HttpGet("Dashboard"), Authorize(Policy = "perm:rpt.dashboard")]
    public Task<IActionResult> Dashboard(ReportQuery q) => ReportAsync(q, "Management dashboard", Svc.DashboardAsync);

    [HttpGet("Referrals"), Authorize(Policy = "perm:rpt.referrals")]
    public Task<IActionResult> Referrals(ReportQuery q) => ReportAsync(q, "Referral and consultant report", Svc.ReferralsAsync);

    [HttpGet("Sources"), Authorize(Policy = "perm:rpt.sources")]
    public Task<IActionResult> Sources(ReportQuery q) => ReportAsync(q, "Source-wise report", Svc.SourcesAsync);

    [HttpGet("States"), Authorize(Policy = "perm:rpt.states")]
    public Task<IActionResult> States(ReportQuery q) => ReportAsync(q, "State and district report", Svc.StatesAsync, showStates: true);

    [HttpGet("Team"), Authorize(Policy = "perm:rpt.team")]
    public Task<IActionResult> Team(ReportQuery q) => ReportAsync(q, "Team performance", Svc.TeamAsync);
}
