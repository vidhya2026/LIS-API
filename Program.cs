using Microsoft.AspNetCore.DataProtection;
using Lis.Web.Cli;
using Lis.Web.Data;
using Lis.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(o =>
{
    // Everything requires a signed-in user unless an action opts out with [AllowAnonymous].
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter());
    // MVC, unlike Razor Pages, does not check anti-forgery tokens on its own. Every POST is checked unless an action opts out.
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddSingleton<Db>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<MasterService>();
builder.Services.AddScoped<LeadService>();
builder.Services.AddScoped<LeadDetailService>();
builder.Services.AddScoped<LeadCreateService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<RawLeadService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<TeamService>();
builder.Services.AddScoped<AssignService>();
builder.Services.AddScoped<PerformanceService>();
builder.Services.AddScoped<DuplicateService>();
builder.Services.AddScoped<TargetService>();
builder.Services.AddScoped<ReportAccessService>();
builder.Services.AddScoped<MgmtReportService>();
builder.Services.AddScoped<ReferralService>();
builder.Services.AddScoped<OverviewService>();
builder.Services.AddScoped<IntakeService>();
builder.Services.AddScoped<DeskService>();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "lis.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.SlidingExpiration = true;
        o.ExpireTimeSpan = TimeSpan.FromMinutes(builder.Configuration.GetValue("Auth:SessionMinutes", 60));
        // Permissions live in the cookie, so re-read them from the database about once a minute. A role or permission change then
        // shows up without signing in again, and a disabled user or a removed role ends the session.
        o.Events.OnValidatePrincipal = async ctx =>
        {
            if (long.TryParse(ctx.Principal?.FindFirst(AuthService.ClaimCheckedAt)?.Value, out var ticks)
                && DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) < TimeSpan.FromMinutes(1)) return;
            try
            {
                var auth = ctx.HttpContext.RequestServices.GetRequiredService<AuthService>();
                var userId = int.Parse(ctx.Principal!.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
                var activeRole = ctx.Principal.FindFirst(AuthService.ClaimRole)?.Value;
                var user = await auth.GetUserAsync(userId);
                var role = (await auth.GetRolesForUserAsync(userId)).FirstOrDefault(r => r.RoleCode == activeRole);
                if (user is not { IsActive: true } || role is null)
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }
                ctx.ReplacePrincipal(await auth.BuildPrincipalAsync(user, role));
                ctx.ShouldRenew = true;
            }
            catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException or TimeoutException)
            {
                // The database is unreachable: keep the session as it is rather than signing everyone out.
                ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>().LogWarning(ex, "Could not refresh permissions");
            }
        };
    });
builder.Services.AddAuthorization();

// Keep the keys that sign cookies and antiforgery tokens on disk, so a restart or app-pool recycle doesn't sign everyone out.
// DataProtection:KeysPath can point anywhere writable; the default is App_Data/keys beside the app.
builder.Services.AddDataProtection()
    .SetApplicationName("PMIST-LIS")
    .PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["DataProtection:KeysPath"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));

var app = builder.Build();

var exit = await Commands.TryRunAsync(args, app.Services);
if (exit is not null) return exit.Value;

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error");

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();

// Accounts flagged by an admin reset must set their own password before using anything else.
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path;
    if (ctx.User.HasClaim(AuthService.ClaimMustChange, "1")
        && !path.StartsWithSegments("/Account/ChangePassword") && !path.StartsWithSegments("/Account/Logout"))
    {
        ctx.Response.Redirect("/Account/ChangePassword");
        return;
    }
    await next();
});

app.UseAuthorization();
app.MapControllers();
Lis.Web.Api.IntakeApi.Map(app);
app.Run();
return 0;
