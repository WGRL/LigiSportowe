namespace LeagueHub.Api.Endpoints;

public static class LeagueEndpoints
{
    public static void Map(IEndpointRouteBuilder api, RouteGroupBuilder user)
    {
        user.MapGet("/me/teams", (ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            return db.TeamMembers.Where(m => m.UserId == uid).OrderBy(m => m.Team.League.Name)
                .Select(m => new { id = m.TeamId, m.Team.Name, m.LeagueId, league = m.Team.League.Name, m.IsCaptain })
                .ToListAsync();
        });

        api.MapGet("/leagues", (AppDb db) => db.Leagues.OrderBy(l => l.Name)
            .Select(l => new
            {
                l.Id, l.Name, l.Sport, l.Description,
                l.OrganizerId, organizer = l.Organizer.DisplayName
            })
            .ToListAsync());

        user.MapPost("/leagues", async (LeagueReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var league = new League { OrganizerId = principal.Uid() };
            Fill(league, request);
            db.Leagues.Add(league);
            await db.SaveChangesAsync();
            return Results.Ok(new { league.Id });
        });

        user.MapPut("/leagues/{id:long}", async (long id, LeagueReq request, ClaimsPrincipal principal, AppDb db) =>
        {
            var uid = principal.Uid();
            var league = await db.Leagues.FirstOrDefaultAsync(l => l.Id == id && l.OrganizerId == uid);
            if (league is null) return NotAllowed();
            Fill(league, request);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        api.MapGet("/leagues/{id:long}/teams", (long id, AppDb db) => db.Teams.Where(t => t.LeagueId == id).OrderBy(t => t.Name)
            .Select(t => new
            {
                t.Id, t.Name, t.IndependentTeamId,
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
