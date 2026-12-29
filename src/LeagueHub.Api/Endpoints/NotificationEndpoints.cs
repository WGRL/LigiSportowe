namespace LeagueHub.Api.Endpoints;

/// <summary>Powiadomienia: wszystkie zaproszenia i wiadomości, które czekają na zalogowanego użytkownika.</summary>
public static class NotificationEndpoints
{
    public static void Map(RouteGroupBuilder user)
    {
        user.MapGet("/notifications", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var invitations = await db.TeamInvitations.Where(i => i.UserId == uid).OrderByDescending(i => i.CreatedAt)
                .Select(i => new { i.Id, i.TeamId, team = i.Team.Name, invitedBy = i.Inviter.DisplayName, i.CreatedAt })
                .ToListAsync();
            var leagueInvitations = await db.LeagueInvitations.Where(i => i.IndependentTeam.OwnerId == uid).OrderByDescending(i => i.CreatedAt)
                .Select(i => new
                {
                    i.Id, i.LeagueId, league = i.League.Name, i.League.Sport, team = i.IndependentTeam.Name,
                    invitedBy = i.Inviter.DisplayName, i.CreatedAt
                })
                .ToListAsync();
            var teamInvitations = await db.LeagueTeamInvitations.Where(i => i.UserId == uid).OrderByDescending(i => i.CreatedAt)
                .Select(i => new { i.Id, team = i.Team.Name, league = i.League.Name, i.LeagueId, invitedBy = i.Inviter.DisplayName, i.CreatedAt })
                .ToListAsync();
            var messages = await db.Notifications.Where(n => n.UserId == uid).OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(50)
                .Select(n => new { n.Id, n.Message, n.CreatedAt })
                .ToListAsync();
            return Results.Ok(new { invitations, leagueInvitations, teamInvitations, messages });
        });

        user.MapDelete("/notifications/{id:long}", async (long id, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return Done(await db.Notifications.Where(n => n.Id == id && n.UserId == uid).ExecuteDeleteAsync());
        });

        user.MapDelete("/notifications", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            await db.Notifications.Where(n => n.UserId == uid).ExecuteDeleteAsync();
            return Results.NoContent();
        });
    }
}
