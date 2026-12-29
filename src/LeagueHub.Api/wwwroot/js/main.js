// Punkt wejścia: rysuje panele ze stanu i uruchamia pierwsze ładowanie danych.
import { api } from "./api.js";
import { render } from "./lib/lit-html.js";
import { onRender, reload, state } from "./store.js";
import { $, run } from "./ui.js";
import { accountButtons, summary } from "./panels/account.js";
import { leaguePanel, leaguesPanel, standingsPanel } from "./panels/leagues.js";
import { resultsPanel, schedulePanel } from "./panels/games.js";
import { ownTeamsPanel, teamsPanel } from "./panels/teams.js";
import { notificationList } from "./panels/notifications.js";

// nazwy w htmlu i funkcje rysujące panele strony
const panels = {
  "#account": accountButtons,
  "#summary": summary,
  "#leagues": leaguesPanel,
  "#league": leaguePanel,
  "#standings": standingsPanel,
  "#schedule": schedulePanel,
  "#results": resultsPanel,
  "#teams": teamsPanel,
  "#own-teams": ownTeamsPanel,
  "#notifications-list": notificationList
};

// renderuje wszystkie panele
function renderAll() {
  for (const [selector, panel] of Object.entries(panels))
    render(panel(), document.querySelector(selector));
}

// Okna dialogowe zamyka x albo kliknięcie w tło.
// closest zwraca rodzicam więc kliknięcie w ikonę zamiast przycisku jest ok
for (const dialog of document.querySelectorAll("dialog")) {
  dialog.addEventListener("click", ({ target }) => {
    if (target === dialog || target.closest(".dialog-close")) dialog.close();
  });
}

// Lista lig filtruje się bez pobierania danych.
// TODO check state
document.querySelector("#leagues").addEventListener("input", ({ target }) => {
  if (target.type === "search") state.filter.query = target.value;
  if (target.type === "checkbox") state.filter.mine = target.checked;
  renderAll();
});

// aktualizacja powiadomień co 30s. Tylko dla zalogowanych
// jeżeli user ma kartę w tle to nie sprawdzamy (document.hidden)
// TODO check api
setInterval(async () => {
  if (!state.user || document.hidden) return;
  try {
    state.notifications = await api("/api/notifications");
    renderAll();
  } catch { /* np. wygasła sesja — spróbujemy następnym razem */ }
}, 30000);


// rzeczy działające w tle
onRender(renderAll);
renderAll();
run(async () => {
  try {
    await reload();
  } catch (error) {
    state.failed = true;
    renderAll();
    throw error; // komunikat pokazuje run()
  }
})();
