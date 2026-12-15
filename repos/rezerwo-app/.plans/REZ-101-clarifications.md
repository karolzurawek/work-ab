# REZ-101: Wyjaśnienia

## Decisions

- **Reguła tygodnia (rozstrzygnięta).** Tydzień biura trwa od poniedziałku 06:00 czasu lokalnego (włącznie) do następnego poniedziałku 06:00 (wyłącznie). Każde biuro liczy we własnej strefie czasowej, a rezerwacje liczą się według początku. Źródło: OpenWiki, wiki `workshop`, strona `openwiki/week-policy.md`, sekcja `finance-week`.
- **D1: nazwa pola (potwierdzona 2026-12-15).** `bookings_in_week`. Taką nazwę wskazuje `rezerwo-reports/definicje.md` w sekcji „Field name in other systems”: API i eksporty nazywają metrykę `bookings_in_week`. Tej nazwy używa też fixture e2e `occupancy-response.ts`. Poprzednia wersja planu miała `weekly_booking_count`, a ticket nie podaje nazwy.
- **D2: dostęp (potwierdzony 2026-12-15).** Pole tylko dla office managera biura sali i dla administratora. Pozostali użytkownicy nie dostają pola w JSON-ie. Podstawa: REZ-100, reguła 9 („także przy odczycie przez API”). Poprzednia wersja planu zwracała pole wszystkim.
- **D3: rozbieżność z raportem tygodniowym (do decyzji zespołu).** Wiki określa początek tygodnia na poniedziałek 06:00, a `rezerwo-reports/definicje.md` i `raport_tygodniowy.py` na poniedziałek 00:00. REZ-100 (Story 1) zapowiada zgodność licznika z raportem jako późniejsze zadanie. REZ-101 stosuje regułę z wiki, bo `AGENTS.md` wskazuje OpenWiki jako jedyne źródło polityki tygodnia. Przed zadaniem o zgodności trzeba poprawić raport albo politykę.

## Acceptance criteria (refined)

- Zegar `2026-11-30T05:30:00Z` daje dwa różne tygodnie:
  - Warszawa: `[2026-11-30T05:00Z, 2026-12-07T05:00Z)`,
  - Lizbona: `[2026-11-23T06:00Z, 2026-11-30T06:00Z)`.
- Rezerwacja na początku tygodnia się liczy, a na końcu nie. Dotyczy obu biur.
- Rezerwacja w Lizbonie w poniedziałek 05:00 czasu lokalnego liczy się do poprzedniego tygodnia.
- Rezerwacja, która zaczęła się przed tygodniem i tylko na niego nachodzi, się nie liczy. Anulowana też nie.
- Aktywna sala bez rezerwacji ma 0. Sala nieaktywna nie pojawia się na liście.
- Filtry `officeId` i `equipment` (bez rozróżniania wielkości liter) działają bez zmian.
- Pole widzi tylko manager biura sali i administrator. Pracownik go nie dostaje.
- Tylko `GET /rooms` zwraca nowe pole.
- Testy sprawdzają dokładne identyfikatory sal i liczniki. Pełna tabela jest w `REZ-101.md`.

## Out of scope

- Wyświetlanie licznika w panelu office managera.
- Wykresy, eksport i wyniki dla innych tygodni.
- Ujednolicenie definicji tygodnia w `rezerwo-reports` (D3).
- Liczba rezerwacji czekających na akceptację (Story 2).

## Assumptions

- `FinanceWeek.LocalDay` i `FinanceWeek.Bounds` realizują regułę z wiki: poniedziałek 06:00 i granice w UTC. Metadane biblioteki tego nie potwierdzają, więc rozstrzygają to testy graniczne. Przy rozbieżności nie zmieniamy testów, tylko zgłaszamy problem.
- Wymaganie 4 z REZ-100 (stan nie starszy niż minuta) jest spełnione, bo licznik liczy się przy każdym żądaniu, bez cache.
- `GET /rooms` bez nagłówka `X-User-Id` zachowuje się jak dla pracownika, czyli bez pola.
