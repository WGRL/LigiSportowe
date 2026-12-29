// Terminarz i wyniki, z rozwijaną kadrą meczową.
import { api } from "../api.js";
import { openForm } from "../form.js";
import { canManageTeam, isOrganizer, state, toggle } from "../store.js";
import { btn, change, formatDate, formatSquad, html, list, nothing, notify, panel, person, pill, plusBtn, remove, row } from "../ui.js";

const isPlayed = (g) => g.homeScore !== null;
const describe = (options) => options.map((o) => `${o.name}: ${o.description}`).join(" ");

// ---------- Mecze ----------
/** Dobór zawodników ma sens tylko, gdy sezon dzieli kadrę na skład i rezerwowych. */
function strategyFields(game = {}) {
  if (state.season?.teamSize == null) return [];
  const { strategies } = state.templates;
  return [{
    name: "lineupStrategy", label: "Dobór zawodników do składu", value: game.lineupStrategy ?? "rotation",
    options: strategies.map((s) => [s.id, s.name]),
    hint: `${describe(strategies)} Kapitan zawsze wychodzi w pierwszym składzie.` +
      (game.id ? " Zmiana drużyn lub doboru losuje kadry od nowa." : "")
  }];
}

function gameForm(title, game, save) {
  const teams = state.teams.map((t) => [t.id, t.name]);
  openForm(title, [
    { name: "homeTeamId", label: "Gospodarz", options: teams, value: game.homeTeamId ?? teams[0]?.[0] },
    { name: "awayTeamId", label: "Gość", options: teams, value: game.awayTeamId ?? teams[1]?.[0] },
    { name: "startsAt", label: "Termin", type: "datetime-local", required: true, value: game.startsAt?.slice(0, 16) },
    { name: "venue", label: "Miejsce (opcjonalnie)", maxLength: 120, value: game.venue },
    ...strategyFields(game)
  ], save);
}

const newGame = () => gameForm("Nowy mecz", {}, async (d) => {
  state.sel.game = (await api(`/api/seasons/${state.season.id}/games`, "POST", d)).id;
});

const editGame = (g) => gameForm("Edytuj mecz", g, (d) => api(`/api/games/${g.id}`, "PUT", d));

function setResult(g) {
  const score = { type: "number", min: 0, max: 999 };
  openForm(`Wynik: ${g.homeTeam} — ${g.awayTeam}`, [
    { name: "homeScore", label: g.homeTeam, ...score, value: g.homeScore },
    { name: "awayScore", label: g.awayTeam, ...score, value: g.awayScore }
  ], (d) => api(`/api/games/${g.id}/result`, "PUT", d));
}

