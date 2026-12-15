using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Data;

/// <summary>Kontekst EF Core: jedna instancja na żądanie HTTP (rejestracja w Program.cs).</summary>
public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<League> Leagues => Set<League>();
    public DbSet<Season> Seasons => Set<Season>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameLineup> GameLineups => Set<GameLineup>();
    public DbSet<IndependentTeam> IndependentTeams => Set<IndependentTeam>();
    public DbSet<IndependentTeamMember> IndependentTeamMembers => Set<IndependentTeamMember>();
    public DbSet<TeamInvitation> TeamInvitations => Set<TeamInvitation>();
    public DbSet<LeagueInvitation> LeagueInvitations => Set<LeagueInvitation>();
    public DbSet<LeagueTeamInvitation> LeagueTeamInvitations => Set<LeagueTeamInvitation>();
    public DbSet<Notification> Notifications => Set<Notification>();

    /// <summary>Dodaje powiadomienie informacyjne dla każdego odbiorcy; zapisuje je najbliższe SaveChanges.</summary>
    public void Notify(IEnumerable<long> recipients, string message) =>
        Notifications.AddRange(recipients.Select(userId => new Notification
        {
            UserId = userId, Message = message.Length > 300 ? message[..300] : message
        }));
}

public static class Permissions
{
    /// <summary>Drużyny, którymi użytkownik może zarządzać: organizator ligi albo kapitan drużyny.</summary>
    public static IQueryable<Team> ManagedBy(this IQueryable<Team> teams, long uid) =>
        teams.Where(t => t.League.OrganizerId == uid || t.Members.Any(m => m.UserId == uid && m.IsCaptain));
}
