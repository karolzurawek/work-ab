# REZ-101: Analiza wpływu (praca w jednym wątku)

Data: 2026-12-15. Podstawa: `.plans/REZ-101-with-lsp.md` oraz `REZ-101.md`, `REZ-101-changes.md` i `REZ-101-clarifications.md`.
Sprawdzony kod: `rezerwo-app/api`, `rezerwo-app/web` (tylko konsumenci `GET /rooms`), `rezerwo-e2e`, `rezerwo-reports` i `.github/workflows/rooms-ci.yml`.
Nie diagnozowałem usterek frontendu (zgodnie z `AGENTS.md`, przed W5).

## 1. Podsumowanie

| Projekt | Wpływ | Czy wymaga zmian w REZ-101? |
|---|---|---|
| `rezerwo-app/api` | Bezpośredni: `RoomsController`, `Room` i nowe testy | **Tak** |
| `rezerwo-app/web` | Pośredni: `api-client` mapuje `GET /rooms` | Nie. Nowe pole jest ignorowane. |
| `rezerwo-e2e` | Kontrakt kluczy `GET /rooms` w `api-rooms.spec.ts`; martwa fixture `occupancy-response.ts` | Nie (przy D2). Trzeba uruchomić lokalnie. |
| `rezerwo-reports` | Semantyczny: inna definicja tygodnia (D3) | Nie. Rozbieżność zostaje do decyzji D3. |
| Rooms CI | Nie uruchamia testów .NET, testu API ani pytest | Nie. Weryfikacja zostaje lokalna. |

## 2. Zależności

### 2.1. W `rezerwo-app/api`

```
GET /rooms ── RoomsController.List
               ├─ Db.Open()                                   (Infrastructure/Db.cs)
               ├─ rooms JOIN offices (time_zone)              (001_init.up.sql)
               ├─ TimeProvider  ← DI: Program.cs:10 / ApiFactory.Clock
               ├─ FinanceWeek.LocalDay / Bounds               (api/lib/Rezerwo.Finance.Weeks.dll)
               ├─ claimy ClaimTypes.Role + office_id          (DevAuthenticationHandler)
               └─ bookings(status, starts_at_utc)             (indeks ix_bookings_room_time)
```

- **`TimeProvider`** jest już zarejestrowany jako singleton (`Program.cs:10`), a `ApiFactory` podmienia go na `FakeTimeProvider`. Nie trzeba zmieniać DI. Wystarczy rozszerzyć konstruktor (`RoomsController(Db db, TimeProvider time)`).
- **`FinanceWeek`** ma dziś jednego użytkownika: `RoomsController.Availability` (`LocalDay` i `FollowingMidnightUtc`). Plan nie zmienia biblioteki, więc `Availability` pozostaje bez zmian. To właściwa decyzja, bo `Availability` nie ma testu wartości (patrz 4.3).
- **`OccupancyWindow.ForOffice`** liczy tydzień od poniedziałku 00:00. Używają go tylko testy `OccupancyWindowTests`. Plan słusznie go nie używa. Istnienie dwóch helperów tygodnia o różnej semantyce w `Rooms/` grozi pomyłką przy kolejnych zadaniach (patrz ryzyko R4).
- **Uwierzytelnienie**: `AddAuthentication("DevHeader")` ustawia domyślny schemat, więc `UseAuthentication()` wypełnia `User` również na trasie bez `[Authorize]`. Bez nagłówka albo z nieznanym `X-User-Id` handler zwraca `Fail`. Wtedy `User` jest anonimowy, a `GET /rooms` nadal zwraca 200, bez pola. To zgodne z założeniem z `REZ-101-clarifications.md`.
- **Wzorzec ról**: `BookingsController` ma `Admin()` i `Manager()` (`User.IsInRole(...)`). Do reguły widoczności z kroku 10 lepiej pasuje ten wzorzec niż `AdminRoomsController.AllowedOffice`, który nie sprawdza roli (potwierdza to LSP w planie).
- **Format dat w SQLite**: `starts_at_utc` to `TEXT`. Seed (`SqliteExtensions.InsertBooking`) i `BookingService` zapisują przez parametr `DateTime`/`DateTimeOffset.UtcDateTime`, więc Microsoft.Data.Sqlite zapisuje format `yyyy-MM-dd HH:mm:ss[.FFFFFFF]`. Porównanie `starts_at_utc >= @start` działa leksykograficznie tylko wtedy, gdy parametry też są `DateTime` (zob. luka T4).

