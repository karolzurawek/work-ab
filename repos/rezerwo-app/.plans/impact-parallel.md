# REZ-101: Mapa wpływu (analiza równoległa)

Data: 2026-12-15. Podstawa: `.plans/REZ-101-with-lsp.md` (plus `REZ-101.md` i `REZ-101-clarifications.md`).

## Metoda

- Trzech podagentów tylko do odczytu, uruchomionych równolegle, po jednym na projekt: `rezerwo-app`, `rezerwo-e2e`, `rezerwo-reports`.
- Każdy dostał plan i reguły projektu, ale nie dostał wniosków koordynatora. Każdy miał zakaz czytania `REZ-101-impact.md` i `REZ-101-plan-bez-lsp.md`.
- Nikt nie uruchamiał testów ani buildów. Podagent `rezerwo-app` użył LSP (`csharp-definition`).
- Koordynator scalił wyniki i sprawdził wyrywkowo numery wierszy oraz twierdzenia o kodzie. Poprawione numery są oznaczone w tekście „(popr.)”.

Oznaczenia: **U** = ustalenie (kod, odwołania, przeliczenie), **P** = przypuszczenie.

**Uwaga o niezależności:** podagent `rezerwo-e2e` zgłosił, że szeroki `grep` zwrócił kilka wierszy z `REZ-101-impact.md`. Pliku nie otwierał. Jego wnioski mogły więc być w niewielkim stopniu zakotwiczone.

## Najważniejsze wnioski

1. **Rozbieżność 00:00 i 06:00 dotyczy głównie „bieżącego tygodnia”, a nie przypisania rezerwacji.** Złota reguła 3 i `BookingService` nie pozwalają zacząć rezerwacji przed 08:00 czasu biura. W każdy poniedziałek przez 6 h raport i API pokazują jednak różne tygodnie. Do tego samego doszli niezależnie podagenci `app` i `reports`. U.
2. **Pole `bookings_in_week` ma tę samą nazwę w API, raporcie JSON i fixture e2e, ale inną semantykę.** `definicje.md:3` wymaga zgodnych wyników. To decyzja D3. U.
3. **Biblioteki `FinanceWeek` nie należy zmieniać.** Jedynym jej użytkownikiem jest `Availability`. Zmiana `LocalDay` na regułę 06:00 dałaby puste okno dostępności, a jedyny test sprawdza tylko kod 200. U (użycie i test), P (skutek).
4. **Nie wolno kopiować `AdminRoomsController.AllowedOffice`.** Metoda nie sprawdza roli, a `GET /rooms` nie ma `[Authorize]`, więc pracownik z biura sali dostałby pole. Wzorcem są `Admin()`, `Manager()` i `ManagerOffice()` w `BookingsController.cs:14-18`. U.
5. **E2E domyślnie nie sprawdza kontraktu `GET /rooms`.** Projekt `api` istnieje tylko przy ustawionym `REZERWO_API_URL`. U.
6. **Dużo martwego kodu ma tydzień od poniedziałku 00:00.** Dotyczy to wszystkich trzech repozytoriów, a pliki `sql/` w reports odwołują się do tabel, których nie ma w schemacie. Pułapka przy kolejnych zadaniach. U.

## Okna rozbieżności „bieżącego tygodnia” (API a raport)

Przeliczenie podagenta `reports` (U):

| Biuro / okres | Okno w UTC, co tydzień | Przykład |
|---|---|---|
| Warszawa, zima (UTC+1) | niedz. 23:00Z – pon. 05:00Z | 2026-12-13T23:00Z – 2026-12-14T05:00Z |
| Warszawa, lato (UTC+2) | niedz. 22:00Z – pon. 04:00Z | 2026-06-14T22:00Z – 2026-06-15T04:00Z |
| Lizbona, zima (UTC+0) | pon. 00:00Z – 06:00Z | 2026-12-14T00:00Z – 06:00Z |
| Lizbona, lato (UTC+1) | niedz. 23:00Z – pon. 05:00Z | 2026-06-14T23:00Z – 2026-06-15T05:00Z |

Zmiana czasu wypada w niedzielę, więc nie przesuwa granic poniedziałkowych. Tydzień ze zmianą czasu ma 167 albo 169 h.

## rezerwo-app

### Zależności

