// Drużyny w lidze i drużyny poza ligą: nazwa, skład i zaproszenia.
import { api } from "../api.js";
import { nameField, openForm } from "../form.js";
import { canManageTeam, isOrganizer, state, toggle } from "../store.js";
import { btn, change, formatDate, html, list, nothing, notify, panel, person, pill, plusBtn, remove, row } from "../ui.js";

// ---------- Wspólne dla obu rodzajów drużyn (url = adres drużyny w API) ----------
const renameTeam = (url, team) => openForm("Zmień nazwę drużyny", [nameField(team.name)], (d) => api(url, "PUT", d));

const invitePlayer = (url, team) => openForm(`Zaproś zawodnika — ${team.name}`, [
  { name: "username", label: "Nazwa użytkownika", required: true, maxLength: 32,
    hint: "Zawodnik dostanie zaproszenie w powiadomieniach i trafi do składu dopiero po akceptacji." }
], async (d) => {
  await api(`${url}/invitations`, "POST", d);
  notify(`Wysłano zaproszenie do ${d.username}.`);
});

const roster = (url, team, manage, members, invitations, actions) => html`
  <ul class="roster">
    ${members.length ? members.map((p) => html`<li><span>${person(p)}</span><span class="toolbar">${actions(p)}</span></li>`) : html`<li class="muted">Brak zawodników.</li>`}
    ${invitations.map((p) => html`<li>
      <span>${person(p)}${pill("Zaproszony", "preparation")}</span>
      <span class="toolbar">${btn("Wycofaj", () => change("DELETE", `${url}/invitations/${p.id}`))}</span>
    </li>`)}
  </ul>
  ${manage ? html`<div class="toolbar roster-actions">${btn("Zaproś zawodnika", () => invitePlayer(url, team), true)}</div>` : nothing}`;

const removeMember = (url) => btn("Usuń", () => remove("Usunąć zawodnika z drużyny?", url));

// ---------- Drużyny w lidze ----------
const newTeam = () => openForm("Nowa drużyna", [nameField()], (d) => api(`/api/leagues/${state.league.id}/teams`, "POST", d));

/** Dwa kroki: nazwa użytkownika kapitana, potem wybór jednej z jego drużyn poza ligą. */
function inviteTeam() {
  const { id, name } = state.league;
  const title = `Zaproś drużynę do ligi ${name}`;
  openForm(title, [
    { name: "username", label: "Nazwa użytkownika kapitana", required: true, maxLength: 32,
      hint: "Kapitan to właściciel drużyny poza ligą. W następnym kroku wybierzesz jego drużynę." }
  ], async ({ username }) => {
    const teams = await api(`/api/users/${encodeURIComponent(username.trim())}/independent-teams`);
    if (!teams.length) throw new Error(`Użytkownik ${username} nie jest kapitanem żadnej drużyny poza ligą.`);
    openForm(title, [
      { name: "independentTeamId", label: `Drużyna użytkownika ${username}`, value: teams[0].id,
        options: teams.map((t) => [t.id, `${t.name} — zawodników: ${t.players}`]),
        hint: "Kapitan dostanie zaproszenie w powiadomieniach. Po akceptacji drużyna dołączy do ligi z całym składem." }
    ], async (d) => {
      await api(`/api/leagues/${id}/invitations`, "POST", d);
      notify("Wysłano zaproszenie do ligi.");
    });
  });
}

