// Lista lig, wybrana liga z sezonami i tabela.
import { api } from "../api.js";
import { nameField, openForm } from "../form.js";
import { isMyLeague, isOrganizer, select, state } from "../store.js";
import { btn, change, formatSquad, html, list, nothing, panel, pill, plusBtn, run } from "../ui.js";

const STATUS = { preparation: "Przygotowanie", ongoing: "Trwający", finished: "Zakończony" };
const NEXT_STATUS = { preparation: "Rozpocznij sezon", ongoing: "Zakończ sezon" };

// ---------- Akcje ----------
const leagueForm = (title, league, save) => openForm(title, [
  nameField(league.name, { maxLength: 100 }),
  { name: "sport", label: "Dyscyplina", required: true, maxLength: 60, value: league.sport },
  { name: "description", label: "Opis (opcjonalnie)", maxLength: 500, value: league.description }
], save);

const newLeague = () => leagueForm("Nowa liga", {}, async (d) => {
  state.sel.league = (await api("/api/leagues", "POST", d)).id;
});

const editLeague = (league) => leagueForm("Edytuj ligę", league, (d) => api(`/api/leagues/${league.id}`, "PUT", d));

function seasonForm(title, season, save) {
  const number = (name, label, max, extra) => ({ name, label, type: "number", min: 0, max, value: season[name], ...extra });
  const date = (name, label) => ({ name, label, type: "date", value: season[name]?.slice(0, 10) });
  openForm(title, [
    nameField(season.name, { label: "Nazwa sezonu (np. Wiosna 2026)", maxLength: 80 }),
    date("startsOn", "Początek"),
    date("endsOn", "Koniec"),
    number("pointsWin", "Punkty za zwycięstwo", 10, { required: true }),
    number("pointsDraw", "Punkty za remis", 10, { required: true }),
    number("pointsLoss", "Punkty za porażkę", 10, { required: true }),
    number("teamSize", "Zawodników w składzie meczowym (opcjonalnie)", 50, { min: 1,
      hint: "Ilu zawodników drużyny zaczyna mecz, np. 5, 6, 11. Puste = bez podziału: do kadry meczu trafia cała drużyna." }),
    number("benchSize", "Maks. rezerwowych (opcjonalnie)", 50, {
      hint: "Działa tylko z liczbą zawodników w składzie. Puste = na ławce wszyscy pozostali." })
  ], save);
}

const newSeason = () => seasonForm("Nowy sezon", { pointsWin: 3, pointsDraw: 1, pointsLoss: 0 }, async (d) => {
  state.sel.season = (await api(`/api/leagues/${state.league.id}/seasons`, "POST", d)).id;
});

const editSeason = (season) => seasonForm("Parametry sezonu", season, (d) => api(`/api/seasons/${season.id}`, "PUT", d));

function advanceSeason({ id, status }) {
  if (confirm(`${NEXT_STATUS[status]}? Tej zmiany nie można cofnąć.`)) return change("POST", `/api/seasons/${id}/advance`);
}

// ---------- Lista lig (filtry obsługuje main.js) ----------
const leagueItem = (l) => html`
  <button class="list-item list-button ${l.id === state.league?.id ? "active" : ""}" type="button"
    @click=${run(() => select({ league: l.id }))}>
    <span><strong>${l.name}</strong><small>${l.sport} · organizator: ${l.organizer}</small></span>
    ${isMyLeague(l) ? pill("Moja") : nothing}
  </button>`;

