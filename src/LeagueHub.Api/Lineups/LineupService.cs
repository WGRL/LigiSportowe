using LeagueHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Lineups;

public static class LineupService
{
    /// <summary>
    /// Dobiera od nowa kadrę meczu (dla obu drużyn albo tylko <paramref name="teamId"/>) i zapisuje ją.
    /// Wywoływać w transakcji, po sprawdzeniu uprawnień. <paramref name="strategyOverride"/> nie jest zapisywany w meczu.
    /// </summary>
    public static async Task Draw(AppDb db, long gameId, long? teamId = null, string? strategyOverride = null)
    {
        var game = await db.Games.Where(g => g.Id == gameId)
            .Select(g => new { g.SeasonId, g.HomeTeamId, g.AwayTeamId, g.LineupStrategy, g.Season.TeamSize, g.Season.BenchSize })
            .FirstAsync();
        var size = new SquadSize(game.TeamSize, game.BenchSize);
        var strategy = LineupTemplates.Strategy(strategyOverride ?? game.LineupStrategy) ?? LineupTemplates.Strategy(LineupTemplates.DefaultStrategy)!;

        await db.GameLineups.Where(l => l.GameId == gameId && (teamId == null || l.TeamId == teamId)).ExecuteDeleteAsync();

        foreach (var team in new[] { game.HomeTeamId, game.AwayTeamId }.Where(t => teamId is null || t == teamId))
        {
            // Występy zawodnika w tej drużynie w pozostałych meczach sezonu — kryterium dla rotacji i „podstawowego składu”.
            var seasonLineups = db.GameLineups.Where(l => l.TeamId == team && l.Game.SeasonId == game.SeasonId && l.GameId != gameId);
            var candidates = await db.TeamMembers.Where(m => m.TeamId == team)
                .Select(m => new SquadCandidate
                {
                    UserId = m.UserId, IsCaptain = m.IsCaptain, JoinedAt = m.JoinedAt,
                    Starts = seasonLineups.Count(l => l.UserId == m.UserId && l.Role == "starter"),
                    Appearances = seasonLineups.Count(l => l.UserId == m.UserId)
                })
                .ToListAsync();

            var picks = LineupSelector.Select(candidates, size, strategy, Random.Shared);
            db.GameLineups.AddRange(picks.Select(p => new GameLineup
            {
                GameId = gameId, TeamId = team, UserId = p.UserId, Role = p.Starter ? "starter" : "substitute", Slot = p.Slot
            }));
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Zapisuje kadrę drużyny ustawioną ręcznie (najpierw pierwszy skład, potem rezerwowi). Wywoływać w transakcji.</summary>
    public static async Task Set(AppDb db, long gameId, long teamId, IEnumerable<long> starters, IEnumerable<long> substitutes)
    {
        await db.GameLineups.Where(l => l.GameId == gameId && l.TeamId == teamId).ExecuteDeleteAsync();
        db.GameLineups.AddRange(starters.Select(userId => (userId, Role: "starter"))
            .Concat(substitutes.Select(userId => (userId, Role: "substitute")))
            .Select((p, i) => new GameLineup { GameId = gameId, TeamId = teamId, UserId = p.userId, Role = p.Role, Slot = i + 1 }));
        await db.SaveChangesAsync();
    }
}
