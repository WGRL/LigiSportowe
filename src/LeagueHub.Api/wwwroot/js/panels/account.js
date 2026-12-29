// Konto: logowanie, rejestracja, profil. Także karta podsumowania.
import { api } from "../api.js";
import { openForm } from "../form.js";
import { state } from "../store.js";
import { change, html, run } from "../ui.js";
import { notificationsButton } from "./notifications.js";

const switchForm = (text, label, open) => html`
  <p class="dialog-switch">${text} <button class="text-button" type="button" @click=${() => open()}>${label}</button></p>`;

const login = (title = "Zaloguj się", username = "") => openForm(title, [
  { name: "username", label: "Nazwa użytkownika", required: true, maxLength: 32, autocomplete: "username", value: username },
  { name: "password", label: "Hasło", type: "password", required: true, maxLength: 72, autocomplete: "current-password" }
], async (d) => {
  try {
    await api("/api/auth/login", "POST", d);
  } catch (error) {
    throw error.status === 401 ? new Error("Nieprawidłowa nazwa użytkownika lub hasło.") : error;
  }
}, { button: "Zaloguj się", footer: switchForm("Nie masz konta?", "Zarejestruj się", register) });

// Resztę zasad sprawdza serwer i odsyła komunikat.
const register = () => openForm("Rejestracja", [
  { name: "username", label: "Nazwa użytkownika", required: true, maxLength: 32, autocomplete: "username",
    hint: "3–32 znaki: litery, cyfry, . _ -." },
  { name: "displayName", label: "Nazwa wyświetlana", required: true, maxLength: 100, autocomplete: "name",
    hint: "Może się powtarzać i będzie widoczna w drużynach." },
  { name: "password", label: "Hasło", type: "password", required: true, maxLength: 72, autocomplete: "new-password",
    hint: "Min. 8 znaków, 1 wielka litera i 1 cyfra." },
  { name: "passwordRepeat", label: "Powtórz hasło", type: "password", required: true, maxLength: 72, autocomplete: "new-password" }
], async ({ passwordRepeat, ...d }) => {
  if (d.password !== passwordRepeat) throw new Error("Hasła nie są takie same.");
  await api("/api/auth/register", "POST", d);
  login("Konto utworzone — zaloguj się", d.username);
}, { button: "Utwórz konto", footer: switchForm("Masz już konto?", "Wróć do logowania", login) });

const editProfile = () => openForm("Edytuj nazwę wyświetlaną", [
  { name: "username", label: "Nazwa użytkownika — użyj jej do zaproszeń", value: state.user.username, readOnly: true },
  { name: "displayName", label: "Nazwa wyświetlana", required: true, maxLength: 100, value: state.user.displayName }
], (d) => api("/api/auth/profile", "PUT", d));

function logout() {
  state.filter.mine = false;
  return change("POST", "/api/auth/logout");
}

export const accountButtons = () => state.user
  ? html`
    ${notificationsButton()}
    <span class="user-label">${state.user.displayName}</span>
    <button class="button button-ghost" type="button" @click=${editProfile}>Edytuj nazwę</button>
    <button class="button button-ghost" type="button" @click=${run(logout)}>Wyloguj</button>`
  : html`<button class="button button-primary" type="button" @click=${() => login()}>Zaloguj się</button>`;

const count = (label, value) => html`
  <div class="summary-item"><span class="summary-label">${label}</span><strong>${value}</strong></div>`;

export const summary = () => html`
  ${count("Ligi", state.loading ? "—" : state.leagues.length)}
  ${count("Nadchodzące mecze", state.loading ? "—" : state.games.filter((g) => g.homeScore === null).length)}
  ${count("Moje drużyny", state.user ? state.myTeams.length + state.ownTeams.length : "—")}`;