export function leaguesPanel() {
  const { user, leagues, filter } = state;
  const query = filter.query.trim().toLocaleLowerCase("pl");
  const visible = leagues.filter((l) => (!filter.mine || isMyLeague(l)) &&
    [l.name, l.sport, l.organizer].some((text) => text?.toLocaleLowerCase("pl").includes(query)));
  const [icon, text] = leagues.length
    ? ["⌕", filter.mine ? "Brak Twoich lig pasujących do filtrów." : "Brak lig pasujących do wyszukiwania."]
    : ["◇", user ? "Brak lig. Utwórz pierwszą przyciskiem +." : "Brak lig. Zaloguj się, aby utworzyć ligę."];
  return panel("Rozgrywki", "Ligi", user ? plusBtn("Dodaj ligę", newLeague) : nothing, html`
    <div class="league-filters">
      <input type="search" placeholder="Szukaj: nazwa, dyscyplina, organizator" aria-label="Szukaj ligi">
      ${user ? html`<label class="checkbox-inline"><input type="checkbox" .checked=${filter.mine}> Moje ligi</label>` : nothing}
    </div>
    <div class="scroll-list">${list(visible.map(leagueItem), icon, text)}</div>`);
}

// ---------- Wybrana liga ----------
function seasonInfo(season) {
  const day = (value) => value?.slice(0, 10) ?? "…";
  const dates = season.startsOn || season.endsOn ? `${day(season.startsOn)} – ${day(season.endsOn)}` : "termin nieustalony";
  const squad = season.teamSize == null ? "cała drużyna" : formatSquad(season);
  return html`
    <label class="field">Sezon
      <select @change=${run((e) => select({ season: Number(e.target.value) }))}>
        ${state.seasons.map((s) => html`<option value=${s.id} .selected=${s.id === season.id}>${s.name}</option>`)}
      </select>
    </label>
    <div class="toolbar">
      ${pill(STATUS[season.status], season.status)}
      <small class="muted">${dates} · punkty Z/R/P: ${season.pointsWin}/${season.pointsDraw}/${season.pointsLoss} · skład: ${squad}</small>
    </div>`;
}

export function leaguePanel() {
  const { league, season } = state, organizer = isOrganizer();
  if (!league) return panel("Liga", "Wybierz ligę", nothing, list([], "◎", "Nie wybrano ligi."));
  return panel(league.sport, league.name, organizer ? btn("Edytuj", () => editLeague(league)) : nothing, html`
    <div id="league-info">
      ${league.description ? html`<p class="muted">${league.description}</p>` : nothing}
      <p class="muted">Organizator: <strong>${league.organizer}</strong></p>
      ${season ? seasonInfo(season) : html`<p class="muted">Liga nie ma jeszcze sezonu.</p>`}
      ${organizer ? html`<div class="toolbar">
        ${btn("Nowy sezon", newSeason)}
        ${season?.status === "preparation" ? btn("Parametry sezonu", () => editSeason(season)) : nothing}
        ${NEXT_STATUS[season?.status] ? btn(NEXT_STATUS[season.status], () => advanceSeason(season), true) : nothing}
      </div>` : nothing}
    </div>`);
}

// ---------- Tabela ----------
const standingsTable = () => html`
  <div class="table-wrap"><table class="table">
    <thead><tr>
      <th>#</th><th class="left">Drużyna</th>
      <th title="Mecze">M</th><th title="Zwycięstwa">Z</th><th title="Remisy">R</th><th title="Porażki">P</th>
      <th>Bramki</th><th title="Różnica bramek">+/−</th><th>Pkt</th>
    </tr></thead>
    <tbody>${state.standings.map((r, i) => html`<tr>
      <td>${i + 1}</td><td class="left">${r.name}</td>
      <td>${r.played}</td><td>${r.won}</td><td>${r.drawn}</td><td>${r.lost}</td>
      <td>${r.goalsFor}:${r.goalsAgainst}</td><td>${r.goalsFor - r.goalsAgainst}</td><td><strong>${r.points}</strong></td>
    </tr>`)}</tbody>
  </table></div>`;

export const standingsPanel = () => panel("Liczona automatycznie", "Tabela", nothing, html`
  <div class="scroll-list">
    ${state.standings.length ? standingsTable()
      : list([], "▤", state.season ? "Tabela pojawi się po dodaniu meczów do terminarza." : "Brak sezonu.")}
  </div>`);
