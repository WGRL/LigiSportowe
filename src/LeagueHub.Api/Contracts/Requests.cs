using LeagueHub.Api.Lineups;
using LeagueHub.Api.Scheduling;

namespace LeagueHub.Api.Contracts;

public interface IValid
{
    string? Error();
}

public static class Check
{
    public static bool Len(string? value, int min, int max) =>
        (value?.Trim().Length ?? 0) is var length && length >= min && length <= max;

    /// <summary>Tekst opcjonalny do zapisu: przycięty, a pusty zamieniony na null.</summary>
    public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public record Credentials(string? Username, string? Password, string? DisplayName = null);

public record DisplayNameReq(string? DisplayName) : IValid
{
    public string? Error() => Check.Len(DisplayName, 1, 100) ? null : "Nazwa wyświetlana: 1–100 znaków.";
}

public record NameReq(string? Name) : IValid
{
    public string? Error() => Check.Len(Name, 1, 60) ? null : "Nazwa: 1–60 znaków.";
}

public record PlayerReq(string? Username) : IValid
{
    public string? Error() => Check.Len(Username, 3, 32) ? null : "Podaj nazwę użytkownika zawodnika.";
}

public record CaptainReq(long UserId);

public record LeagueInviteReq(long IndependentTeamId) : IValid
{
    public string? Error() => IndependentTeamId > 0 ? null : "Wybierz drużynę do zaproszenia.";
}

public record LeagueReq(string? Name, string? Sport, string? Description) : IValid
{
    public string? Error() => Check.Len(Name, 1, 100) && Check.Len(Sport, 1, 60) && Check.Len(Description, 0, 500)
        ? null : "Nazwa (1–100 znaków) i dyscyplina (1–60) są wymagane, opis do 500 znaków.";
}

/// <summary>TeamSize/BenchSize — opcjonalny rozmiar kadry meczowej (pierwszy skład / maks. rezerwowych); null = bez ograniczeń.</summary>
public record SeasonReq(string? Name, DateTime? StartsOn, DateTime? EndsOn, int PointsWin, int PointsDraw, int PointsLoss,
    int? TeamSize = null, int? BenchSize = null) : IValid
{
    public string? Error() =>
        !Check.Len(Name, 1, 80) ? "Nazwa sezonu: 1–80 znaków."
        : StartsOn > EndsOn ? "Koniec sezonu nie może być przed początkiem."
        : PointsLoss < 0 || PointsDraw < PointsLoss || PointsWin < PointsDraw || PointsWin > 10
            ? "Punkty: 0–10, zwycięstwo ≥ remis ≥ porażka."
        : TeamSize is < 1 or > 50 ? "Liczba zawodników w składzie: 1–50."
        : BenchSize is < 0 or > 50 ? "Liczba rezerwowych: 0–50."
        : BenchSize is not null && TeamSize is null ? "Limit rezerwowych wymaga podania liczby zawodników w składzie." : null;
}

public record GameReq(long HomeTeamId, long AwayTeamId, DateTime StartsAt, string? Venue,
    string? LineupStrategy = null) : IValid
{
    public string Strategy => LineupStrategy ?? LineupTemplates.DefaultStrategy;

    public string? Error() =>
        HomeTeamId <= 0 || AwayTeamId <= 0 || HomeTeamId == AwayTeamId ? "Wybierz dwie różne drużyny."
        : StartsAt == default ? "Podaj termin meczu."
        : !Check.Len(Venue, 0, 120) ? "Miejsce: do 120 znaków."
        : LineupTemplates.Strategy(Strategy) is null ? "Nieznany sposób doboru zawodników." : null;
}

/// <summary>
/// Generowanie terminarza sezonu z aktualnych drużyn ligi. Existing — co zrobić z meczami, które już są w sezonie:
/// "keep" = zostaw je i dopisz brakujące pary, "replace" = usuń nierozegrane i ułóż je od nowa (rozegrane zostają zawsze).
/// </summary>
public record ScheduleReq(string? System, DateTime FirstGameAt, int RoundIntervalDays, int GameIntervalMinutes, string? Venue,
    string? LineupStrategy = null, string? Existing = null) : IValid
{
    public string Strategy => LineupStrategy ?? LineupTemplates.DefaultStrategy;

    public string? Error() =>
        RoundRobin.System(System) is null ? "Wybierz system rozgrywek."
        : FirstGameAt == default ? "Podaj termin pierwszego meczu."
        : RoundIntervalDays is < 0 or > 60 ? "Odstęp między kolejkami: 0–60 dni."
        : GameIntervalMinutes is < 0 or > 1440 ? "Odstęp między meczami kolejki: 0–1440 minut."
        : RoundIntervalDays == 0 && GameIntervalMinutes == 0 ? "Turniej jednego dnia (0 dni między kolejkami) wymaga odstępu między meczami."
        : !Check.Len(Venue, 0, 120) ? "Miejsce: do 120 znaków."
        : Existing is not (null or "keep" or "replace") ? "Nieznana opcja dla istniejących meczów."
        : LineupTemplates.Strategy(Strategy) is null ? "Nieznany sposób doboru zawodników." : null;
}

/// <summary>Ponowne losowanie kadry: TeamId = null → obie drużyny (tylko organizator).</summary>
public record DrawReq(long? TeamId, string? Strategy) : IValid
{
    public string? Error() => Strategy is not null && LineupTemplates.Strategy(Strategy) is null
        ? "Nieznany sposób doboru zawodników." : null;
}

/// <summary>Ręcznie ustawiona kadra jednej drużyny: kolejność list = kolejność w kadrze.</summary>
public record LineupReq(long TeamId, long[]? Starters, long[]? Substitutes) : IValid
{
    public string? Error() =>
        TeamId <= 0 ? "Wybierz drużynę."
        : Starters is null || Substitutes is null ? "Podaj pierwszy skład i rezerwowych."
        : Starters.Length + Substitutes.Length > 100 ? "Kadra: maks. 100 zawodników."
        : Starters.Concat(Substitutes).Distinct().Count() != Starters.Length + Substitutes.Length ? "Zawodnik może być w kadrze tylko raz."
        : null;
}

public record ResultReq(int? HomeScore, int? AwayScore) : IValid
{
    public string? Error() => (HomeScore, AwayScore) is (null, null) or (>= 0 and <= 999, >= 0 and <= 999)
        ? null : "Podaj oba wyniki (0–999) albo zostaw oba puste, aby cofnąć wynik.";
}