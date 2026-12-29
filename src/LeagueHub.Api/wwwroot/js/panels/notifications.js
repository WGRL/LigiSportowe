// Dzwonek w nagłówku i okno powiadomień: zaproszenia oraz wiadomości.
import { api } from "../api.js";
import { reload, select, state } from "../store.js";
import { $, btn, change, formatDate, html, list, nothing, notify, row, run } from "../ui.js";

const count = () => Object.values(state.notifications).flat().length;

function openNotifications() {
  $("#notifications-dialog").showModal();
  return reload();
}

export const notificationsButton = () => html`
  <button class="icon-button notifications-button" type="button" @click=${run(openNotifications)}
    aria-label=${count() ? `Powiadomienia: ${count()} nowe` : "Powiadomienia"}>
    <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18 8a6 6 0 0 0-12 0c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/></svg>
    ${count() ? html`<span class="badge">${count() > 9 ? "9+" : count()}</span>` : nothing}
  </button>`;

const section = (title, items, extra = nothing) => items.length ? html`
  <div class="notifications-head"><p class="lineup-label">${title}</p>${extra}</div>
  ${list(items)}` : nothing;

/** Zaproszenie; po akceptacji wybiera to, do czego dołączono (selection), i pokazuje komunikat. */
function invitation(url, i, title, text, selection, message) {
  const accept = async () => {
    await api(`${url}/${i.id}/accept`, "POST");
    await select(selection);
    notify(message);
  };
  return row(title, html`${i.invitedBy} ${text} · ${formatDate(i.createdAt)}`,
    [btn("Akceptuj", accept, true), btn("Odrzuć", () => change("POST", `${url}/${i.id}/reject`))]);
}

export function notificationList() {
  const { teamInvitations, invitations, leagueInvitations, messages } = state.notifications;
  if (!count()) return list([], "✉", "Brak nowych powiadomień.");
  return html`
    ${section("Zaproszenia do drużyn w ligach", teamInvitations.map((i) => invitation("/api/league-team-invitations", i,
      i.team, html`zaprasza Cię do drużyny w lidze <strong>${i.league}</strong>`,
      { league: i.leagueId }, `Dołączono do drużyny ${i.team} w lidze ${i.league}.`)))}
    ${section("Zaproszenia do drużyn", invitations.map((i) => invitation("/api/invitations", i,
      i.team, "zaprasza Cię do drużyny",
      { ownTeam: i.teamId }, `Dołączono do drużyny ${i.team}.`)))}
    ${section("Zaproszenia do lig", leagueInvitations.map((i) => invitation("/api/league-invitations", i,
      i.league, html`zaprasza Twoją drużynę <strong>${i.team}</strong> do ligi (${i.sport})`,
      { league: i.leagueId }, `Drużyna ${i.team} dołączyła do ligi ${i.league}.`)))}
    ${section("Powiadomienia", messages.map((m) => row(m.message, formatDate(m.createdAt),
      btn("OK", () => change("DELETE", `/api/notifications/${m.id}`)))),
      messages.length > 1 ? html`<button class="text-button" type="button"
        @click=${run(() => change("DELETE", "/api/notifications"))}>Wyczyść wszystkie</button>` : nothing)}`;
}