| Plik | Symbol | Skutek | Używany? | U/P |
|---|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs:6,61-62` | `FinanceWeek.LocalDay`, `FollowingMidnightUtc` w `Availability` | Jedyne użycie biblioteki. Po zmianie `LocalDay` na 06:00 okno dnia byłoby puste, a trasa nadal zwracałaby 200. | tak | U / P (skutek) |
| `api/lib/Rezerwo.Finance.Weeks.dll` | `FinanceWeek.Bounds` | Dziś nieużywane. Zwraca czas lokalny (`Kind=Unspecified`). Gdyby zaczęło zwracać `Utc` lub `Local`, `ConvertTimeToUtc(dt, zone)` z planu rzuci wyjątkiem i trasa zwróci 500. | nie | U / P |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs:78-86` | `file record RoomRow` | Rekord pozycyjny mapowany przez Dappera. `time_zone` musi pasować do aliasu w `SELECT`. | tak | U |
| `api/db/migrations/001_init.up.sql:1,4` | `offices`, `rooms` | Po `JOIN offices` kolumny `id` i `name` są niejednoznaczne. SQLite zgłosi błąd, a trasa zwróci 500. | tak | U |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs:3-11` | `record Room` | Jedyny konstruktor jest w `RoomsController.cs:35`. Nowy parametr dopisać na końcu. | tak | U |
| `api/src/Rezerwo.Api/Rooms/AdminRoomsController.cs:9,64-67` | `AllowedOffice` | Bez sprawdzenia roli. Bezpieczne tylko dzięki `Authorize(Roles=…)` na klasie. | tak (prywatna) | U |
| `api/src/Rezerwo.Api/Bookings/BookingsController.cs:14-18` | `Admin()`, `Manager()`, `ManagerOffice()` | Poprawny wzorzec rola + biuro. `ManagerOffice` zakłada, że claim istnieje (`int.Parse(…!)`). | tak | U |
| `api/src/Rezerwo.Api/Infrastructure/DevAuth/DevAuthenticationHandler.cs:18-22` (popr.) | `HandleAuthenticateAsync` | Brak nagłówka albo nieznany użytkownik daje `Fail`, czyli anonima na trasie bez `[Authorize]`. Admin (9) też ma claim `office_id=1`. | tak | U |
| `api/src/Rezerwo.Api/Program.cs:10`, `api/tests/Rezerwo.Api.Tests/ApiFactory.cs:16-27` | `TimeProvider` / `FakeTimeProvider` | `RoomsController` nie ma dziś zegara. Seed liczy dane od chwili startu, więc `AdjustTime` musi być przed `CreateClient()`. | tak | U |
| `api/tests/Rezerwo.Api.Tests/MaintenanceTests.cs:26-45` (popr.) | `MaintenanceFactory` | Własna fabryka z zegarem systemowym. Nie nadaje się jako wzorzec do testów tygodnia. | tak | U |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs:5-11` | `ForOffice` | Tydzień od poniedziałku 00:00. | tylko test | U |
| `api/src/Rezerwo.Api/Maintenance/OccupancyCacheKey.cs:5-11` | `ForOffice` | Kubełek tygodnia według daty, bez 06:00. | nie | U |
| `api/src/Rezerwo.Api/Billing/BookingExportKey.cs:7-10` | `ISOWeek` | Tydzień ISO od 00:00. | nie | U |
| `api/src/Rezerwo.Api/Bookings/RecurrenceSlot.cs:5`, `Maintenance/AuditRetention.cs:5` | +7 dni / 28 dni | Nie zależą od początku tygodnia. | nie | U |
| `web/packages/api-client/src/index.ts:48-53,71,76` (popr.) | `ApiRoom`, `mapRoom`, `request`, `getRooms` | `mapRoom` odrzuca nieznane pola. Klient wysyła domyślnie `X-User-Id: 1`, więc pola i tak nie dostanie. | tak | U |
| `web/apps/admin/components/occupancy-caption.ts:7-12` | `occupancyCaption` | Podpis pon.–niedz. od 00:00 UTC. | nie | U |
| `web/packages/date-utils/src/index.ts:12` | `toOfficeDate` | Dzień w strefie biura od 00:00. Nie wystarczy do tygodnia 06:00. | tylko test | U |

### Miejsca wymagające zmian (REZ-101)

