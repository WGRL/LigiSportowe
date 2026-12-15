using System.Security.Claims;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using LeagueHub.Api.Lineups;
using LeagueHub.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

public static class GameEndpoints
{
    /// <summary>
    /// Mecz, którego kadrę użytkownik może zmienić: przed rozegraniem, w niezakończonym sezonie, jako organizator ligi
    /// (obie drużyny) albo kapitan <paramref name="teamId"/>. teamId = null → obie drużyny naraz (tylko organizator).
    /// </summary>
    private static IQueryable<Game> EditableLineup(AppDb db, long gameId, long uid, long? teamId) =>
        db.Games.Where(g => g.Id == gameId && g.Season.Status != "finished" && g.HomeScore == null
            && (teamId == null || g.HomeTeamId == teamId || g.AwayTeamId == teamId)
            && (g.Season.League.OrganizerId == uid || db.TeamMembers.Any(m => m.TeamId == teamId && m.UserId == uid && m.IsCaptain)));

    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder user)
    {
        api.MapGet("/lineup-templates", () => Results.Ok(new
        {
            strategies = LineupTemplates.Strategies, scheduleSystems = RoundRobin.Systems
        }));

        api.MapGet("/seasons/{id:long}/games", (long id, AppDb db) => db.Games.Where(g => g.SeasonId == id)
            .OrderBy(g => g.StartsAt).ThenBy(g => g.Id)
            .Select(g => new
            {
                id = g.Id, startsAt = g.StartsAt, venue = g.Venue, homeTeamId = g.HomeTeamId, homeTeam = g.HomeTeam.Name,
                awayTeamId = g.AwayTeamId, awayTeam = g.AwayTeam.Name, homeScore = g.HomeScore, awayScore = g.AwayScore,
                round = g.RoundNo, lineupStrategy = g.LineupStrategy
            })
            .ToListAsync());

        // Terminarz „każdy z każdym” z aktualnych drużyn ligi. Kolejność drużyn jest losowana (jak losowanie terminarza).
        // Mecze, które już są w sezonie (zawsze rozegrane, a w trybie "keep" też zaplanowane), zaliczają się jako odbyte pary —
        // dopisywane są tylko brakujące. Każdy nowy mecz od razu dostaje kadry, chronologicznie, więc rotacja działa cały sezon.
        user.MapPost("/seasons/{id:long}/schedule", async (long id, ScheduleReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id && s.League.OrganizerId == uid && s.Status != "finished");
            if (season is null) return SecurityExtensions.NotAllowed();

            var teams = (await db.Teams.Where(t => t.LeagueId == season.LeagueId).Select(t => t.Id).ToListAsync())
                .OrderBy(_ => Random.Shared.Next()).ToList();
            if (teams.Count < 2) return SecurityExtensions.Bad("Do ułożenia terminarza potrzebne są co najmniej 2 drużyny.");

            if (request.Existing is null && await db.Games.AnyAsync(g => g.SeasonId == id))
                return SecurityExtensions.Conflict("Sezon ma już mecze — wybierz, czy je zostawić, czy ułożyć nierozegrane od nowa.");
            if (request.Existing == "replace")
                await db.Games.Where(g => g.SeasonId == id && g.HomeScore == null).ExecuteDeleteAsync();

            var existing = await db.Games.Where(g => g.SeasonId == id).Select(g => new { g.HomeTeamId, g.AwayTeamId, g.RoundNo }).ToListAsync();
            var firstRound = (existing.Max(g => g.RoundNo) ?? 0) + 1;
            var fixtures = RoundRobin.WithoutExisting(RoundRobin.Generate(teams, RoundRobin.System(request.System)!.Legs),
                existing.Select(g => (g.HomeTeamId, g.AwayTeamId)), firstRound);

            var roundStart = request.FirstGameAt;
            foreach (var round in fixtures.GroupBy(f => f.Round))
            {
                var startsAt = roundStart;
                foreach (var fixture in round)
                {
                    var game = new Game
                    {
                        SeasonId = id, LeagueId = season.LeagueId, HomeTeamId = fixture.HomeTeamId, AwayTeamId = fixture.AwayTeamId,
                        StartsAt = startsAt, Venue = Check.Text(request.Venue), RoundNo = fixture.Round, LineupStrategy = request.Strategy
                    };
                    db.Games.Add(game);
                    await db.SaveChangesAsync();
                    await LineupService.Draw(db, game.Id);
                    startsAt = startsAt.AddMinutes(request.GameIntervalMinutes);
                }
                // Turniej jednego dnia: następna kolejka zaczyna się po ostatnim meczu poprzedniej.
                roundStart = request.RoundIntervalDays == 0 ? startsAt : roundStart.AddDays(request.RoundIntervalDays);
            }

            await transaction.CommitAsync();
            return Results.Ok(new { games = fixtures.Count, rounds = fixtures.Select(f => f.Round).Distinct().Count(), kept = existing.Count });
        });

        // Nowy mecz od razu dostaje kadry obu drużyn.
        user.MapPost("/seasons/{id:long}/games", async (long id, GameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id && s.League.OrganizerId == uid && s.Status != "finished");
            if (season is null) return SecurityExtensions.NotAllowed();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var game = new Game { SeasonId = id, LeagueId = season.LeagueId };
            Fill(game, request);
            db.Games.Add(game);
            await db.SaveChangesAsync();   // drużyna spoza ligi sezonu → złożony FK w bazie → 400 (Program.cs)
            await LineupService.Draw(db, game.Id);
            await transaction.CommitAsync();
            return Results.Ok(new { id = game.Id });
        });

        // Edycja tylko nierozegranego meczu. Zmiana drużyn lub sposobu doboru → kadra dobierana od nowa.
        user.MapPut("/games/{id:long}", async (long id, GameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var game = await db.Games.FirstOrDefaultAsync(g => g.Id == id && g.Season.League.OrganizerId == uid
                                                             && g.Season.Status != "finished" && g.HomeScore == null);
            if (game is null) return SecurityExtensions.NotAllowed();
            var redraw = (game.HomeTeamId, game.AwayTeamId, game.LineupStrategy) != (request.HomeTeamId, request.AwayTeamId, request.Strategy);
            await using var transaction = await db.Database.BeginTransactionAsync();
            Fill(game, request);
            await db.SaveChangesAsync();
            if (redraw) await LineupService.Draw(db, id);
            await transaction.CommitAsync();
            return Results.NoContent();
        });

        user.MapDelete("/games/{id:long}", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.Games
                .Where(g => g.Id == id && g.Season.League.OrganizerId == uid && g.Season.Status != "finished" && g.HomeScore == null)
                .ExecuteDeleteAsync());
        });

        // Wyniki wpisuje i poprawia organizator, tylko w trwającym sezonie. Oba puste = cofnięcie wyniku.
        user.MapPut("/games/{id:long}/result", async (long id, ResultReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.Games
                .Where(g => g.Id == id && g.Season.League.OrganizerId == uid && g.Season.Status == "ongoing")
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.HomeScore, request.HomeScore).SetProperty(g => g.AwayScore, request.AwayScore)));
        });

        // Kadry widzą zalogowani — tak jak składy drużyn.
        user.MapGet("/games/{id:long}/lineup", (long id, AppDb db) => db.GameLineups.Where(l => l.GameId == id)
            .OrderBy(l => l.TeamId).ThenBy(l => l.Slot)
            .Select(l => new
            {
                teamId = l.TeamId, userId = l.UserId, username = l.User.Username, displayName = l.User.DisplayName,
                role = l.Role, slot = l.Slot,
                isCaptain = db.TeamMembers.Any(m => m.TeamId == l.TeamId && m.UserId == l.UserId && m.IsCaptain)
            })
            .ToListAsync());

        // Ponowne losowanie przed meczem: organizator (obie lub jedna drużyna) albo kapitan (tylko swoja).
        user.MapPost("/games/{id:long}/lineup/draw", async (long id, DrawReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await EditableLineup(db, id, principal.Uid(), request.TeamId).AnyAsync()) return SecurityExtensions.NotAllowed();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await LineupService.Draw(db, id, request.TeamId, request.Strategy);
            await transaction.CommitAsync();
            return Results.NoContent();
        });

        // Ręczna zmiana kadry jednej drużyny — losowanie jest tylko punktem wyjścia. Te same uprawnienia co przy losowaniu.
        // Limity składu i ławki z parametrów sezonu obowiązują, ale kadra może być niepełna.
        user.MapPut("/games/{id:long}/lineup", async (long id, LineupReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var season = await EditableLineup(db, id, principal.Uid(), request.TeamId)
                .Select(g => new { g.Season.TeamSize, g.Season.BenchSize }).FirstOrDefaultAsync();
            if (season is null) return SecurityExtensions.NotAllowed();
            var (starters, substitutes) = (request.Starters!, request.Substitutes!);   // nie-null po walidacji (LineupReq)
            if (season.TeamSize is { } teamSize && starters.Length > teamSize)
                return SecurityExtensions.Bad($"Pierwszy skład: maks. {teamSize} zawodników.");
            if (season.BenchSize is { } benchSize && substitutes.Length > benchSize)
                return SecurityExtensions.Bad($"Rezerwowi: maks. {benchSize} zawodników.");
            var members = await db.TeamMembers.Where(m => m.TeamId == request.TeamId).Select(m => m.UserId).ToListAsync();
            if (starters.Concat(substitutes).Any(userId => !members.Contains(userId)))
                return SecurityExtensions.Bad("W kadrze mogą być tylko zawodnicy tej drużyny.");

            await using var transaction = await db.Database.BeginTransactionAsync();
            await LineupService.Set(db, id, request.TeamId, starters, substitutes);
            await transaction.CommitAsync();
            return Results.NoContent();
        });
    }

    private static void Fill(Game game, GameReq request)
    {
        game.HomeTeamId = request.HomeTeamId;
        game.AwayTeamId = request.AwayTeamId;
        game.StartsAt = request.StartsAt;
        game.Venue = Check.Text(request.Venue);
        game.LineupStrategy = request.Strategy;
    }
}
