# REZ-101: Mapa wpływu zmiany początku tygodnia

Data analizy: 2026-12-15. Zakres: `rezerwo-app`, `rezerwo-e2e`, `rezerwo-reports`. Kod nie był zmieniany.

## Co oznacza „zmiana początku tygodnia”

Plan `REZ-101.md` wprowadza tydzień biura od **poniedziałku 06:00** czasu lokalnego (wiki, `finance-week`). Wszystkie istniejące miejsca w trzech repozytoriach liczą tydzień od **poniedziałku 00:00** (albo w ogóle nie znają godziny, tylko datę). Mapa rozróżnia dwa poziomy wpływu:

- **A. REZ-101 zgodnie z planem.** Reguła 06:00 dotyczy tylko nowego pola `bookings_in_week` w `GET /rooms`.
- **B. Rozszerzenie reguły.** Ktoś „poprawi” bibliotekę `FinanceWeek` (krok 5 planu) albo przeniesie regułę 06:00 do raportu lub innych modułów (decyzja D3).

## Metoda i oznaczenia

- **Ustalenie (U)** — wynika wprost z kodu, z wyszukiwania odwołań (`grep`) albo z uruchomienia sondy.
- **Przypuszczenie (P)** — wniosek, którego nie potwierdziłem uruchomieniem testu ani dokumentacją.
- Sonda: osobny projekt konsolowy w katalogu tymczasowym (poza repozytorium), który wywołał `FinanceWeek.LocalDay`, `Bounds` i `FollowingMidnightUtc` z `api/lib/Rezerwo.Finance.Weeks.dll`. Testów repozytoriów nie uruchamiałem.

## Kluczowe ustalenie: biblioteka `FinanceWeek` nie realizuje reguły z wiki

Wyniki sondy (fragment):

| Strefa | Chwila (UTC) | Czas lokalny | `LocalDay` | `Bounds(day)` | `Kind` |
|---|---|---|---|---|---|
| Europe/Warsaw | 2026-11-30T04:59:59Z | pon. 05:59:59 | 2026-11-30 | [2026-11-30T06:00, 2026-12-07T06:00) | `Unspecified` |
| Europe/Warsaw | 2026-11-30T05:30:00Z | pon. 06:30 | 2026-11-30 | [2026-11-30T06:00, 2026-12-07T06:00) | `Unspecified` |
| Europe/Lisbon | 2026-11-30T05:30:00Z | pon. 05:30 | 2026-11-30 | [2026-11-30T06:00, 2026-12-07T06:00) | `Unspecified` |
| Europe/Lisbon | 2026-01-15T00:00:00Z | czw. 00:00 | 2026-01-15 | [2026-01-12T06:00, 2026-01-19T06:00) | `Unspecified` |

- **U1.** `LocalDay` zwraca zwykłą datę lokalną. Nie przesuwa granicy na 06:00. W poniedziałek przed 06:00 zwraca poniedziałek, a nie dzień z poprzedniego tygodnia.
- **U2.** `Bounds` zwraca poniedziałek 06:00 jako **lokalny czas ścienny** z `DateTimeKind.Unspecified`, a nie chwilę UTC. Dla Warszawy i Lizbony wartości są identyczne, choć strefy różnią się o godzinę.
- **U3.** `FollowingMidnightUtc` zwraca poprawną lokalną północ w UTC, także przy zmianie czasu (Warszawa 2026-03-30 → `22:00Z`).
- **U4.** Skutek dla planu: kryterium akceptacji dla Lizbony (`[2026-11-23T06:00Z, 2026-11-30T06:00Z)` przy zegarze `05:30Z`) nie przejdzie przy kroku 4 planu. Dla Warszawy granice będą przesunięte o godzinę. Zachodzi więc sytuacja z kroku 5: trzeba zatrzymać pracę i zdecydować, czy liczyć granice przez `TimeZoneInfo`, czy zmienić bibliotekę.
- **P1.** Microsoft.Data.Sqlite zapisuje `DateTime` jako tekst bez informacji o strefie. Jeśli tak, przekazanie wyniku `Bounds` wprost jako parametru SQL przesunie okno o przesunięcie strefy (Warszawa: 1 h zimą, 2 h latem) i błąd nie będzie widoczny w typie. Nie sprawdzałem formatu zapisu.

## rezerwo-app