// ---------- Generator terminarza ----------
/** Pierwsza sobota 10:00 po dziś i po ostatnim meczu — typowy termin kolejki w lidze amatorskiej. */
function nextSaturday() {
  const d = new Date(Math.max(Date.now(), ...state.games.map((g) => new Date(g.startsAt))));
  d.setDate(d.getDate() + ((6 - d.getDay()) || 7));
  const pad = (n) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T10:00`;
}

function generateSchedule() {
  const { scheduleSystems } = state.templates;
  const n = state.teams.length, odd = n % 2 === 1;
  if (n < 2) throw new Error("Do ułożenia terminarza potrzebne są co najmniej 2 drużyny — dodaj je w panelu „Drużyny”.");
  const played = state.games.filter(isPlayed).length;

  const existing = {
    name: "existing", value: "keep",
    label: `Istniejące mecze: ${played} rozegranych, ${state.games.length - played} zaplanowanych`,
    options: [["keep", "Zostaw je i dopisz brakujące pary"], ["replace", "Usuń zaplanowane i ułóż je od nowa"]],
    hint: "Rozegrane mecze zawsze zostają i liczą się jako odbyte pary. Nowe mecze dostają kolejne numery kolejek."
  };
  openForm("Ułóż terminarz", [
    { name: "system", label: "System rozgrywek", value: "double", options: scheduleSystems.map((s) => [s.id, s.name]),
      hint: `${n} drużyn → ${odd ? n : n - 1} kolejek w rundzie po ${Math.floor(n / 2)} mecz(e)` +
        `${odd ? ", w każdej kolejce jedna drużyna pauzuje" : ""}. ` +
        `Kolejność drużyn jest losowana, gospodarze rozkładają się po równo. ${describe(scheduleSystems)}` },
    { name: "firstGameAt", label: "Pierwszy mecz", type: "datetime-local", required: true, value: nextSaturday() },
    { name: "roundIntervalDays", label: "Dni między kolejkami", type: "number", min: 0, max: 60, required: true, value: 7,
      hint: "7 = kolejka co tydzień, 14 = co dwa tygodnie, 0 = turniej jednego dnia (kolejki jedna po drugiej)." },
    { name: "gameIntervalMinutes", label: "Minuty między meczami w kolejce", type: "number", min: 0, max: 1440, required: true, value: 90,
      hint: "Mecze kolejki jeden po drugim na jednym boisku; 0 = wszystkie o tej samej godzinie (kilka boisk)." },
    { name: "venue", label: "Miejsce (opcjonalnie)", maxLength: 120 },
    ...strategyFields(),
    ...(state.games.length ? [existing] : [])
  ], async (d) => {
    const { games, rounds } = await api(`/api/seasons/${state.season.id}/schedule`, "POST", d);
    notify(games ? `Dodano ${games} mecz(e/ów) w ${rounds} kolejkach.`
      : "Terminarz jest kompletny — wszystkie pary mają już swoje mecze.");
  });
}

// ---------- Kadra meczowa ----------
/** Losuje kadrę jednej drużyny albo (teamId = null) obu. */
function drawLineup(g, teamId, question) {
  if (confirm(question)) return change("POST", `/api/games/${g.id}/lineup/draw`, { teamId });
}

/** Ręczna kadra: rola każdego zawodnika. Najpierw obecna kadra w swojej kolejności, potem pozostali. */
async function editLineup(g, teamId, teamName) {
  const { teamSize, benchSize } = state.season;
  const current = new Map(state.lineup.filter((p) => p.teamId === teamId).map((p) => [p.userId, p]));
  const slot = (m) => current.get(m.id)?.slot ?? Number.MAX_SAFE_INTEGER;
  const members = await api(`/api/teams/${teamId}/players`);
  if (!members.length) throw new Error("Drużyna nie ma zawodników — najpierw dodaj ich w panelu „Drużyny”.");
  members.sort((a, b) => slot(a) - slot(b));

  const split = teamSize != null;
  const roles = split
    ? [["starter", "Pierwszy skład"], ["substitute", "Rezerwowy"], ["out", "Poza kadrą"]]
    : [["starter", "W kadrze"], ["out", "Poza kadrą"]];
  const limits = split
    ? `Pierwszy skład: maks. ${teamSize}${benchSize != null ? `, rezerwowi: maks. ${benchSize}` : ""}.`
    : "Kadra: dowolna liczba zawodników.";

  const fields = members.map((m) => ({
    name: `p${m.id}`, options: roles, value: current.get(m.id)?.role ?? "out",
    label: (m.displayName || m.username) + (m.isCaptain ? " (kapitan)" : "")
  }));
  fields.at(-1).hint = `${limits} Kolejność na liście = kolejność w kadrze.`;

  openForm(`Kadra: ${teamName}`, fields, (d) => {
    const pick = (role) => members.filter((m) => d[`p${m.id}`] === role).map((m) => m.id);
    return api(`/api/games/${g.id}/lineup`, "PUT", { teamId, starters: pick("starter"), substitutes: pick("substitute") });
  });
}

const players = (rows) => html`
  <ul class="roster">
    ${rows.length ? rows.map((p) => html`<li><span>${person(p)}</span></li>`)
      : html`<li class="muted">Brak zawodników — dodaj ich do drużyny, a potem wylosuj albo ustaw kadrę ręcznie.</li>`}
  </ul>`;

/** Podział na skład i rezerwowych; bez rozmiaru składu (i bez rezerwowych ze starszych meczów) jedna lista. */
function squad(rows) {
  const { teamSize, benchSize } = state.season;
  const starters = rows.filter((p) => p.role === "starter"), subs = rows.filter((p) => p.role === "substitute");
  if (teamSize == null && !subs.length) return html`<p class="lineup-label">Kadra meczowa (${rows.length})</p>${players(rows)}`;
  return html`
    <p class="lineup-label">
      Pierwszy skład ${teamSize != null ? `(${starters.length}/${teamSize})` : nothing}
      ${teamSize != null && starters.length < teamSize ? pill("Niepełny skład", "preparation") : nothing}
    </p>
    ${players(starters)}
    ${subs.length ? html`
      <p class="lineup-label">Rezerwowi (${subs.length}${benchSize != null ? `/${benchSize}` : ""})</p>
      ${players(subs)}` : nothing}`;
}

function lineup(g) {
  const { season } = state;
  const strategy = state.templates.strategies.find((s) => s.id === g.lineupStrategy);
  const canDraw = !isPlayed(g) && season.status !== "finished";
  const side = (teamId, name) => html`
    <div class="lineup-side">
      <div class="lineup-head">
        <strong>${name}</strong>
        ${canDraw && canManageTeam(teamId) ? html`<span class="toolbar">
          ${btn("Edytuj", () => editLineup(g, teamId, name))}
          ${btn("Losuj ponownie", () => drawLineup(g, teamId, `Wylosować od nowa kadrę: ${name}?`))}
        </span>` : nothing}
      </div>
      ${squad(state.lineup.filter((p) => p.teamId === teamId))}
    </div>`;
  return html`
    <div class="lineup">
      <p class="muted lineup-meta">
        ${season.teamSize == null
          ? "Kadra: cała drużyna (rozmiar składu można ustawić w parametrach sezonu)"
          : html`Skład: ${formatSquad(season)} · dobór: <span title=${strategy?.description ?? ""}>${strategy?.name ?? g.lineupStrategy}</span>`}
        ${canDraw && isOrganizer() ? btn("Losuj obie kadry", () => drawLineup(g, null, "Wylosować od nowa kadry obu drużyn?")) : nothing}
      </p>
      <div class="lineup-grid">${side(g.homeTeamId, g.homeTeam)}${side(g.awayTeamId, g.awayTeam)}</div>
    </div>`;
}

// ---------- Panele ----------
function gameItem(g) {
  const { status } = state.season, organizer = isOrganizer(), played = isPlayed(g);
  const open = g.id === state.sel.game;
  const details = [g.round && `Kolejka ${g.round}`, formatDate(g.startsAt), g.venue].filter(Boolean).join(" · ");
  return html`
    <div class="team">
      ${row(`${g.homeTeam} — ${g.awayTeam}`, details, [
        played ? html`<strong class="score">${g.homeScore}:${g.awayScore}</strong>` : nothing,
        organizer && status === "ongoing" ? btn(played ? "Popraw" : "Wynik", () => setResult(g), !played) : nothing,
        organizer && status !== "finished" && !played ? [
          btn("Edytuj", () => editGame(g)),
          btn("Usuń", () => remove("Usunąć mecz z terminarza?", `/api/games/${g.id}`))
        ] : nothing,
        state.user ? btn(open ? "Ukryj kadrę" : "Kadra", () => toggle("game", g.id)) : nothing
      ])}
      ${open ? lineup(g) : nothing}
    </div>`;
}

const gamesPanel = (kicker, title, actions, games, icon, emptyText) => panel(kicker, title, actions,
  html`<div class="scroll-list">${list(games.map(gameItem), icon, emptyText)}</div>`);

export function schedulePanel() {
  const canPlan = isOrganizer() && state.season && state.season.status !== "finished";
  const enoughTeams = state.teams.length > 1;
  return gamesPanel("Najbliższe", "Terminarz",
    canPlan ? [btn("Ułóż terminarz", generateSchedule), enoughTeams ? plusBtn("Dodaj mecz", newGame) : nothing] : nothing,
    state.games.filter((g) => !isPlayed(g)), "◷",
    `Brak zaplanowanych spotkań.${canPlan && enoughTeams ? " Użyj „Ułóż terminarz”, aby wygenerować mecze każdy z każdym." : ""}`);
}

export const resultsPanel = () => gamesPanel("Rozegrane", "Wyniki", nothing,
  state.games.filter(isPlayed).reverse(), "✓",
  state.season?.status === "preparation" ? "Wyniki można wpisywać po rozpoczęciu sezonu." : "Brak rozegranych spotkań.");
