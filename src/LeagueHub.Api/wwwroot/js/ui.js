// Wspólne klocki interfejsu: akcje, komunikaty, formatowanie i szablony lit-html.
import { api } from "./api.js";
import { html, nothing } from "./lib/lit-html.js";
import { reload, state } from "./store.js";

export { html, nothing };
export const $ = (selector) => document.querySelector(selector);

const dateTime = new Intl.DateTimeFormat("pl-PL", { dateStyle: "medium", timeStyle: "short" });
export const formatDate = (value) => dateTime.format(new Date(value));
export const formatSquad = ({ teamSize, benchSize }) =>
  `${teamSize} + ${benchSize == null ? "rezerwowi" : `maks. ${benchSize} rez.`}`;

// ---------- Akcje ----------
let noticeTimer;

export function notify(message, success = true) {
  const notice = $("#notice");
  notice.textContent = message;
  notice.classList.toggle("notice-success", success);
  notice.hidden = false;
  clearTimeout(noticeTimer);
  noticeTimer = setTimeout(() => (notice.hidden = true), 6000);
}

/** Obsługa zdarzenia: wykonuje akcję, a jej błąd pokazuje użytkownikowi. */
export const run = (action) => async (event) => {
  try {
    await action(event);
  } catch (error) {
    notify(error.message, false);
  }
};

/** Zmiana na serwerze i odświeżenie danych. */
export async function change(method, url, body) {
  await api(url, method, body);
  await reload();
}

/** Usunięcie po potwierdzeniu. */
export async function remove(question, url, message) {
  if (!confirm(question)) return;
  await change("DELETE", url);
  if (message) notify(message);
}

// ---------- Szablony ----------
export const btn = (label, action, primary = false) => html`
  <button class="button button-${primary ? "primary" : "ghost"} button-small" type="button" @click=${run(action)}>${label}</button>`;

export const plusBtn = (label, action) => html`
  <button class="icon-button" type="button" aria-label=${label} @click=${run(action)}>+</button>`;

export const pill = (text, type = "", title = nothing) => html`
  <span class="status-pill ${type && `status-${type}`}" title=${title}>${text}</span>`;

export const person = (p) => html`
  <span title="Nazwa użytkownika: ${p.username}">${p.displayName || p.username}</span>
  ${p.isCaptain ? pill("Kapitan") : nothing}${p.isOwner ? pill("Właściciel") : nothing}`;

/** Wiersz listy: tytuł (z plakietkami), drobny opis i przyciski. */
export const row = (title, details, actions, extra = nothing) => html`
  <div class="list-item">
    <span><strong>${title}</strong>${extra} <small>${details}</small></span>
    <span class="toolbar">${actions}</span>
  </div>`;

/** Lista albo informacja, że jest pusta. */
export const list = (items, icon, emptyText) => items.length
  ? html`<div class="list">${items}</div>`
  : html`<div class="empty-state">
      <span class="empty-icon" aria-hidden="true">${icon}</span>
      <p>${state.failed ? "Nie udało się pobrać danych. Odśwież stronę." : state.loading ? "Ładowanie…" : emptyText}</p>
    </div>`;

export const panel = (kicker, title, actions, content) => html`
  <div class="panel-heading">
    <div><p class="section-kicker">${kicker}</p><h2>${title}</h2></div>
    <span class="toolbar">${actions}</span>
  </div>
  ${content}`;