| Plik | Symbol | Co zmienić | U/P |
|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs:11` | konstruktor | Dodać `TimeProvider time`. Rejestracja już jest w `Program.cs:10`. | U |
| `RoomsController.cs:20-23` | `SELECT` | `JOIN offices o`, prefiksy `r.` przy `id`, `name`, `office_id` i `is_active`, kolumna `o.time_zone`. | U |
| `RoomsController.cs:78-86` | `RoomRow` | Dodać `string time_zone`. | U |
| `RoomsController.cs` (nowa metoda) | granice tygodnia | `LocalDay` → `Bounds` → `ConvertTimeToUtc`. Gdy `now < start`, cofnąć o 7 dni. Liczyć raz na biuro. Do SQL przekazywać `DateTime` z `Kind=Utc`. | U / P (format tekstu w SQLite) |
| `RoomsController.cs:35-43` | `new Room(...)` | Licznik albo `null`: admin → wszystkie biura; `office_manager` → biuro z claimu; reszta → `null`. | U |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs:3-11` | `Room` | `[property: JsonIgnore(Condition = WhenWritingNull)] int? bookings_in_week`. Globalnej opcji nie zmieniać, bo `equipment: null` musi zostać w JSON-ie. | U |
| `api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs` (nowy) | testy HTTP | Tabela z `REZ-101.md` i luki opisane niżej. | U |
| `api/lib/Rezerwo.Finance.Weeks.dll` | — | Bez zmian. | U |

## rezerwo-e2e

Fixture'y i helper nie są nigdzie importowane, a `testMatch` łapie tylko trzy specy (U). Projekty `booking` i `admin` działają na danych mock (U).

### Zależności

| Plik | Symbol | Skutek | Używany? | U/P |
|---|---|---|---|---|
| `tests/api-rooms.spec.ts:3-24` | dokładne klucze dla `X-User-Id: 1` | Przy D2 test przechodzi. Wykryje brak sprawdzenia roli i brak `WhenWritingNull` (klucz `bookings_in_week: null`). To jedyny test e2e chroniący D2. | tylko z `REZERWO_API_URL` | U |
| `playwright.config.ts:6,23-25` | projekt `api` | Bez tej zmiennej zwykłe `npm test` nie sprawdza `GET /rooms`. | tak | U |
| `tests/admin-rooms.spec.ts:11-17` | nagłówki kolumn, liczba wierszy | Teraz bez wpływu (mock). Kolumna z licznikiem złamie test. | tak | U |
| `tests/booking.spec.ts` | smoke i ścieżka rezerwacji | Bez wpływu. | tak | U |
| `tests/fixtures/occupancy-response.ts:1-10` | `bookings_in_week: 1` | Fixture koduje regułę północy. Według reguły 06:00 przy `2026-12-13T23:00Z` (pon. 00:00 w Warszawie) trwa tydzień `[12-07T05:00Z, 12-14T05:00Z)`, a obie rezerwacje się w nim mieszczą, więc wynik to **2**. Jest to też źródło nazwy pola (D1). | nie | U |
| `tests/fixtures/admin-kpi.json:7` | `nextGroupAt` pon. 00:00 | Przy regule 06:00 byłoby `2027-01-04T05:00Z`. | nie | U / P (znaczenie „P52”) |
| `tests/support/booking-summary.ts`, `tests/fixtures/dashboard-calendar.ts` | poniedziałek z daty, pon.–niedz. | Poziom dnia, nie da się nim wyrazić 06:00. | nie | U / P (skutek) |
| `tests/fixtures/finance-csv.ts`, `tests/fixtures/recurring-booking.ts` | kubełek z daty, seria +7 dni | Brak konfliktu. | nie | U |

### Miejsca wymagające zmian

| Plik | Co zmienić / kiedy | U/P |
|---|---|---|
| `tests/api-rooms.spec.ts:14-22` | Teraz bez zmian, ale trzeba potwierdzić uruchomieniem z `REZERWO_API_URL`. Jeśli pole dostaną wszyscy, trzeba świadomie dopisać klucz. | U |
| `tests/fixtures/occupancy-response.ts:5` | Przed użyciem zmienić wartość na 2 albo opisać fixture jako regułę raportu (D3). | U |
| `tests/admin-rooms.spec.ts:11-16` | Tylko gdy UI pokaże licznik. Wymaga też `NEXT_PUBLIC_API_MODE=api` i użytkownika 7 lub 8. | U / P |
| `playwright.config.ts:23-25`, `README.md` | Rozważyć projekt `api` w CI i opisać nowe scenariusze ról. | P |

