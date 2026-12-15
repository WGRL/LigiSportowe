using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace LeagueHub.Api.Data;

// Encje odpowiadają tabelom z database/schema.sql (nazwy kolumn: snake_case, zob. AppDb).
// Schemat i ograniczenia (FK, CHECK, unikaty) definiuje schema.sql — EF go nie tworzy ani nie migruje.
// Kolumny created_at/joined_at, których aplikacja nie czyta, nie są tu zmapowane: wypełnia je baza.

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
}

public class League
{
    public long Id { get; set; }
    public long OrganizerId { get; set; }
    public User Organizer { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Sport { get; set; } = "";
    public string? Description { get; set; }
}

public class Season
{
    public long Id { get; set; }
    public long LeagueId { get; set; }
    public League League { get; set; } = null!;
    public string Name { get; set; } = "";
    public DateTime? StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public int PointsWin { get; set; }
    public int PointsDraw { get; set; }
    public int PointsLoss { get; set; }
    public string Status { get; set; } = "preparation";   // preparation → ongoing → finished
    public int? TeamSize { get; set; }                     // null = w kadrze meczu cała drużyna
    public int? BenchSize { get; set; }                    // null = na ławce wszyscy pozostali
}

public class Team
{
    public long Id { get; set; }
    public long LeagueId { get; set; }
    public League League { get; set; } = null!;
    public string Name { get; set; } = "";
    public long? IndependentTeamId { get; set; }           // drużyna poza ligą, z której powstała
    public List<TeamMember> Members { get; set; } = [];
}

[PrimaryKey(nameof(TeamId), nameof(UserId))]
public class TeamMember
{
    public long TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public long LeagueId { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public bool IsCaptain { get; set; }
    public DateTime JoinedAt { get; set; } = DateTime.Now;
}

public class Game
{
    public long Id { get; set; }
    public long SeasonId { get; set; }
    public Season Season { get; set; } = null!;
    public long LeagueId { get; set; }
    public long HomeTeamId { get; set; }
    public Team HomeTeam { get; set; } = null!;
    public long AwayTeamId { get; set; }
    public Team AwayTeam { get; set; } = null!;
    public DateTime StartsAt { get; set; }
    public string? Venue { get; set; }
    public int? HomeScore { get; set; }                    // null = mecz nierozegrany
    public int? AwayScore { get; set; }
    public int? RoundNo { get; set; }                      // null = mecz dodany ręcznie
    public string LineupStrategy { get; set; } = "rotation";
}

[PrimaryKey(nameof(GameId), nameof(UserId))]
public class GameLineup
{
    public long GameId { get; set; }
    public Game Game { get; set; } = null!;
    public long TeamId { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public string Role { get; set; } = "";                 // starter | substitute
    public int Slot { get; set; }
}

public class IndependentTeam
{
    public long Id { get; set; }
    public long OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    public string Name { get; set; } = "";
    public List<IndependentTeamMember> Members { get; set; } = [];
}

[PrimaryKey(nameof(TeamId), nameof(UserId))]
public class IndependentTeamMember
{
    public long TeamId { get; set; }
    public IndependentTeam Team { get; set; } = null!;
    public long UserId { get; set; }
    public User User { get; set; } = null!;
}

/// <summary>Zaproszenie do drużyny poza ligą.</summary>
public class TeamInvitation
{
    public long Id { get; set; }
    public long TeamId { get; set; }
    public IndependentTeam Team { get; set; } = null!;
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public long InvitedBy { get; set; }
    [ForeignKey(nameof(InvitedBy))] public User Inviter { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Zaproszenie drużyny poza ligą do ligi.</summary>
public class LeagueInvitation
{
    public long Id { get; set; }
    public long LeagueId { get; set; }
    public League League { get; set; } = null!;
    public long IndependentTeamId { get; set; }
    public IndependentTeam IndependentTeam { get; set; } = null!;
    public long InvitedBy { get; set; }
    [ForeignKey(nameof(InvitedBy))] public User Inviter { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Zaproszenie zawodnika do drużyny w lidze.</summary>
public class LeagueTeamInvitation
{
    public long Id { get; set; }
    public long TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public long LeagueId { get; set; }
    public League League { get; set; } = null!;
    public long UserId { get; set; }
    public User User { get; set; } = null!;
    public long InvitedBy { get; set; }
    [ForeignKey(nameof(InvitedBy))] public User Inviter { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class Notification
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
