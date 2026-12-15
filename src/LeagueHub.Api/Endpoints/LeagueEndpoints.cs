using System.Security.Claims;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

public static class LeagueEndpoints
{
    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder user)
    {
        user.MapGet("/me/teams", (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return db.TeamMembers.Where(m => m.UserId == uid).OrderBy(m => m.Team.League.Name)
                .Select(m => new { id = m.TeamId, name = m.Team.Name, leagueId = m.LeagueId, league = m.Team.League.Name, isCaptain = m.IsCaptain })
                .ToListAsync();
        });

        api.MapGet("/leagues", (AppDb db) => db.Leagues.OrderBy(l => l.Name)
            .Select(l => new
            {
                id = l.Id, name = l.Name, sport = l.Sport, description = l.Description,
                organizerId = l.OrganizerId, organizer = l.Organizer.DisplayName
            })
            .ToListAsync());

        user.MapPost("/leagues", async (LeagueReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var league = new League { OrganizerId = principal.Uid() };
            Fill(league, request);
            db.Leagues.Add(league);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = league.Id });
        });

        user.MapPut("/leagues/{id:long}", async (long id, LeagueReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var league = await db.Leagues.FirstOrDefaultAsync(l => l.Id == id && l.OrganizerId == uid);
            if (league is null) return SecurityExtensions.NotAllowed();
            Fill(league, request);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        api.MapGet("/leagues/{id:long}/teams", (long id, AppDb db) => db.Teams.Where(t => t.LeagueId == id).OrderBy(t => t.Name)
            .Select(t => new
            {
                id = t.Id, name = t.Name, independentTeamId = t.IndependentTeamId,
                captainId = t.Members.Where(m => m.IsCaptain).Select(m => (long?)m.UserId).FirstOrDefault(),
                captain = t.Members.Where(m => m.IsCaptain).Select(m => m.User.DisplayName).FirstOrDefault(),
                players = t.Members.Count
            })
            .ToListAsync());
    }

    private static void Fill(League league, LeagueReq request)
    {
        league.Name = request.Name!.Trim();
        league.Sport = request.Sport!.Trim();
        league.Description = Check.Text(request.Description);
    }
}