### 2.2. Między projektami

| Od | Do | Rodzaj zależności |
|---|---|---|
| `rezerwo-app/web/packages/api-client` (`ApiRoom`, `mapRoom`, `getRooms`) | `GET /rooms` | Konsument HTTP. Zna konkretne pola, a dodatkowe ignoruje. `Room` po stronie web nie ma `bookings_in_week` (zgodnie z zakresem). |
| `rezerwo-e2e/tests/api-rooms.spec.ts` | `GET /rooms` jako `X-User-Id: 1` | Dokładny zestaw 7 kluczy. Działa tylko z `REZERWO_API_URL`. |
| `rezerwo-e2e/tests/fixtures/occupancy-response.ts` | (brak użycia) | Fixture z `bookings_in_week: 1` dla granicy poniedziałek 00:00 (`2026-12-13T23:00:00Z`). Żaden spec jej nie importuje. |
| `rezerwo-reports/definicje.md` | nazwa pola | Źródło nazwy `bookings_in_week` (D1). |
| `rezerwo-reports/raport_tygodniowy.py` | schemat SQLite (`rooms`, `offices`, `bookings`) | Ta sama metryka, ale tydzień od poniedziałku 00:00 (D3). Nie zależy od API. |
| `rezerwo-reports/sql/*.sql` | widoki spoza schematu aplikacji (`room_occupancy_day`, `booking_fact`, `room_source`) | Też poniedziałek 00:00 (`strftime('%w')`, `date_trunc('week')`, `%W`). Bez wpływu na REZ-101. |

## 3. Miejsca wymagające zmian

### 3.1. `rezerwo-app` (zakres REZ-101)