| Plik | Symbol | Skutek zmiany | Poziom | U/P |
|---|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.List` | Miejsce zmiany. Nowe pole `bookings_in_week`, granice tygodnia per biuro, zapytanie `COUNT`, nowa zależność od `TimeProvider`. Przy użyciu `FinanceWeek` wprost wynik będzie błędny (U1, U2). | A | U |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.Availability` | Jedyny obecny użytkownik `FinanceWeek` (`LocalDay` + `FollowingMidnightUtc`). Dziś działa poprawnie, bo `LocalDay` nie przesuwa godziny (U1, U3). | — | U |
| ten sam plik | `RoomsController.Availability` | Jeśli krok 5 zostanie rozwiązany zmianą `LocalDay` na regułę 06:00, `LocalDay(lokalna północ)` zwróci poprzedni dzień, a `FollowingMidnightUtc` zwróci tę samą północ. Okno będzie puste i dostępność zawsze pusta. | B | P |
| `api/tests/Rezerwo.Api.Tests/HttpSmokeTests.cs` | `Lisbon_room_availability_resolves_office_time_zone` | Sprawdza tylko status 200. Nie wykryje regresji z poprzedniego wiersza. | B | U |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | `Room` | Nowy parametr `int? bookings_in_week` z `JsonIgnore(WhenWritingNull)`. `AdminRoomsController` i `OfficesController` nie tworzą `Room`, więc inne trasy się nie zmienią. | A | U |
| `api/lib/Rezerwo.Finance.Weeks.dll` | `FinanceWeek` | Biblioteka binarna bez źródeł. Każda zmiana działa też na `Availability`. Nazwa sugeruje innych odbiorców w finansach. | B | U (brak źródeł), P (inni odbiorcy) |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs` | `OccupancyWindow.ForOffice` | Osobna implementacja tygodnia od poniedziałku 00:00, nieużywana w kodzie produkcyjnym. Jeśli ktoś użyje jej do licznika, dostanie regułę raportu, a nie wiki. | A/B | U |
| `api/tests/Rezerwo.Api.Tests/OccupancyWindowTests.cs` | `Office_local_midnight_rotates_the_bucket` | Utrwala granicę o północy (`2026-12-13T23:00Z`). Przeniesienie `OccupancyWindow` na 06:00 złamie ten test. Zmiana testu wymagałaby decyzji, a nie samej poprawki. | B | U |
| `api/src/Rezerwo.Api/Maintenance/OccupancyCacheKey.cs` | `OccupancyCacheKey.ForOffice` | Kubełek 7-dniowy od daty lokalnej (epoka 2025-01-06, poniedziałek). Nieużywany. Klucz oparty na dacie przełączy tydzień o północy. Gdyby posłużył do cache licznika, w poniedziałek 00:00–06:00 klucz wskazywałby nowy tydzień, a licznik poprzedni. | B | U (nieużywany), P (skutek) |
| `api/src/Rezerwo.Api/Billing/BookingExportKey.cs` | `BookingExportKey.Build` | Tydzień ISO z daty lokalnej (od poniedziałku 00:00). Nieużywany. Odbiega od reguły 06:00 tylko dla rezerwacji z poniedziałku 00:00–06:00. | B | U |
| `api/src/Rezerwo.Api/Bookings/BookingService.cs` | walidacja godzin pracy (`opens_at`/`closes_at`) | Rezerwacja przez API musi zaczynać się w godzinach 08:00–20:00 czasu biura (złota reguła 3). Poprawne rezerwacje nie zaczynają się więc w poniedziałek 00:00–06:00. Różnica między regułą 00:00 a 06:00 dotyczy w praktyce tylko tego, **który tydzień jest „bieżący”** w poniedziałek przed 06:00, a nie przypisania rezerwacji. Wyjątek: dane wstawione bezpośrednio do bazy (seed, testy). | A | U |
| `api/src/Rezerwo.Api/Billing/BillingService.cs` | `BillingMgr.FindCenters`, `LoadBookings` | Rozliczenie miesięczne (`strftime('%Y-%m', starts_at_utc)`). Brak wpływu. | — | U |
| `api/src/Rezerwo.Api/Bookings/RecurrenceSlot.cs` | `NextWeeklyOccurrence` | Dodaje 7 dni do daty. Brak wpływu. | — | U |
| `api/src/Rezerwo.Api/Maintenance/AuditRetention.cs` | `AuditRetention.CanDelete` | Okno kroczące 28 dni. Brak wpływu. | — | U |
| `api/tests/Rezerwo.Api.Tests/ApiFactory.cs` | `ApiFactory.Clock` | Domyślnie wtorek `2026-12-01T09:00Z`, daleko od granicy tygodnia. Istniejące testy nie zależą od początku tygodnia. Nowe testy muszą przestawić zegar przed `CreateClient()`, jak w planie. | A | U |
| `web/packages/api-client/src/index.ts` | `ApiRoom`, `mapRoom`, `Room` | `mapRoom` przepisuje tylko znane pola, więc nowe pole zostanie zignorowane. Brak wpływu na działanie i testy. Wyświetlenie licznika wymagałoby zmiany typów (poza zakresem). | A | U |
| `web/apps/admin/components/occupancy-caption.ts` | `occupancyCaption` | Podpis „pon.–niedz.” liczony z daty. Nieużywany (brak importów). Gdyby trafił do panelu obok licznika, opisywałby inny przedział niż reguła 06:00, a w poniedziałek przed 06:00 pokazałby nowy tydzień. | B | U (nieużywany), P (skutek) |

## rezerwo-e2e

| Plik | Symbol | Skutek zmiany | Poziom | U/P |
|---|---|---|---|---|
| `tests/api-rooms.spec.ts` | test „GET /rooms zwraca uzgodniony zestaw pól sali” | Sprawdza dokładny zestaw kluczy dla pracownika (`X-User-Id: 1`). Przy D2 pracownik nie dostaje pola, więc test przejdzie. Zmiana D2 na „pole dla wszystkich” złamie test. Test działa tylko z `REZERWO_API_URL` (`playwright.config.ts`), więc domyślne `npm test` go pomija. | A | U |
| `tests/admin-rooms.spec.ts` | test „pokazuje sale biura i przełącza miasta” | Sprawdza dokładne nagłówki kolumn. REZ-101 nie zmienia UI, więc brak wpływu. Dodanie kolumny z licznikiem złamie test. | — (A tylko przy zmianie UI) | U |
| `tests/fixtures/occupancy-response.ts` | `occupancyAt`, `occupancyResponse` | Fixture nieużywany (brak importów). Koduje regułę północy: przy `2026-12-13T23:00Z` (pon. 00:00 w Warszawie) oczekuje `bookings_in_week: 1`. Według reguły 06:00 trwa jeszcze tydzień `[2026-12-07T05:00Z, 2026-12-14T05:00Z)`, a obie rezerwacje z fixture się w nim mieszczą, więc wynik to 2. Ten fixture jest też źródłem nazwy pola w D1, ale jego semantyka jest sprzeczna z planem. | A (przy podłączeniu fixture) | U (wyliczenie), P (że ktoś go użyje) |
| `tests/fixtures/admin-kpi.json` | `nextGroupAt`, `summaryGroups` | Nieużywany. Następna grupa zaczyna się `2027-01-04T00:00:00+01:00` (pon. 00:00), grupy w stylu tygodni ISO (`2026-P53`). Przy regule 06:00 byłoby to 06:00. | B | U |
| `tests/fixtures/dashboard-calendar.ts` | `firstDayOfWeek: 1` | Nieużywany. Poniedziałek jako pierwszy dzień, poziom dnia. Brak konfliktu z regułą 06:00. | — | U |
| `tests/fixtures/finance-csv.ts` | `financeCsv` | Nieużywany. Kubełki tygodniowe według daty poniedziałku. Data zapytania to czwartek, więc brak konfliktu. | — | U |
| `tests/fixtures/recurring-booking.ts` | `weeklySeries` | Nieużywany. Seria co 7 dni. Brak wpływu. | — | U |
| `tests/support/booking-summary.ts` | `ledgerBucket` | Nieużywany. Poniedziałek tygodnia z daty (godzina 12:00 UTC). Brak konfliktu na poziomie daty. | — | U |

## rezerwo-reports

| Plik | Symbol | Skutek zmiany | Poziom | U/P |
|---|---|---|---|---|
| `definicje.md` | sekcje „Week”, „Bookings in a week” | Definicja: poniedziałek 00:00 do końca niedzieli. Plik wymaga, by inne systemy dawały ten sam wynik, i nadaje nazwę `bookings_in_week`. API z REZ-101 użyje tej samej nazwy z inną definicją (D3). | A | U |
| `raport_tygodniowy.py` | `_week_bounds`, `rows_for_report`, `rows_as_json` | Raport liczy od północy. W poniedziałek 00:00–06:00 raport pokazuje już nowy tydzień, a API jeszcze poprzedni. Te same nazwy pól w JSON (`bookings_in_week`) będą miały wtedy różne wartości. Poza tym oknem wyniki dla rezerwacji utworzonych przez API będą zgodne, bo nie zaczynają się przed 08:00 (wiersz `BookingService` wyżej). | A | U (kod), P (zgodność poza oknem — nie porównywałem na danych) |
| `tests/test_raport.py` | `test_report_shows_new_week_at_0030_on_monday_office_time` | Utrwala przełączenie tygodnia o 00:30 w poniedziałek. Przeniesienie raportu na 06:00 złamie ten test. Wynik zmieni się z 2 na 1. | B | U |
| `tests/test_raport.py` | `test_boundary_and_dst_week_end_are_local_boundaries` | Utrwala granicę niedziela 23:59:59 / poniedziałek 00:00 (także przy zmianie czasu). Przy regule 06:00 rezerwacja z `2026-12-13T23:00Z` należałaby do tygodnia od 2026-12-07, więc pierwsza asercja (`== 1`) zmieni się na 2. Druga część testu z marcem też zmieni wynik. | B | U (pierwsza asercja), P (druga, nie przeliczałem) |
| `exports/finance_partition.py` | `partition_key` | Partycje 7-dniowe od daty (epoka 2025-01-06). Poziom daty, więc reguła 06:00 nie jest do wyrażenia bez zmiany typu wejścia. Test `test_export_contract.py` sprawdza przełączenie na poniedziałek. | B | U |
| `sql/manager_digest.sql` | CTE `cutoff`, `booking_day_local` | Tydzień od poniedziałku liczony z daty lokalnej. Dane dzienne (`room_occupancy_day`) nie pozwalają rozdzielić poniedziałku 00:00–06:00. Tabela nie istnieje w schemacie aplikacji (`api/db/migrations`). | B | U |
| `sql/office_utilization.sql` | `date_trunc('week', ...)` | Tydzień od poniedziałku 00:00. Składnia PostgreSQL i tabela `booking_fact` spoza schematu SQLite aplikacji, więc zapytanie nie działa na bazie Rezerwo. | B | U |
| `sql/room_history.sql` | `strftime('%Y-P%W', ...)` | Numer tygodnia SQLite `%W` (od poniedziałku, tydzień 00 przed pierwszym poniedziałkiem). Niezgodny z ISO z `BookingExportKey` niezależnie od godziny startu. Tabela spoza schematu. | B | U |
| `exports/rolling_activity.py`, `sql/data_freshness.sql` | `last_week_activity`, `seen_last_week` | Okna kroczące 7 dni. Brak wpływu. | — | U |

## Wnioski

1. **Blokada dla planu (U1, U2, U4).** `FinanceWeek` nie realizuje reguły z wiki. Krok 4 planu da błędne granice, a krok 5 musi zostać uruchomiony przed implementacją. Bezpieczniejsza opcja: liczyć granice samodzielnie przez `TimeZoneInfo` w `RoomsController` i zostawić bibliotekę bez zmian. Zmiana biblioteki grozi regresją w `Availability` (P), której obecne testy nie wykryją.
2. **Rzeczywisty zasięg różnicy 00:00/06:00 jest wąski (U).** Złota reguła 3 i walidacja w `BookingService` wykluczają rezerwacje zaczynające się przed 08:00. Różnica między API a raportem dotyczy głównie okna poniedziałek 00:00–06:00, w którym oba systemy uznają za „bieżący” inny tydzień.
3. **Testy, które zmienią wynik przy rozszerzeniu reguły (poziom B):** `OccupancyWindowTests`, dwa testy w `rezerwo-reports/tests/test_raport.py`. Przy samym REZ-101 (poziom A) żaden istniejący test nie powinien się zmienić. `api-rooms.spec.ts` przechodzi tylko przy D2. Tego nie potwierdziłem uruchomieniem.
4. **Pułapki w martwym kodzie (U).** `OccupancyWindow`, `OccupancyCacheKey`, `BookingExportKey`, `occupancyCaption` i fixture `occupancy-response.ts` kodują tydzień od północy. Użycie ich przy REZ-101 lub w kolejnych zadaniach wprowadzi regułę raportu zamiast reguły wiki.
5. **D3 pozostaje otwarta.** `definicje.md` wymaga zgodności wyników między systemami, a nazwa `bookings_in_week` będzie oznaczać dwie różne definicje.

## Do potwierdzenia

- Uruchomić `./check.sh api` po etapie 1, żeby potwierdzić U4 testem, a nie tylko sondą.
- Sprawdzić format zapisu `DateTime` przez Microsoft.Data.Sqlite (P1) przed wyborem parametrów SQL.
- Uruchomić `rezerwo-e2e` z `REZERWO_API_URL` po implementacji (`api-rooms.spec.ts`).
- Ustalić z właścicielem `Rezerwo.Finance.Weeks`, kto jeszcze używa biblioteki, zanim ktokolwiek zmieni jej zachowanie.
