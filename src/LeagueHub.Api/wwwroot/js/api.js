const FALLBACK = { 401: "Zaloguj się, aby to zrobić.", 429: "Zbyt wiele prób — spróbuj za minutę." };

/** Wysyła JSON, zwraca JSON, a błąd HTTP zamienia na wyjątek z komunikatem dla użytkownika. */
export async function api(url, method = "GET", body) {
  const res = await fetch(url, {
    method,
    headers: body === undefined ? {} : { "Content-Type": "application/json" },
    body: JSON.stringify(body)
  });
  const data = res.headers.get("content-type")?.includes("json") ? await res.json() : null;
  if (res.ok) return data;
  const message = data?.message || FALLBACK[res.status] || "Nie udało się wykonać operacji.";
  throw Object.assign(new Error(message), { status: res.status });
}