## rezerwo-reports

Schemat aplikacji ma tylko tabele `offices`, `cost_centers`, `users`, `rooms`, `bookings`, `billing_runs` i `billing_lines`. Pliki `sql/` odwołują się do tabel spoza schematu (`room_source`, `room_occupancy_day`, `booking_fact`), a `office_utilization.sql` używa składni PostgreSQL. Poza `tests/test_export_contract.py` nikt nie odwołuje się do `sql/` ani `exports/` (U).

### Zależności

| Plik | Symbol | Skutek | Używany? | U/P |
|---|---|---|---|---|
| `definicje.md:3,7,11,23` | definicja tygodnia, wymóg zgodności, nazwa pola | Poniedziałek 00:00 kontra 06:00 w API. To D3. | dokumentacja | U |
| `raport_tygodniowy.py:20-25` | `_week_bounds` (`time.min`) | Granice tygodnia przesunięte o 6 h względem API. | tak | U |
| `raport_tygodniowy.py:59,63` | „bieżący” tydzień = data lokalna | W poniedziałek przed 06:00 raport pokazuje nowy tydzień, a API poprzedni. | tak | U |
| `raport_tygodniowy.py:53,63-65` | `confirmed`, według startu | Zgodne z API, różnią się tylko granice. | tak | U |
| `raport_tygodniowy.py:70-72` | `rows_as_json` → `bookings_in_week` | Ta sama nazwa, inna semantyka. | tak | U |
| `raport_tygodniowy.py:87-92`, `README.md:16` | `--tydzien` (data) | Dla poniedziałku daje tydzień od 00:00. | tak | U |
| `exports/finance_partition.py:4-9` | `partition_key` | Tydzień według daty, epoka w poniedziałek. Dla dat sprzed epoki numer jest ujemny. | tylko test | U / P (związek z „finance week”) |
| `sql/manager_digest.sql`, `sql/room_history.sql` (`%W`), `sql/office_utilization.sql` (`date_trunc`) | tydzień od 00:00 | Martwe i niewykonalne na schemacie aplikacji. `%W` dzieli tydzień na przełomie roku. | nie | U |
| `exports/rolling_activity.py`, `sql/data_freshness.sql` | okna kroczące 7 dni | Bez wpływu. | nie | U |

### Miejsca wymagające zmian (tylko przy D3 w stronę 06:00)

| Plik | Co zmienić | Test, który zmieni wynik | U/P |
|---|---|---|---|
| `raport_tygodniowy.py:22,24` | `time.min` → `time(6, 0)` | `tests/test_raport.py:70` `==1` → `==2`; `:75` `==1` → `==2`. Test trzeba przepisać na granice 06:00. | U |
| `raport_tygodniowy.py:63` | Poniedziałek przed 06:00 → poprzedni tydzień (tylko dla `now`) | `tests/test_raport.py:54` `==2` → `==1`. Nazwa testu z wiersza 43 do zmiany. | U |
| `definicje.md:7,11`, `raport_tygodniowy.py:92`, `README.md:16` | Opis reguły 06:00 | brak | U |
| `sql/*.sql` | Usunąć albo przepisać na `bookings.starts_at_utc` | brak testów | U / P |
| `exports/finance_partition.py` | Raczej bez zmian, bo zmiana przenumerowałaby partycje | `tests/test_export_contract.py:7-8` tylko przy zmianie sygnatury | P |

## Luki w testach (scalone)

### API (`rezerwo-app`)

1. **`HttpSmokeTests.Lisbon_room_availability_resolves_office_time_zone`** (`HttpSmokeTests.cs:27`, popr.) sprawdza tylko kod 200. Propozycja: dokładne `startsAtUtc`/`endsAtUtc` dla znanej rezerwacji, plus data zmiany czasu (2026-10-25).
2. **`HttpSmokeTests.Seeded_http_endpoints_do_not_return_server_errors`** (`:12`, popr.) używa tylko użytkownika 1. Propozycja: smoke `/rooms` dla użytkowników 7, 8 i 9, bo może tam pojawić się 500 po `JOIN`.
3. **Dostęp:**
   - manager 7 z `?officeId=2` → brak pola,
   - brak nagłówka i `X-User-Id: 999` → 200 bez pola,
   - pracownik Lizbony (3) → brak pola,
   - admin z claimem `office_id=1` → pole przy salach Lizbony (asercja wprost).
