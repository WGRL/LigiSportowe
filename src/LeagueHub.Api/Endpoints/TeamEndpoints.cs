using System.Security.Claims;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

public static class TeamEndpoints
{
    private record PlayerInvitation(long TeamId, long LeagueId, long InvitedBy, string Team, string League, string Player);

    private static Task<PlayerInvitation?> FindInvitation(AppDb db, long id, long uid) =>
        db.LeagueTeamInvitations.Where(i => i.Id == id && i.UserId == uid)
            .Select(i => new PlayerInvitation(i.TeamId, i.LeagueId, i.InvitedBy, i.Team.Name, i.League.Name, i.User.DisplayName))
            .FirstOrDefaultAsync();

    public static void Map(RouteGroupBuilder user)
    {
        user.MapPost("/leagues/{id:long}/teams", async (long id, NameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            if (!await db.Leagues.AnyAsync(l => l.Id == id && l.OrganizerId == uid)) return SecurityExtensions.NotAllowed();
            var team = new Team { LeagueId = id, Name = request.Name!.Trim() };
            db.Teams.Add(team);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = team.Id });
        });

        user.MapPut("/teams/{id:long}", async (long id, NameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var team = await db.Teams.ManagedBy(principal.Uid()).FirstOrDefaultAsync(t => t.Id == id);
            if (team is null) return SecurityExtensions.NotAllowed();
            team.Name = request.Name!.Trim();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapGet("/teams/{id:long}/players", (long id, AppDb db) => db.TeamMembers.Where(m => m.TeamId == id)
            .OrderByDescending(m => m.IsCaptain).ThenBy(m => m.User.Username)
            .Select(m => new { id = m.UserId, username = m.User.Username, displayName = m.User.DisplayName, isCaptain = m.IsCaptain })
            .ToListAsync());

        // ---------- Zaproszenia zawodników: dodanie do drużyny wymaga akceptacji zawodnika ----------
        user.MapGet("/teams/{id:long}/invitations", (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var managed = db.Teams.ManagedBy(principal.Uid()).Where(t => t.Id == id);
            return db.LeagueTeamInvitations.Where(i => i.TeamId == id && managed.Any()).OrderBy(i => i.CreatedAt)
                .Select(i => new { id = i.UserId, username = i.User.Username, displayName = i.User.DisplayName, createdAt = i.CreatedAt })
                .ToListAsync();
        });

        user.MapPost("/teams/{id:long}/invitations", async (long id, PlayerReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var team = await db.Teams.ManagedBy(uid).FirstOrDefaultAsync(t => t.Id == id);
            if (team is null) return SecurityExtensions.NotAllowed("Zawodników zapraszają kapitan drużyny i organizator ligi.");
            var username = request.Username!.Trim();
            var invitee = await db.Users.FirstOrDefaultAsync(u => u.Username == username);
            if (invitee is null) return SecurityExtensions.NotAllowed("Nie ma użytkownika o takiej nazwie.");
            var current = await db.TeamMembers.Where(m => m.LeagueId == team.LeagueId && m.UserId == invitee.Id)
                .Select(m => new { m.TeamId, m.Team.Name }).FirstOrDefaultAsync();
            if (current is not null)
                return SecurityExtensions.Conflict(current.TeamId == id
                    ? "Ten użytkownik jest już w drużynie."
                    : $"Ten użytkownik gra już w drużynie {current.Name} w tej lidze.");
            if (await db.LeagueTeamInvitations.AnyAsync(i => i.TeamId == id && i.UserId == invitee.Id))
                return SecurityExtensions.Conflict("Ten użytkownik ma już zaproszenie do tej drużyny.");
            db.LeagueTeamInvitations.Add(new LeagueTeamInvitation { TeamId = id, LeagueId = team.LeagueId, UserId = invitee.Id, InvitedBy = uid });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapDelete("/teams/{id:long}/invitations/{userId:long}", async (long id, long userId, ClaimsPrincipal principal, AppDb db) =>
        {
            var managed = db.Teams.ManagedBy(principal.Uid()).Where(t => t.Id == id);
            return SecurityExtensions.Done(await db.LeagueTeamInvitations
                .Where(i => i.TeamId == id && i.UserId == userId && managed.Any()).ExecuteDeleteAsync());
        });

        // Odpowiedź zawodnika. Zapraszający dostaje powiadomienie o przyjęciu albo odrzuceniu.
        user.MapPost("/league-team-invitations/{id:long}/accept", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitation = await FindInvitation(db, id, uid);
            if (invitation is null) return SecurityExtensions.NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");
            // Sprawdzane ponownie, bo zawodnik mógł w międzyczasie dołączyć do innej drużyny tej ligi.
            var other = await db.TeamMembers.Where(m => m.LeagueId == invitation.LeagueId && m.UserId == uid)
                .Select(m => m.Team.Name).FirstOrDefaultAsync();
            if (other is not null)
                return SecurityExtensions.Conflict($"Grasz już w drużynie {other} w tej lidze. Odejdź z niej albo odrzuć zaproszenie.");
            db.TeamMembers.Add(new TeamMember { TeamId = invitation.TeamId, LeagueId = invitation.LeagueId, UserId = uid });
            db.LeagueTeamInvitations.Remove(new LeagueTeamInvitation { Id = id });
            db.Notify([invitation.InvitedBy], $"{invitation.Player} dołączył(a) do drużyny {invitation.Team} (liga {invitation.League}).");
            await db.SaveChangesAsync();   // jedna transakcja: członkostwo, usunięcie zaproszenia, powiadomienie
            return Results.NoContent();
        });

        user.MapPost("/league-team-invitations/{id:long}/reject", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var invitation = await FindInvitation(db, id, principal.Uid());
            if (invitation is null) return SecurityExtensions.NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");
            db.LeagueTeamInvitations.Remove(new LeagueTeamInvitation { Id = id });
            db.Notify([invitation.InvitedBy], $"{invitation.Player} odrzucił(a) zaproszenie do drużyny {invitation.Team} (liga {invitation.League}).");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapDelete("/teams/{id:long}/players/{userId:long}", async (long id, long userId, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await db.Teams.ManagedBy(principal.Uid()).AnyAsync(t => t.Id == id)) return SecurityExtensions.NotAllowed();
            return SecurityExtensions.Done(await db.TeamMembers.Where(m => m.TeamId == id && m.UserId == userId).ExecuteDeleteAsync());
        });

        // Najpierw zdjęcie dotychczasowego kapitana, potem nowy — baza dopuszcza najwyżej jednego naraz.
        user.MapPut("/teams/{id:long}/captain", async (long id, CaptainReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var members = db.TeamMembers.Where(m => m.TeamId == id);
            if (!await members.AnyAsync(m => m.UserId == request.UserId && m.Team.League.OrganizerId == uid))
                return SecurityExtensions.NotAllowed();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await members.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsCaptain, false));
            await members.Where(m => m.UserId == request.UserId).ExecuteUpdateAsync(s => s.SetProperty(m => m.IsCaptain, true));
            await transaction.CommitAsync();
            return Results.NoContent();
        });
    }
}
