using LeagueHub.Api.Data;
using LeagueHub.Api.Endpoints;
using LeagueHub.Api.Infrastructure;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Ustaw ConnectionStrings__Default (zob. run.sh).");

var serverVersion = ServerVersion.AutoDetect(connectionString);   // MySQL czy MariaDB i która wersja — raz przy starcie
builder.Services.AddDbContext<AppDb>(o => o.UseMySql(connectionString, serverVersion).UseSnakeCaseNamingConvention());
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "leaguehub.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h.ContentSecurityPolicy = "default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
    try { await next(); }
    catch (DbUpdateConcurrencyException)
    {
        ctx.Response.StatusCode = 409;
        await ctx.Response.WriteAsJsonAsync(new { message = "Dane zmieniły się w międzyczasie. Odśwież stronę i spróbuj ponownie." });
    }
    // Naruszenie ograniczeń bazy (EF opakowuje błąd MySQL w DbUpdateException): duplikat, zły FK, CHECK.
    catch (Exception e) when (MySqlError(e) is 1062 or 1452 or 3819 or 4025)
    {
        var duplicate = MySqlError(e) == 1062;
        ctx.Response.StatusCode = duplicate ? 409 : 400;
        await ctx.Response.WriteAsJsonAsync(new
        {
            message = duplicate
                ? "Taki wpis już istnieje (zajęta nazwa lub zawodnik ma już drużynę w tej lidze)."
                : "Niespójne dane (np. ta sama drużyna dwa razy lub drużyna spoza ligi)."
        });
    }
});
app.UseDefaultFiles();
// no-cache: przeglądarka przy każdym wczytaniu pyta serwer (ETag), więc po wdrożeniu nie pokazuje starego JS/CSS.
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api");
var user = api.MapGroup("").RequireAuthorization().AddEndpointFilter<ValidationFilter>();
var auth = api.MapGroup("/auth").RequireRateLimiting("auth");

AuthEndpoints.Map(api, auth, user);
LeagueEndpoints.Map(api, user);
SeasonEndpoints.Map(api, user);
TeamEndpoints.Map(user);
IndependentTeamEndpoints.Map(user);
LeagueInvitationEndpoints.Map(user);
GameEndpoints.Map(api, user);

app.Run();

static int? MySqlError(Exception e) => (e as MySqlException ?? e.InnerException as MySqlException)?.Number;
