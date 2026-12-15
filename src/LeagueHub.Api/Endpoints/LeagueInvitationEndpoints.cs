using System.Security.Claims;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

/// <summary>
/// Drużyny poza ligą w ligach: organizator zaprasza drużynę, jej właściciel (kapitan) przyjmuje albo odrzuca zaproszenie.
/// Po przyjęciu w lidze powstaje drużyna o tej samej nazwie i składzie, a właściciel zostaje jej kapitanem.
/// Organizator może też usunąć drużynę z ligi — wtedy każdy jej zawodnik dostaje powiadomienie.
/// </summary>
public static class LeagueInvitationEndpoints
{
    public static void Map(RouteGroupBuilder user)
    {
        // Organizator wpisuje nazwę użytkownika kapitana i wybiera jedną z jego drużyn poza ligą.
        user.MapGet("/users/{username}/independent-teams", (string username, AppDb db) => db.IndependentTeams
            .Where(t => t.Owner.Username == username).OrderBy(t => t.Name)
            .Select(t => new { id = t.Id, name = t.Name, players = t.Members.Count })
            .ToListAsync());

        user.MapGet("/leagues/{id:long}/invitations", (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return db.LeagueInvitations.Where(i => i.LeagueId == id && i.League.OrganizerId == uid).OrderBy(i => i.CreatedAt)
                .Select(i => new
                {
                    id = i.Id, team = i.IndependentTeam.Name, captain = i.IndependentTeam.Owner.DisplayName,
                    captainUsername = i.IndependentTeam.Owner.Username, createdAt = i.CreatedAt
                })
                .ToListAsync();
        });

        user.MapPost("/leagues/{id:long}/invitations", async (long id, LeagueInviteReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            if (!await db.Leagues.AnyAsync(l => l.Id == id && l.OrganizerId == uid))
                return SecurityExtensions.NotAllowed("Tylko organizator ligi może zapraszać drużyny.");
            if (!await db.IndependentTeams.AnyAsync(t => t.Id == request.IndependentTeamId))
                return SecurityExtensions.NotAllowed("Nie ma takiej drużyny poza ligą.");
            if (await db.Teams.AnyAsync(t => t.LeagueId == id && t.IndependentTeamId == request.IndependentTeamId))
                return SecurityExtensions.Conflict("Ta drużyna już gra w tej lidze.");
            if (await db.LeagueInvitations.AnyAsync(i => i.LeagueId == id && i.IndependentTeamId == request.IndependentTeamId))
                return SecurityExtensions.Conflict("Ta drużyna ma już zaproszenie do tej ligi.");
            db.LeagueInvitations.Add(new LeagueInvitation { LeagueId = id, IndependentTeamId = request.IndependentTeamId, InvitedBy = uid });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapDelete("/leagues/{id:long}/invitations/{invitationId:long}", async (long id, long invitationId, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.LeagueInvitations
                .Where(i => i.Id == invitationId && i.LeagueId == id && i.League.OrganizerId == uid).ExecuteDeleteAsync());
        });

        user.MapPost("/league-invitations/{id:long}/accept", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitation = await db.LeagueInvitations.Where(i => i.Id == id && i.IndependentTeam.OwnerId == uid)
                .Select(i => new { i.LeagueId, TeamId = i.IndependentTeamId, Team = i.IndependentTeam.Name, League = i.League.Name, i.League.OrganizerId })
                .FirstOrDefaultAsync();
            if (invitation is null) return SecurityExtensions.NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");

            if (await db.Teams.AnyAsync(t => t.LeagueId == invitation.LeagueId && t.Name == invitation.Team))
                return SecurityExtensions.Conflict($"W lidze jest już drużyna o nazwie „{invitation.Team}”. Zmień nazwę swojej drużyny i spróbuj ponownie.");
            var busy = await db.IndependentTeamMembers
                .Where(m => m.TeamId == invitation.TeamId && db.TeamMembers.Any(lm => lm.UserId == m.UserId && lm.LeagueId == invitation.LeagueId))
                .OrderBy(m => m.User.DisplayName).Select(m => m.User.DisplayName).ToListAsync();
            if (busy.Count > 0)
                return SecurityExtensions.Conflict($"Ci zawodnicy grają już w innej drużynie tej ligi: {string.Join(", ", busy)}.");

            // Skład kopiowany jednorazowo — późniejsze zmiany w drużynie poza ligą nie zmieniają drużyny ligowej.
            var players = await db.IndependentTeamMembers.Where(m => m.TeamId == invitation.TeamId).Select(m => m.UserId).ToListAsync();
            var team = new Team
            {
                LeagueId = invitation.LeagueId, Name = invitation.Team, IndependentTeamId = invitation.TeamId,
                Members = players.Select(p => new TeamMember { LeagueId = invitation.LeagueId, UserId = p, IsCaptain = p == uid }).ToList()
            };
            db.Teams.Add(team);
            db.LeagueInvitations.Remove(new LeagueInvitation { Id = id });
            db.Notify([invitation.OrganizerId], $"Drużyna {invitation.Team} przyjęła zaproszenie do ligi {invitation.League}.");
            db.Notify(players.Where(p => p != uid), $"Twoja drużyna {invitation.Team} dołączyła do ligi {invitation.League}.");
            await db.SaveChangesAsync();   // jedna transakcja: drużyna, skład, usunięcie zaproszenia, powiadomienia
            return Results.Ok(new { leagueId = invitation.LeagueId, teamId = team.Id });
        });

        user.MapPost("/league-invitations/{id:long}/reject", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitation = await db.LeagueInvitations.Where(i => i.Id == id && i.IndependentTeam.OwnerId == uid)
                .Select(i => new { Team = i.IndependentTeam.Name, League = i.League.Name, i.League.OrganizerId })
                .FirstOrDefaultAsync();
            if (invitation is null) return SecurityExtensions.NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");
            db.LeagueInvitations.Remove(new LeagueInvitation { Id = id });
            db.Notify([invitation.OrganizerId], $"Drużyna {invitation.Team} odrzuciła zaproszenie do ligi {invitation.League}.");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Usunięcie drużyny z ligi (organizator). Rozegrane mecze to historia tabeli, więc drużyna, która je ma, zostaje.
        // Zaplanowane mecze drużyny są usuwane razem z nią, a każdy jej zawodnik dostaje powiadomienie.
        user.MapDelete("/teams/{id:long}", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var team = await db.Teams.Where(t => t.Id == id && t.League.OrganizerId == uid)
                .Select(t => new { t.Name, League = t.League.Name, Players = t.Members.Select(m => m.UserId).ToList() })
                .FirstOrDefaultAsync();
            if (team is null) return SecurityExtensions.NotAllowed();
            var games = db.Games.Where(g => g.HomeTeamId == id || g.AwayTeamId == id);
            if (await games.AnyAsync(g => g.HomeScore != null))
                return SecurityExtensions.Conflict("Drużyna ma rozegrane mecze — usunięcie zmieniłoby historię tabeli, więc nie można jej usunąć z ligi.");

            await using var transaction = await db.Database.BeginTransactionAsync();
            db.Notify(team.Players, $"Drużyna {team.Name} została usunięta z ligi {team.League}.");
            await db.SaveChangesAsync();
            await games.ExecuteDeleteAsync();
            await db.Teams.Where(t => t.Id == id).ExecuteDeleteAsync();
            await transaction.CommitAsync();
            return Results.NoContent();
        });

        // ---------- Powiadomienia: wszystko, co czeka na zalogowanego użytkownika ----------
        user.MapGet("/notifications", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitations = await db.TeamInvitations.Where(i => i.UserId == uid).OrderByDescending(i => i.CreatedAt)
                .Select(i => new { id = i.Id, teamId = i.TeamId, team = i.Team.Name, invitedBy = i.Inviter.DisplayName, createdAt = i.CreatedAt })
                .ToListAsync();
            var leagueInvitations = await db.LeagueInvitations.Where(i => i.IndependentTeam.OwnerId == uid).OrderByDescending(i => i.CreatedAt)
                .Select(i => new
                {
                    id = i.Id, leagueId = i.LeagueId, league = i.League.Name, sport = i.League.Sport, team = i.IndependentTeam.Name,
                    invitedBy = i.Inviter.DisplayName, createdAt = i.CreatedAt
                })
                .ToListAsync();
            var teamInvitations = await db.LeagueTeamInvitations.Where(i => i.UserId == uid).OrderByDescending(i => i.CreatedAt)
                .Select(i => new { id = i.Id, team = i.Team.Name, league = i.League.Name, leagueId = i.LeagueId, invitedBy = i.Inviter.DisplayName, createdAt = i.CreatedAt })
                .ToListAsync();
            var messages = await db.Notifications.Where(n => n.UserId == uid).OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(50)
                .Select(n => new { id = n.Id, message = n.Message, createdAt = n.CreatedAt })
                .ToListAsync();
            return Results.Ok(new { invitations, leagueInvitations, teamInvitations, messages });
        });

        user.MapDelete("/notifications/{id:long}", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.Notifications.Where(n => n.Id == id && n.UserId == uid).ExecuteDeleteAsync());
        });

        user.MapDelete("/notifications", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            await db.Notifications.Where(n => n.UserId == uid).ExecuteDeleteAsync();
            return Results.NoContent();
        });
    }
}
