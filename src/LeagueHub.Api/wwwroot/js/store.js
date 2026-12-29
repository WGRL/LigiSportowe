// Stan aplikacji, uprawnienia i pobieranie danych z API.
import { api } from "./api.js";

export const state = {
  loading: true,                         // do pierwszego pobrania danych
  failed: false,                         // pierwsze pobranie się nie udało
  filter: { query: "", mine: false },    // lista lig
  sel: {},                               // id wybranej ligi i sezonu oraz rozwiniętych: team, game, ownTeam
  user: null, templates: null, leagues: [], myTeams: [], ownTeams: [],
  notifications: { invitations: [], leagueInvitations: [], teamInvitations: [], messages: [] },
  league: null, seasons: [], season: null, teams: [], games: [], standings: [],
  invitedTeams: [],                      // drużyny zaproszone do ligi (dostaje je tylko organizator)
  roster: [], rosterInvitations: [],     // rozwinięta drużyna w lidze
  ownRoster: { members: [], invitations: [] },
  lineup: []                             // kadra rozwiniętego meczu
};

const byId = (list, id) => list.find((x) => x.id === id);

// Uprawnienia służą tu tylko do ukrywania przycisków — serwer sprawdza je ponownie.
export const isOrganizer = () => !!state.user && state.league?.organizerId === state.user.id;
export const canManageTeam = (id) => isOrganizer() || !!byId(state.myTeams, id)?.isCaptain;
export const isMyLeague = (l) =>
  !!state.user && (l.organizerId === state.user.id || state.myTeams.some((t) => t.leagueId === l.id));

let render, latest = 0;
export const onRender = (fn) => { render = fn; };

/** Pobiera wszystko, co widać przy obecnym wyborze (state.sel), 
 * i rysuje stronę. Liczy się tylko ostatnie wywołanie. */
export async function reload() {
  const call = ++latest;
  const sel = state.sel;
  const me = await api("/api/auth/me");
  const user = me.authenticated ? me : null;
  const get = (when, url, none = []) => when ? api(url) : none;

  const [templates, leagues, myTeams, ownTeams, notifications] = await Promise.all([
    state.templates ?? api("/api/lineup-templates"),
    api("/api/leagues"),
    get(user, "/api/me/teams"),
    get(user, "/api/independent-teams"),
    get(user, "/api/notifications", { invitations: [], leagueInvitations: [], teamInvitations: [], messages: [] })
  ]);
  const league = byId(leagues, sel.league) ?? leagues[0];
  const ownTeam = byId(ownTeams, sel.ownTeam);

  const [seasons, teams, invitedTeams, ownRoster] = await Promise.all([
    get(league, `/api/leagues/${league?.id}/seasons`),
    get(league, `/api/leagues/${league?.id}/teams`),
    get(user && league, `/api/leagues/${league?.id}/invitations`),
    get(ownTeam, `/api/independent-teams/${ownTeam?.id}/members`, { members: [], invitations: [] })
  ]);
  const season = byId(seasons, sel.season) ?? seasons[0];
  const team = user && byId(teams, sel.team);

  const [games, standings, roster, rosterInvitations] = await Promise.all([
    get(season, `/api/seasons/${season?.id}/games`),
    get(season, `/api/seasons/${season?.id}/standings`),
    get(team, `/api/teams/${team?.id}/players`),
    get(team, `/api/teams/${team?.id}/invitations`)
  ]);
  const game = user && byId(games, sel.game);
  const lineup = await get(game, `/api/games/${game?.id}/lineup`);

  if (call !== latest) return;
  Object.assign(state, {
    loading: false, failed: false, user, templates, leagues, myTeams, ownTeams, notifications, league, seasons, season, teams, games,
    standings, invitedTeams, roster, rosterInvitations, ownRoster, lineup,
    sel: { league: league?.id, season: season?.id, team: team?.id, game: game?.id, ownTeam: ownTeam?.id }
  });
  render();
}

/** Zmienia wybór, np. select({ season: 3 }), i pobiera pasujące dane. */
export function select(changes) {
  Object.assign(state.sel, changes);
  return reload();
}

/** Rozwija albo zwija drużynę lub mecz. */
export const toggle = (key, id) => select({ [key]: state.sel[key] === id ? null : id });