| Plik | Zmiana | Uwagi z analizy |
|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | Konstruktor z `TimeProvider`; `List` z `JOIN offices`, prefiks `r.` w kolumnach i `o.time_zone`; widoczność według roli; zliczanie w biurze | `RoomRow` jest `file sealed record` z pozycyjnym mapowaniem Dappera po nazwach kolumn. Nowe pole musi mieć nazwę zgodną z aliasem (`time_zone`). Po `JOIN` kolumny `id`, `name` i `office_id` bez prefiksu będą niejednoznaczne (`offices.id`, `offices.name`), co skończy się błędem SQLite. |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` (helper tygodnia) | Wyznaczanie `[start, end)` w UTC z `LocalDay`, `Bounds`, `ConvertTimeToUtc` i cofnięciem o 7 dni, gdy `now < start` | Jeśli helper ma mieć testy jednostkowe, zrób go `public static`, tak jak `OccupancyWindow`. Projekt nie ma `InternalsVisibleTo`, więc `internal static` z kroku 5 nie będzie widoczny w testach. |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | Ostatni parametr `Room`: `[property: JsonIgnore(Condition = WhenWritingNull)] int? bookings_in_week` | Potrzebny `using System.Text.Json.Serialization;`. Bez prefiksu `property:` atrybut trafi na parametr konstruktora i nie zadziała przy serializacji. `Room` używa tylko `RoomsController.List` (LSP i grep). |
| `api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs` | Nowy plik: scenariusze z `REZ-101.md` i kryteria dodatkowe z planu z LSP | Patrz sekcja 4. |

Bez zmian: `Program.cs` (DI gotowe), migracje (schemat wystarcza), `OfficesController`, `AdminRoomsController`, `OccupancyWindow`, biblioteka `Rezerwo.Finance.Weeks.dll`, `web/`.

### 3.2. `rezerwo-e2e`

- `tests/api-rooms.spec.ts`: **bez zmian** przy D2, bo pracownik (`1`) nie dostaje pola. Trzeba to potwierdzić uruchomieniem z `REZERWO_API_URL` (sam CI tego nie zrobi, patrz 5).
- `tests/fixtures/occupancy-response.ts`: **bez zmian w REZ-101**, ale do odnotowania. Fixture koduje regułę poniedziałku 00:00. Według reguły z wiki (06:00) obie rezerwacje (`22:59:59Z` i `23:00:00Z` 13.12, czyli niedziela 23:59:59 i poniedziałek 00:00 w Warszawie) należą do **tego samego**, poprzedniego tygodnia. Licznik API dla tygodnia od 07.12 dałby więc 2, a nie 1. Jeśli ktoś w przyszłości podepnie tę fixture pod API, test będzie fałszywie czerwony albo ktoś „naprawi” API na 00:00. Zależy od D3.
- `AGENTS.md` w `rezerwo-e2e` zabrania zmian domenowych w tym repozytorium. To potwierdza, że zmiany, jeśli w ogóle, dotyczą tylko testów.

### 3.3. `rezerwo-reports`

- **Bez zmian w REZ-101.** `raport_tygodniowy.py` (`_week_bounds`: `time.min`, czyli 00:00) i `definicje.md` („Monday at 00:00”) są niezgodne z regułą z wiki (06:00).
- Skutek dla użytkownika: rezerwacje z poniedziałku od 00:00 do 05:59 czasu lokalnego API policzy do poprzedniego tygodnia, a raport do bieżącego. `definicje.md` wprost wymaga, żeby „other systems … give the same results”. Po wdrożeniu REZ-101 to wymaganie będzie formalnie naruszone, dopóki D3 nie zostanie rozstrzygnięta.
- Test `test_boundary_and_dst_week_end_are_local_boundaries` utrwala granicę 00:00. Gdy D3 wybierze 06:00, ten test i `test_report_shows_new_week_at_0030_on_monday_office_time` trzeba będzie zmienić świadomie.

## 4. Luki w testach

### 4.1. Luki w planie testów REZ-101 (do uzupełnienia w `WeeklyRoomCountTests.cs`)

| # | Luka | Dlaczego istotna | Propozycja |
|---|---|---|---|
| T1 | **Brak przypadku zmiany czasu (DST).** Tabela obejmuje tylko listopad i grudzień (stały offset). | `Bounds` zwraca czas lokalny (`Unspecified`). Błędna konwersja (np. stały offset biura zamiast `ConvertTimeToUtc` dla każdej granicy osobno) przejdzie wszystkie obecne testy. Tydzień 23.03–30.03.2026 w Warszawie: start `05:00Z`, koniec `04:00Z`. Tydzień 19.10–26.10.2026: start `04:00Z`, koniec `05:00Z`. | Testy jednostkowe helpera tygodnia (`public static`) dla obu stref i obu zmian czasu, z asercją dokładnych granic UTC. |
| T2 | **Brak bezpośredniej asercji granic tygodnia.** Granice są weryfikowane tylko pośrednio przez liczniki. | Krok 5 (cofnięcie o 7 dni, gdy `now < start`) to nowa logika. Licznik 2 może wyjść przypadkiem przy innych granicach. | Test helpera: Lizbona `2026-11-30T05:30Z` daje `[2026-11-23T06:00Z, 2026-11-30T06:00Z)`; Lizbona `2026-11-30T06:00Z` daje nowy tydzień; Warszawa `2026-11-30T04:59:59Z` daje poprzedni tydzień. Do tego Kind = `Utc`. |
| T3 | **Brak testu chwili dokładnie na granicy zegara.** | `now == start` musi dać bieżący tydzień (warunek `<`, a nie `<=`). | Przypadek z T2 dla `now = 06:00:00` lokalnie. |
| T4 | **Format wstawianych dat w teście.** | Jeśli test wstawi `starts_at_utc` jako tekst ISO (`2026-11-30T05:00:00Z`), porównanie z parametrem `DateTime` (`2026-11-30 05:00:00`) będzie leksykograficznie błędne (`'T' > ' '`). Test może wtedy przejść albo nie przejść z niewłaściwego powodu. | W teście wstawiaj wyłącznie parametry `DateTime` z `DateTimeKind.Utc`, tak jak seed. Najlepiej z małą metodą pomocniczą w teście. |
| T5 | **Anonimowe żądanie i nieznany użytkownik.** | Założenie „bez nagłówka = jak pracownik” jest tylko w clarifications i nie ma testu. Trasa nie ma `[Authorize]`. | `GET /rooms` bez `X-User-Id` i z `X-User-Id: 999`: 200, brak pola przy każdej sali. |
| T6 | **Manager z filtrem obcego biura.** | Kombinacja `officeId=2` dla managera Warszawy (`7`) sprawdza, że filtr i widoczność się nie mieszają. | Oczekiwanie: sale 7–9, wszystkie bez pola. |
| T7 | **Pracownik nie powoduje zapytań zliczających** (krok 9 planu bazowego). | To wymaganie wydajnościowe bez testu. | Akceptowalne jako przegląd kodu. Test wymagałby instrumentacji `Db`, więc nie jest wart kosztu. Odnotować w PR. |
| T8 | **Pole jako liczba, nie string.** | D1 mówi o liczbie całkowitej. Asercja przez `GetInt32()` na `JsonElement` wymusza `ValueKind.Number`. | Używaj `GetInt32()`, nie `ToString()`. |
| T9 | **Rezerwacja sali nieaktywnej w biurze widocznym.** | Sala 6 (Bzura) nie może zmienić licznika innych sal ani pojawić się na liście. | Już jest w tabeli. Upewnij się, że asercja sprawdza dokładny zbiór identyfikatorów, a nie tylko obecność 1 i 7. |

### 4.2. Istniejące testy, których zmiana może dotknąć

| Test | Ryzyko | Ocena |
|---|---|---|
| `HttpSmokeTests.Seeded_http_endpoints_do_not_return_server_errors` (`/rooms` jako `1`) | Błąd SQL po `JOIN` (niejednoznaczne kolumny) daje 500 | Wykryje problem. To dobry test dymny. |
| `HttpSmokeTests.Lisbon_room_availability_resolves_office_time_zone` | Pobiera `/rooms?officeId=2` jako pracownik i szuka `name == "Tejo"` | Przy prefiksie `r.name` bez aliasu Dapper nadal mapuje `name`. Brak ryzyka, jeśli zachowasz nazwy kolumn. |
| `OccupancyWindowTests` | Bez zmian | Bez wpływu. |
| `rezerwo-e2e/tests/api-rooms.spec.ts` | Dodatkowy klucz dla pracownika | Wykryje naruszenie D2, ale tylko przy uruchomieniu z `REZERWO_API_URL`. |
| `rezerwo-app/web/packages/api-client/src/index.test.ts` | Mock `fetch`, nie prawdziwe API | Bez wpływu. Nie wykryje zmian kontraktu. |

### 4.3. Luki istniejące wcześniej, które REZ-101 uwidacznia

- **`Availability` nie ma testu wartości.** Jedyne testy HTTP sprawdzają kod 200. Kryterium z planu („`GET /rooms/{id}/availability` zwraca te same przedziały co przed zmianą”) **nie ma dziś jak zostać sprawdzone automatycznie**. Proponuję test charakteryzujący przed zmianą: rezerwacja w Lizbonie i Warszawie, data z DST i bez, asercja dokładnych `startsAtUtc`/`endsAtUtc`. Chroni też przed przyszłą „poprawką” `FinanceWeek.LocalDay`.
- **Brak testu kontraktu `GET /rooms` w testach .NET.** Zestaw kluczy jest sprawdzany tylko w e2e, które CI pomija (patrz 5). Warto dodać w `WeeklyRoomCountTests` asercję pełnego zestawu kluczy dla pracownika, czyli odpowiednik `api-rooms.spec.ts`.
- **`rezerwo-reports` nie ma testu zgodności z API.** To akceptowalne (`AGENTS.md` zabrania zależności od aplikacji), ale oznacza, że rozbieżność D3 nie zostanie wykryta automatycznie.

## 5. Weryfikacja w CI: ważne ograniczenie

`.github/workflows/rooms-ci.yml` uruchamia tylko:
- `unit`: `vitest run` w `rezerwo-app/web`,
- `e2e`: `npm test` w `rezerwo-e2e` **bez `REZERWO_API_URL`**, więc projekt `api` (`api-rooms.spec.ts`) w ogóle się nie uruchamia.

CI **nie uruchamia** `dotnet test` ani `pytest`. Zielone Rooms CI na PR-ze REZ-101 nie dowodzi więc niczego o zmianie w API. Dowodami muszą być lokalne uruchomienia:
1. `./check.sh api` (z `repos/rezerwo-app`),
2. `npm test` w `rezerwo-e2e` z `REZERWO_API_URL` wskazującym działające API (projekt `api`),
3. opcjonalnie `pytest` w `rezerwo-reports`, żeby potwierdzić brak regresji (zmiana go nie dotyka).

Wyniki 1 i 2 warto opisać w PR-ze, bo recenzent nie zobaczy ich w zakładce Checks.

## 6. Ryzyka

| # | Ryzyko | Prawdopodobieństwo / skutek | Mitygacja |
|---|---|---|---|
| R1 | Pominięta konwersja `Bounds` z czasu lokalnego na UTC przesuwa tydzień o 1–2 h | Średnie / błędne liczniki tylko na granicach | T1, T2 i asercja `Kind == Utc` |
| R2 | Niejednoznaczne kolumny po `JOIN offices` | Wysokie przy nieuwadze / 500 na `GET /rooms` | Prefiksy `r.` i `o.`, test dymny |
| R3 | Kopia `AllowedOffice` bez roli ujawnia pole pracownikowi | Średnie / naruszenie D2 | Test pracownika (`1`) i e2e `api-rooms.spec.ts` lokalnie |
| R4 | Trzy różne definicje tygodnia w ekosystemie: wiki/API 06:00, `OccupancyWindow` i raporty 00:00, fixture e2e 00:00 | Pewne / niespójne liczby dla poniedziałku 00:00–06:00 | Decyzja D3. Nazwa helpera powinna wskazywać regułę (np. „finance week”), a komentarz w PR-ze powinien wskazywać D3. |
| R5 | Zielone CI odebrane jako dowód poprawności API | Wysokie / regresja niewidoczna w PR | Sekcja 5: lokalne wyniki w opisie PR |
| R6 | Jedno zapytanie zliczające na każde widoczne biuro | Niskie (2 biura) / wydajność | Akceptowalne, bo indeks `ix_bookings_room_time` zaczyna się od `room_id`. Przy wielu biurach można przejść na jedno zapytanie z `JOIN`. |

## 7. Rekomendacje do planu (krótko)

1. Wydziel helper tygodnia jako `public static` (np. `Rooms/FinanceWeekWindow.cs`) i dodaj testy jednostkowe granic: T1, T2 i T3.
2. Przed zmianą `RoomsController` dodaj test charakteryzujący `Availability` z dokładnymi przedziałami.
3. Uzupełnij `WeeklyRoomCountTests` o T5, T6 i asercję pełnego zestawu kluczy dla pracownika.
4. Wstawiaj rezerwacje testowe wyłącznie przez parametry `DateTime` w UTC (T4).
5. W opisie PR-a podaj wyniki `./check.sh api` i e2e z `REZERWO_API_URL` oraz zaznacz, że Rooms CI ich nie obejmuje.
6. Nie zmieniaj `rezerwo-e2e` ani `rezerwo-reports` w REZ-101. Odnotuj w D3 fixture `occupancy-response.ts` i testy granic w `test_raport.py` jako elementy do zmiany po decyzji.
