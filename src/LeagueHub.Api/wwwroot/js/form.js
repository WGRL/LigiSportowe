// Uniwersalny formularz w oknie dialogowym, budowany z opisu pól:
// { name, label, type?, options?: [wartość, tekst][], value?, hint?, required?, min?, max?, maxLength?, readOnly?, autocomplete? }
import { render } from "./lib/lit-html.js";
import { reload } from "./store.js";
import { $, html, nothing } from "./ui.js";

const input = (f) => html`
  <input name=${f.name} type=${f.type ?? "text"} ?required=${f.required} ?readonly=${f.readOnly}
    min=${f.min ?? nothing} max=${f.max ?? nothing} maxlength=${f.maxLength ?? nothing}
    autocomplete=${f.autocomplete ?? nothing} .value=${f.value ?? ""}>`;

const select = (f) => html`
  <select name=${f.name}>
    ${f.options.map(([value, text]) => html`<option value=${value} .selected=${value === f.value}>${text}</option>`)}
  </select>`;

/** Wartość pola: opcja listy w oryginalnym typie, liczba dla pól liczbowych, null dla pustych. */
function read(f, text) {
  if (f.options) return f.options.find(([value]) => String(value) === text)?.[0] ?? null;
  if (text === "") return null;
  return f.type === "number" ? Number(text) : text;
}

let current; // ostatnio otwarty formularz

/** Otwiera formularz. Po zapisie odświeża dane i zamyka okno, chyba że save() otworzył kolejny formularz. */
export function openForm(title, fields, save, { button = "Zapisz", footer = nothing } = {}) {
  const me = current = {};
  const container = $("#form-content");

  const submit = async (event) => {
    event.preventDefault();
    const form = event.currentTarget, button = form.querySelector("[type=submit]");
    const raw = new FormData(form);
    const data = Object.fromEntries(fields.filter((f) => !f.readOnly).map((f) => [f.name, read(f, raw.get(f.name))]));
    button.disabled = true; // drugie kliknięcie nie wyśle formularza ponownie
    try {
      await save(data);
      await reload();
      if (me === current) $("#form-dialog").close();
    } catch (error) {
      container.querySelector(".form-message").textContent = error.message;
    } finally {
      button.disabled = false;
    }
  };

  render(nothing, container); // czyści wartości wpisane w poprzednim formularzu
  render(html`
    <h2>${title}</h2>
    <form class="form" @submit=${submit}>
      ${fields.map((f) => html`
        <label>${f.label}
          ${f.options ? select(f) : input(f)}
          ${f.hint ? html`<small class="hint">${f.hint}</small>` : nothing}
        </label>`)}
      <p class="form-message" role="status"></p>
      <button class="button button-primary button-block" type="submit">${button}</button>
    </form>
    ${footer}`, container);
  $("#form-dialog").showModal();
}

/** Pole „Nazwa” używane w wielu formularzach. */
export const nameField = (value, extra) => ({ name: "name", label: "Nazwa", required: true, maxLength: 60, value, ...extra });
