using System.Diagnostics;
using System.Security.Claims;
using Lis.Web.Models;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lis.Web.Controllers;

public class HomeController : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => View(new HomeVm
    {
        FullName = User.FindFirstValue(AuthService.ClaimFullName) ?? "",
        ActiveRole = User.FindFirstValue(AuthService.ClaimRole) ?? "",
        Permissions = User.FindAll(AuthService.ClaimPerm).Select(c => c.Value).OrderBy(p => p).ToList(),
    });

    [Route("/Error"), AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    [IgnoreAntiforgeryToken]
    public IActionResult Error() => View(new ErrorVm { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
