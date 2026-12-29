namespace LeagueHub.Api.Endpoints;

/// <summary>
/// Drużyny poza ligą w ligach: organizator zaprasza drużynę, jej właściciel (kapitan) przyjmuje albo odrzuca zaproszenie.
/// Po przyjęciu w lidze powstaje drużyna o tej samej nazwie i składzie, a właściciel zostaje jej kapitanem.
/// </summary>
public static class LeagueInvitationEndpoints
{
    public static void Map(RouteGroupBuilder user)
    {
        // Organizator wpisuje nazwę użytkownika kapitana i wybiera jedną z jego drużyn poza ligą.
        user.MapGet("/users/{username}/independent-teams", (string username, AppDb db) => db.IndependentTeams
            .Where(t => t.Owner.Username == username).OrderBy(t => t.Name)
            .Select(t => new { t.Id, t.Name, players = t.Members.Count })
            .ToListAsync());

        user.MapGet("/leagues/{id:long}/invitations", (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return db.LeagueInvitations.Where(i => i.LeagueId == id && i.League.OrganizerId == uid).OrderBy(i => i.CreatedAt)
                .Select(i => new
                {
                    i.Id, team = i.IndependentTeam.Name, captain = i.IndependentTeam.Owner.DisplayName,
                    captainUsername = i.IndependentTeam.Owner.Username, i.CreatedAt
                })
                .ToListAsync();
        });

        user.MapPost("/leagues/{id:long}/invitations", async (long id, LeagueInviteReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            if (!await db.Leagues.AnyAsync(l => l.Id == id && l.OrganizerId == uid))
                return NotAllowed("Tylko organizator ligi może zapraszać drużyny.");
            if (!await db.IndependentTeams.AnyAsync(t => t.Id == request.IndependentTeamId))
                return NotAllowed("Nie ma takiej drużyny poza ligą.");
            if (await db.Teams.AnyAsync(t => t.LeagueId == id && t.IndependentTeamId == request.IndependentTeamId))
                return Conflict("Ta drużyna już gra w tej lidze.");
            if (await db.LeagueInvitations.AnyAsync(i => i.LeagueId == id && i.IndependentTeamId == request.IndependentTeamId))
                return Conflict("Ta drużyna ma już zaproszenie do tej ligi.");
            db.LeagueInvitations.Add(new LeagueInvitation { LeagueId = id, IndependentTeamId = request.IndependentTeamId, InvitedBy = uid });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        user.MapDelete("/leagues/{id:long}/invitations/{invitationId:long}", async (long id, long invitationId, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return Done(await db.LeagueInvitations
                .Where(i => i.Id == invitationId && i.LeagueId == id && i.League.OrganizerId == uid).ExecuteDeleteAsync());
        });

        user.MapPost("/league-invitations/{id:long}/accept", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitation = await db.LeagueInvitations.Where(i => i.Id == id && i.IndependentTeam.OwnerId == uid)
                .Select(i => new { i.LeagueId, TeamId = i.IndependentTeamId, Team = i.IndependentTeam.Name, League = i.League.Name, i.League.OrganizerId })
                .FirstOrDefaultAsync();
            if (invitation is null) return NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");

            if (await db.Teams.AnyAsync(t => t.LeagueId == invitation.LeagueId && t.Name == invitation.Team))
                return Conflict($"W lidze jest już drużyna o nazwie „{invitation.Team}”. Zmień nazwę swojej drużyny i spróbuj ponownie.");
            var busy = await db.IndependentTeamMembers
                .Where(m => m.TeamId == invitation.TeamId && db.TeamMembers.Any(lm => lm.UserId == m.UserId && lm.LeagueId == invitation.LeagueId))
                .OrderBy(m => m.User.DisplayName).Select(m => m.User.DisplayName).ToListAsync();
            if (busy.Count > 0)
                return Conflict($"Ci zawodnicy grają już w innej drużynie tej ligi: {string.Join(", ", busy)}.");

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
            return Results.Ok(new { invitation.LeagueId, teamId = team.Id });
        });

        user.MapPost("/league-invitations/{id:long}/reject", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitation = await db.LeagueInvitations.Where(i => i.Id == id && i.IndependentTeam.OwnerId == uid)
                .Select(i => new { Team = i.IndependentTeam.Name, League = i.League.Name, i.League.OrganizerId })
                .FirstOrDefaultAsync();
            if (invitation is null) return NotAllowed("Zaproszenie nie istnieje lub zostało wycofane.");
            db.LeagueInvitations.Remove(new LeagueInvitation { Id = id });
            db.Notify([invitation.OrganizerId], $"Drużyna {invitation.Team} odrzuciła zaproszenie do ligi {invitation.League}.");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
