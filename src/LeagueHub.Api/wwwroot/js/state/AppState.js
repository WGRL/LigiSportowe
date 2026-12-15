/**
 * Cały stan aplikacji w jednym miejscu oraz zapytania o niego (selektory).
 * Uprawnienia liczone tutaj służą tylko do ukrywania przycisków — serwer i tak sprawdza je ponownie.
 */
export class AppState {
  user = null;
  myTeams = [];
  leagues = [];
  league = null;
  seasons = [];
  season = null;
  teams = [];
  games = [];
  standings = [];
  openTeam = null;
  players = [];
  teamPending = [];       // oczekujące zaproszenia do otwartej drużyny ligowej (dla kapitana/organizatora)
  templates = { strategies: [], scheduleSystems: [] };
  openGame = null;
  lineup = [];
  // Drużyny poza ligą i zaproszenia do nich (powiadomienia).
  ownTeams = [];
  openOwnTeam = null;
  ownRoster = { members: [], invitations: [] };
  invitations = [];
  // Zaproszenia do lig (dla właściciela drużyny), powiadomienia informacyjne, oczekujące zaproszenia ligi (dla organizatora).
  leagueInvitations = [];
  teamInvitations = [];   // zaproszenia zalogowanego zawodnika do drużyn w ligach
  messages = [];
  leagueTeamInvites = [];
  // Panel lig: zwinięcie, wyszukiwanie i filtr „Moje ligi”.
  leaguesCollapsed = false;
  leagueFilter = { query: "", mine: false };

  // ---------- Uprawnienia ----------
  isOrganizer() { return !!this.user && this.league?.organizerId === this.user.id; }
  canManageTeam(teamId) { return this.isOrganizer() || this.myTeams.some((t) => t.id === teamId && t.isCaptain); }
  isOwner(t) { return !!this.user && t.ownerId === this.user.id; }

  // ---------- Wyszukiwanie ----------
  team(id) { return this.teams.find((t) => t.id === id); }
  game(id) { return this.games.find((g) => g.id === id); }
  ownTeam(id) { return this.ownTeams.find((t) => t.id === id); }

  // ---------- Lista lig ----------
  /** Liga, którą użytkownik organizuje albo w której gra. */
  isMyLeague(l) { return !!this.user && (l.organizerId === this.user.id || this.myTeams.some((t) => t.leagueId === l.id)); }

  /** Ligi po wyszukiwaniu (nazwa, dyscyplina, organizator) i filtrze „Moje ligi”. */
  visibleLeagues() {
    const query = this.leagueFilter.query.trim().toLocaleLowerCase("pl");
    return this.leagues.filter((l) =>
      (!this.leagueFilter.mine || this.isMyLeague(l)) &&
      (!query || [l.name, l.sport, l.organizer].some((text) => text?.toLocaleLowerCase("pl").includes(query))));
  }

  // ---------- Kadra meczowa ----------
  /** Czy sezon dzieli kadrę na pierwszy skład i rezerwowych (organizator podał rozmiar składu). */
  hasSquadSize() { return this.season?.teamSize != null; }
  strategyOf(id) { return this.templates.strategies.find((s) => s.id === id); }

  setNotifications({ invitations = [], leagueInvitations = [], teamInvitations = [], messages = [] }) {
    Object.assign(this, { invitations, leagueInvitations, teamInvitations, messages });
  }

  notificationCount() {
    return this.invitations.length + this.leagueInvitations.length + this.teamInvitations.length + this.messages.length;
  }
}
