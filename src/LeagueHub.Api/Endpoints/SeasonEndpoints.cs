using System.Security.Claims;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using LeagueHub.Api.Lineups;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

public static class SeasonEndpoints
{
    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder user)
    {
        api.MapGet("/leagues/{id:long}/seasons", (long id, AppDb db) => db.Seasons.Where(s => s.LeagueId == id).OrderByDescending(s => s.Id)
            .Select(s => new
            {
                id = s.Id, name = s.Name, startsOn = s.StartsOn, endsOn = s.EndsOn,
                pointsWin = s.PointsWin, pointsDraw = s.PointsDraw, pointsLoss = s.PointsLoss,
                status = s.Status, teamSize = s.TeamSize, benchSize = s.BenchSize
            })
            .ToListAsync());

        user.MapPost("/leagues/{id:long}/seasons", async (long id, SeasonReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            if (!await db.Leagues.AnyAsync(l => l.Id == id && l.OrganizerId == uid)) return SecurityExtensions.NotAllowed();
            var season = new Season { LeagueId = id };
            Fill(season, request);
            db.Seasons.Add(season);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = season.Id });
        });

        // Parametry można zmieniać tylko w przygotowaniu. Zmiana rozmiaru kadry losuje od nowa kadry
        // zaplanowanych meczów sezonu (chronologicznie, żeby działała rotacja).
        user.MapPut("/seasons/{id:long}", async (long id, SeasonReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id && s.League.OrganizerId == uid && s.Status == "preparation");
            if (season is null) return SecurityExtensions.NotAllowed();
            var squadChanged = (season.TeamSize, season.BenchSize) != (request.TeamSize, request.BenchSize);
            Fill(season, request);
            await db.SaveChangesAsync();
            if (squadChanged)
                foreach (var gameId in await db.Games.Where(g => g.SeasonId == id && g.HomeScore == null)
                             .OrderBy(g => g.StartsAt).ThenBy(g => g.Id).Select(g => g.Id).ToListAsync())
                    await LineupService.Draw(db, gameId);
            await transaction.CommitAsync();
            return Results.NoContent();
        });

        // Stan sezonu tylko do przodu: preparation → ongoing → finished.
        user.MapPost("/seasons/{id:long}/advance", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.Seasons
                .Where(s => s.Id == id && s.League.OrganizerId == uid && s.Status != "finished")
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, s => s.Status == "preparation" ? "ongoing" : "finished")));
        });

        // Tabela liczona na bieżąco z meczów sezonu. Obejmuje drużyny, które mają w sezonie jakikolwiek mecz.
        api.MapGet("/seasons/{id:long}/standings", async (long id, AppDb db) =>
        {
            var season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id);
            if (season is null) return Results.Ok(Array.Empty<object>());
            var games = await db.Games.Where(g => g.SeasonId == id)
                .Select(g => new { g.HomeTeamId, Home = g.HomeTeam.Name, g.AwayTeamId, Away = g.AwayTeam.Name, g.HomeScore, g.AwayScore })
                .ToListAsync();

            var table = games
                .SelectMany(g => new[]
                {
                    (Id: g.HomeTeamId, Name: g.Home, For: g.HomeScore, Against: g.AwayScore),
                    (Id: g.AwayTeamId, Name: g.Away, For: g.AwayScore, Against: g.HomeScore)
                })
                .GroupBy(r => (r.Id, r.Name))
                .Select(team =>
                {
                    var played = team.Where(r => r.For is not null).Select(r => (For: r.For!.Value, Against: r.Against!.Value)).ToList();
                    int won = played.Count(r => r.For > r.Against), drawn = played.Count(r => r.For == r.Against), lost = played.Count - won - drawn;
                    return new
                    {
                        id = team.Key.Id, name = team.Key.Name, played = played.Count, won, drawn, lost,
                        goalsFor = played.Sum(r => r.For), goalsAgainst = played.Sum(r => r.Against),
                        points = won * season.PointsWin + drawn * season.PointsDraw + lost * season.PointsLoss
                    };
                })
                .OrderByDescending(r => r.points).ThenByDescending(r => r.goalsFor - r.goalsAgainst)
                .ThenByDescending(r => r.goalsFor).ThenBy(r => r.name);
            return Results.Ok(table);
        });
    }

    private static void Fill(Season season, SeasonReq request)
    {
        season.Name = request.Name!.Trim();
        season.StartsOn = request.StartsOn;
        season.EndsOn = request.EndsOn;
        season.PointsWin = request.PointsWin;
        season.PointsDraw = request.PointsDraw;
        season.PointsLoss = request.PointsLoss;
        season.TeamSize = request.TeamSize;
        season.BenchSize = request.BenchSize;
    }
}
