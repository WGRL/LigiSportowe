using System.Security.Claims;
using LeagueHub.Api.Contracts;
using LeagueHub.Api.Data;
using LeagueHub.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Endpoints;

/// <summary>
/// Drużyny poza ligą: zakłada je dowolny zalogowany użytkownik (właściciel), który zaprasza innych po nazwie użytkownika.
/// Zaproszony widzi zaproszenie w powiadomieniach i może je przyjąć albo odrzucić.
/// </summary>
public static class IndependentTeamEndpoints
{
    public static void Map(RouteGroupBuilder user)
    {
        user.MapGet("/independent-teams", (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return db.IndependentTeamMembers.Where(m => m.UserId == uid).OrderBy(m => m.Team.Name)
                .Select(m => new
                {
                    id = m.TeamId, name = m.Team.Name, ownerId = m.Team.OwnerId, owner = m.Team.Owner.DisplayName,
                    players = m.Team.Members.Count
                })
                .ToListAsync();
        });

        // Zakładający zostaje właścicielem i pierwszym członkiem drużyny.
        user.MapPost("/independent-teams", async (NameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var team = new IndependentTeam { OwnerId = uid, Name = request.Name!.Trim(), Members = [new() { UserId = uid }] };
            db.IndependentTeams.Add(team);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = team.Id });
        });

        user.MapPut("/independent-teams/{id:long}", async (long id, NameReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.IndependentTeams.Where(t => t.Id == id && t.OwnerId == uid)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Name, request.Name!.Trim())));
        });

        user.MapDelete("/independent-teams/{id:long}", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.IndependentTeams.Where(t => t.Id == id && t.OwnerId == uid).ExecuteDeleteAsync());
        });

        // Skład widzą tylko członkowie drużyny; oczekujące zaproszenia — tylko właściciel.
        user.MapGet("/independent-teams/{id:long}/members", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            if (!await db.IndependentTeamMembers.AnyAsync(m => m.TeamId == id && m.UserId == uid)) return SecurityExtensions.NotAllowed();
            var members = await db.IndependentTeamMembers.Where(m => m.TeamId == id)
                .Select(m => new { id = m.UserId, username = m.User.Username, displayName = m.User.DisplayName, isOwner = m.UserId == m.Team.OwnerId })
                .OrderByDescending(m => m.isOwner).ThenBy(m => m.displayName)
                .ToListAsync();
            var invitations = await db.TeamInvitations.Where(i => i.TeamId == id && i.Team.OwnerId == uid).OrderBy(i => i.CreatedAt)
                .Select(i => new { id = i.UserId, username = i.User.Username, displayName = i.User.DisplayName, createdAt = i.CreatedAt })
                .ToListAsync();
            return Results.Ok(new { members, invitations });
        });

        user.MapPost("/independent-teams/{id:long}/invitations", async (long id, PlayerReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            if (!await db.IndependentTeams.AnyAsync(t => t.Id == id && t.OwnerId == uid))
                return SecurityExtensions.NotAllowed("Tylko właściciel drużyny może zapraszać zawodników.");
            var username = request.Username!.Trim();
            var invitee = await db.Users.FirstOrDefaultAsync(u => u.Username == username);
            if (invitee is null) return SecurityExtensions.NotAllowed("Nie ma użytkownika o takiej nazwie.");
            if (await db.IndependentTeamMembers.AnyAsync(m => m.TeamId == id && m.UserId == invitee.Id))
                return SecurityExtensions.Conflict("Ten użytkownik jest już w drużynie.");
            if (await db.TeamInvitations.AnyAsync(i => i.TeamId == id && i.UserId == invitee.Id))
                return SecurityExtensions.Conflict("Ten użytkownik ma już zaproszenie do tej drużyny.");
            db.TeamInvitations.Add(new TeamInvitation { TeamId = id, UserId = invitee.Id, InvitedBy = uid });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapDelete("/independent-teams/{id:long}/invitations/{userId:long}", async (long id, long userId, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.TeamInvitations
                .Where(i => i.TeamId == id && i.UserId == userId && i.Team.OwnerId == uid).ExecuteDeleteAsync());
        });

        // Właściciel usuwa zawodnika albo zawodnik sam odchodzi. Właściciela nie można usunąć — może usunąć całą drużynę.
        user.MapDelete("/independent-teams/{id:long}/members/{userId:long}", async (long id, long userId, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.IndependentTeamMembers
                .Where(m => m.TeamId == id && m.UserId == userId && m.UserId != m.Team.OwnerId && (m.Team.OwnerId == uid || m.UserId == uid))
                .ExecuteDeleteAsync());
        });

        // ---------- Zaproszenia do drużyny (lista: GET /api/notifications) ----------
        user.MapPost("/invitations/{id:long}/accept", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitation = await db.TeamInvitations.FirstOrDefaultAsync(i => i.Id == id && i.UserId == uid);
            if (invitation is null) return SecurityExtensions.NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");
            if (!await db.IndependentTeamMembers.AnyAsync(m => m.TeamId == invitation.TeamId && m.UserId == uid))
                db.IndependentTeamMembers.Add(new IndependentTeamMember { TeamId = invitation.TeamId, UserId = uid });
            db.TeamInvitations.Remove(invitation);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapPost("/invitations/{id:long}/reject", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return SecurityExtensions.Done(await db.TeamInvitations.Where(i => i.Id == id && i.UserId == uid).ExecuteDeleteAsync(),
                "Zaproszenie nie istnieje lub zostało wycofane.");
        });
    }
}