4. **Granica bieżącego tygodnia:** plan testuje tylko zegar 05:30Z. Propozycja: Warszawa `2026-11-30T04:59:59Z` i `05:00:00Z`, niedziela `2026-12-06T22:00Z` dla obu biur.
5. **Zmiana czasu:** propozycja: zegar `2027-03-24T12:00Z`.
   - Warszawa: `[2027-03-22T05:00Z, 2027-03-29T04:00Z)`.
   - Lizbona: `[2027-03-22T06:00Z, 2027-03-29T05:00Z)`.
   - Analogicznie jesień 2026-10-25.
6. **Ochrona przed `OccupancyWindow`:** rezerwacja w Warszawie `2026-11-29T23:30Z` (pon. 00:30 lokalnie) nie może się liczyć w tygodniu od 30.11.
7. **Statusy i filtry:** `pending` się nie liczy. Rezerwacja w sali odrzuconej przez filtr `equipment` nie zmienia licznika innych sal.
8. **Format daty:** wstawić rezerwację przez `POST /bookings` (ścieżka produkcyjna) zamiast SQL i sprawdzić, że jest liczona. P: inny format przy `DateTimeOffset`.
9. **Inne trasy:** `POST /admin/rooms` bez pola. Niskie ryzyko.

### E2E (`rezerwo-e2e`)

AGENTS.md zabrania tu zmian domenowych, więc poniżej są tylko asercje.

10. **Role:** testy tylko dla pracownika 1. Propozycja:
    - manager 7: pole przy salach 1–5, brak przy 7–9,
    - manager 8: odwrotnie,
    - admin 9: pole przy wszystkich aktywnych salach, wartości całkowite ≥ 0, brak sali 6.
11. **Pracownik z biura 2** (3): brak pola.
12. **Pole tylko w `GET /rooms`:** sprawdzić brak pola w `/rooms/{id}/availability` i `/offices`.
13. **Wartości licznika:** nie w e2e (żywy zegar i seed są niestabilne), tylko w `WeeklyRoomCountTests`. P.
14. **Kontrakt poza CI:** `npm test` bez `REZERWO_API_URL` pomija kontrakt.

### Raporty (`rezerwo-reports`)

15. **Tylko jedna strefa:** fixture ma tylko Warszawę (`tests/test_raport.py:17`). Propozycja: biuro LIS i `now = 2026-11-30T05:30Z`.
16. **Okno pon. 00:00–06:00:** jedyny przypadek (`:54`) utrwala zachowanie sprzeczne z API.
17. **Zgodność z API:** brak testu na tabeli z `REZ-101.md`. Dziś taki test by nie przeszedł (D3).
18. **Zmiana czasu:** test obejmuje tylko wiosnę, tylko Warszawę i tylko koniec tygodnia. Brak jesieni i Lizbony.
19. **Złota reguła 3:** testy używają rezerwacji około północy. Brak przypadków 08:00 i 19:30, które pokazałyby, że obie definicje dają tu ten sam wynik.
20. **Format zapisu:** format Microsoft.Data.Sqlite (`"2026-12-09 09:00:00"`) nie jest testowany.
21. **CLI i reszta modułów:** `--tydzien`, `main`, `rolling_activity`, `partition_key` sprzed epoki i kolejność biur w `rows_for_report` nie mają testów.

## Uwagi poboczne (poza zakresem REZ-101)

- `BookingService.cs:31-34`: według podagenta `app` minimalne wyprzedzenie porównuje start w strefie domyślnej z „teraz” w strefie biura. Dla Lizbony może to dać różnicę 1 h. P, niezweryfikowane.
- Podagent `app` zgłosił możliwą usterkę mapowania biura w `web/packages/api-client` (`mapRoom`). Instrukcja warsztatu zabrania diagnozować przygotowane usterki frontendu przed W5, więc jej nie analizowałem. Zostawiam do W5.

## Do potwierdzenia uruchomieniem

- `./check.sh api` po etapie 1 planu `REZ-101-with-lsp.md`.
- `REZERWO_API_URL=http://localhost:5078 npm test -- --project api` w `rezerwo-e2e` po implementacji.
- `pytest` w `rezerwo-reports` bez zmian w kodzie, jako punkt odniesienia przed D3.
