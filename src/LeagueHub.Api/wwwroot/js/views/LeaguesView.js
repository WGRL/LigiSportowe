import { $, esc } from "../core/dom.js";
import { empty } from "./components.js";
import { View } from "./View.js";

/** Lista lig: zwijana, z wyszukiwaniem i filtrem „Moje ligi”, przewijana niezależnie od strony. */
export class LeaguesView extends View {
  render() {
    const { state } = this, collapsed = state.leaguesCollapsed;
    $("[data-action=new-league]").hidden = !state.user;
    $("#leagues").classList.toggle("collapsed", collapsed);
    $("#leagues-body").hidden = collapsed;
    const toggle = $("#leagues-toggle");
    toggle.textContent = collapsed ? "▾" : "▴";
    toggle.setAttribute("aria-expanded", String(!collapsed));
    toggle.setAttribute("aria-label", collapsed ? "Rozwiń listę lig" : "Zwiń listę lig");
    $("#league-mine-label").hidden = !state.user;
    $("#league-mine").checked = state.leagueFilter.mine;

    const leagues = state.visibleLeagues();
    $("#league-list").innerHTML = leagues.length
      ? `<div class="list">${leagues.map((l) => `
          <button class="list-item list-button${l.id === state.league?.id ? " active" : ""}" type="button" data-action="select-league" data-id="${l.id}">
            <span><strong>${esc(l.name)}</strong><small>${esc(l.sport)} · organizator: ${esc(l.organizer)}</small></span>
            ${state.isMyLeague(l) ? '<span class="status-pill">Moja</span>' : ""}
          </button>`).join("")}</div>`
      : state.leagues.length
        ? empty("⌕", state.leagueFilter.mine ? "Brak Twoich lig pasujących do filtrów." : "Brak lig pasujących do wyszukiwania.")
        : empty("◇", state.user ? "Brak lig. Utwórz pierwszą przyciskiem +." : "Brak lig. Zaloguj się, aby utworzyć ligę.");
  }
}
