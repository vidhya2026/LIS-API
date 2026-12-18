using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

/// <summary>The dates, funnel and state filters shared by every report page.</summary>
public class ReportQuery
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string Funnel { get; set; } = "all";
    public string? State { get; set; }
}

/// <summary>Shared by the management and desk report pages: the filter bar, the print view and the Excel / CSV download of any table on the page.</summary>
public abstract class ReportControllerBase : Controller
{
    protected readonly MgmtReportService Svc;
    protected ReportControllerBase(MgmtReportService svc) => Svc = svc;

    protected async Task<IActionResult> ReportAsync(ReportQuery q, string title, Func<MgmtFilter, Task<List<ReportTable>>> build, bool showStates = false, bool showFunnel = true)
    {
        var from = q.From; var to = q.To;
        if (from is { } a && to is { } b && a > b) (from, to) = (b, a);
        var locked = TeamScope.CoordOnly(User);
        var funnel = q.Funnel ?? "all";
        var filter = new MgmtFilter { From = from, To = to, Funnel = locked ? "2" : funnel is "1" or "2" ? funnel : "all", State = q.State };

        var vm = new ReportVm { ReportTitle = title, From = from, To = to, Funnel = funnel, State = q.State, ShowStates = showStates, ShowFunnel = showFunnel, FunnelLocked = locked };
        vm.Tables = await build(filter);
        if (showStates) vm.StateOptions = await Svc.StateOptionsAsync();

        var format = Request.Query["format"].ToString();
        if (format is "csv" or "xlsx" && int.TryParse(Request.Query["t"], out var i) && i >= 0 && i < vm.Tables.Count)
        {
            var t = vm.Tables[i];
            var name = $"{title.ToLowerInvariant().Replace(' ', '-')}-{i + 1}-{DateTime.UtcNow.AddMinutes(330):yyyyMMdd}";
            return format == "csv"
                ? File(ReportExport.Csv(t), "text/csv; charset=utf-8", name + ".csv")
                : File(ReportExport.Xlsx(t), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx");
        }
        return View("Report", vm);
    }
}