function teamItem(t) {
  const url = `/api/teams/${t.id}`, open = t.id === state.sel.team;
  const organizer = isOrganizer(), manage = canManageTeam(t.id);
  return html`
    <div class="team">
      ${row(t.name, `Kapitan: ${t.captain || "brak"} · zawodników: ${t.players}`, [
        manage ? btn("Zmień nazwę", () => renameTeam(url, t)) : nothing,
        organizer ? btn("Usuń z ligi", () => remove(
          `Usunąć drużynę ${t.name} z ligi? Jej zaplanowane mecze zostaną usunięte, a zawodnicy dostaną powiadomienie.`,
          url, "Usunięto drużynę z ligi.")) : nothing,
        state.user ? btn(open ? "Ukryj skład" : "Skład", () => toggle("team", t.id)) : nothing
      ], [
        state.myTeams.some((m) => m.id === t.id) ? pill("Moja drużyna") : nothing,
        t.independentTeamId ? pill("Spoza ligi", "muted", "Dołączyła z zaproszenia do ligi") : nothing
      ])}
      ${open ? roster(url, t, manage, state.roster, state.rosterInvitations, (p) => [
        organizer && !p.isCaptain ? btn("Ustaw kapitanem", () => change("PUT", `${url}/captain`, { userId: p.id })) : nothing,
        manage ? removeMember(`${url}/players/${p.id}`) : nothing
      ]) : nothing}
    </div>`;
}

const invitedTeam = (i) => row(i.team,
  html`Kapitan: ${person({ username: i.captainUsername, displayName: i.captain })} · ${formatDate(i.createdAt)}`,
  btn("Wycofaj", () => change("DELETE", `/api/leagues/${state.league.id}/invitations/${i.id}`)),
  pill("Zaproszona", "preparation"));

export function teamsPanel() {
  const organizer = isOrganizer();
  return panel("Uczestnicy", "Drużyny",
    organizer ? [btn("Zaproś drużynę spoza ligi", inviteTeam), plusBtn("Dodaj drużynę", newTeam)] : nothing,
    html`<div class="scroll-list">
      ${list(state.teams.map(teamItem), "◎",
        organizer ? "Dodaj drużyny przyciskiem + albo zaproś drużynę spoza ligi." : "Brak drużyn w tej lidze.")}
      ${state.invitedTeams.length ? html`
        <p class="lineup-label">Zaproszone drużyny — czekają na odpowiedź kapitana</p>
        ${list(state.invitedTeams.map(invitedTeam))}` : nothing}
    </div>`);
}

// ---------- Drużyny poza ligą ----------
const newOwnTeam = () => openForm("Nowa drużyna poza ligą", [
  nameField("", { hint: "Zostaniesz jej właścicielem i będziesz zapraszać zawodników po nazwie użytkownika." })
], async (d) => { state.sel.ownTeam = (await api("/api/independent-teams", "POST", d)).id; });

function ownTeamItem(t) {
  const url = `/api/independent-teams/${t.id}`, open = t.id === state.sel.ownTeam;
  const owner = t.ownerId === state.user.id;
  const { members, invitations } = state.ownRoster;
  return html`
    <div class="team">
      ${row(t.name, `Założyciel: ${t.owner} · zawodników: ${t.players}`, [
        owner ? btn("Zmień nazwę", () => renameTeam(url, t)) : nothing,
        owner
          ? btn("Usuń", () => remove(`Usunąć drużynę ${t.name}? Zawodnicy i zaproszenia zostaną usunięci.`, url))
          : btn("Opuść", () => remove(`Opuścić drużynę ${t.name}?`, `${url}/members/${state.user.id}`)),
        btn(open ? "Ukryj skład" : "Skład", () => toggle("ownTeam", t.id))
      ], owner ? pill("Właściciel") : nothing)}
      ${open ? roster(url, t, owner, members, invitations,
        (p) => owner && !p.isOwner ? removeMember(`${url}/members/${p.id}`) : nothing) : nothing}
    </div>`;
}

export const ownTeamsPanel = () => panel("Poza ligą", "Moje drużyny",
  state.user ? plusBtn("Załóż drużynę", newOwnTeam) : nothing,
  html`<div class="scroll-list">${list(state.ownTeams.map(ownTeamItem), "◎", state.user
    ? "Nie należysz do żadnej drużyny poza ligą. Załóż ją przyciskiem +."
    : "Zaloguj się, aby założyć własną drużynę i zapraszać do niej znajomych.")}</div>`);
