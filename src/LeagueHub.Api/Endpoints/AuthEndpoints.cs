using System.Security.Claims;
using System.Text.RegularExpressions;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

public static class AuthEndpoints
{
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString(), 12);

    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder auth, RouteGroupBuilder user)
    {
        api.MapGet("/auth/me", async (ClaimsPrincipal principal, AppDb db) =>
        {
            if (principal.Identity?.IsAuthenticated != true)
                return Results.Ok(new { authenticated = false });
            var uid = principal.Uid();
            return Results.Ok(await db.Users.Where(u => u.Id == uid)
                .Select(u => new { authenticated = true, id = u.Id, username = u.Username, displayName = u.DisplayName })
                .FirstAsync());
        });

        auth.MapPost("/register", async (Credentials credentials, AppDb db) =>
        {
            var name = credentials.Username?.Trim() ?? "";
            var displayName = credentials.DisplayName?.Trim() ?? name;
            if (!Regex.IsMatch(name, "^[A-Za-z0-9_.-]{3,32}$"))
                return SecurityExtensions.Bad("Nazwa użytkownika: 3–32 znaki (litery, cyfry, . _ -).");
            if (!Check.Len(displayName, 1, 100))
                return SecurityExtensions.Bad("Nazwa wyświetlana: 1–100 znaków.");
            if (!SecurityExtensions.IsStrongPassword(credentials.Password))
                return SecurityExtensions.Bad("Hasło: co najmniej 8 znaków, w tym 1 wielka litera i 1 cyfra.");
            db.Users.Add(new User { Username = name, DisplayName = displayName, PasswordHash = BCrypt.Net.BCrypt.HashPassword(credentials.Password, 12) });
            await db.SaveChangesAsync();   // zajęta nazwa → unikalny indeks → 409 (Program.cs)
            return Results.Created();
        });

        user.MapPut("/auth/profile", async (DisplayNameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.Users.Where(u => u.Id == uid)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, request.DisplayName!.Trim())),
                "Nie udało się zaktualizować nazwy wyświetlanej.");
        });

        auth.MapPost("/login", async (Credentials credentials, HttpContext context, AppDb db) =>
        {
            var name = credentials.Username?.Trim() ?? "";
            var user = await db.Users.FirstOrDefaultAsync(u => u.Username == name);
            // Nieistniejące konto też przechodzi przez BCrypt — czas odpowiedzi nie zdradza, czy login istnieje.
            if (!BCrypt.Net.BCrypt.Verify(credentials.Password ?? "", user?.PasswordHash ?? DummyHash))
                return Results.Unauthorized();
            await context.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, user!.Id.ToString()), new Claim(ClaimTypes.Name, user.Username)],
                CookieAuthenticationDefaults.AuthenticationScheme)));
            return Results.NoContent();
        });

        api.MapPost("/auth/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync();
            return Results.NoContent();
        });
    }
}
