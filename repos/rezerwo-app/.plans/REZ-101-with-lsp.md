# REZ-101: Plan zweryfikowany z LSP

Data: 2026-12-15. Podstawa: `.plans/REZ-101.md`, `.plans/REZ-101-changes.md`, `.plans/REZ-101-clarifications.md` (gałąź `REZ-101-plan`).

Metoda:
- LSP z kontenera `dotnet` (`docker compose -f ../../compose.yml exec -T dotnet csharp-definition PLIK WIERSZ KOLUMNA [metody]`),
- lektura kodu,
- wcześniejsze uruchomienie `api/lib/Rezerwo.Finance.Weeks.dll` w osobnym programie poza repozytorium (zachowanie biblioteki w czasie działania).

## Ustalenia z LSP

| Zapytanie (plik:wiersz:kolumna) | Definicja | Wniosek |
|---|---|---|
| `Rooms/RoomsController.cs:61:32` + `metody` | `decompiled/Rezerwo.Finance.Weeks.FinanceWeek.cs:12` `public static DateOnly LocalDay(DateTimeOffset instant, TimeZoneInfo zone)`; metody: `FollowingMidnightUtc`, `LocalDay`, `Bounds` | Biblioteka ma tylko trzy metody. Nie ma metody, która zwraca „bieżący tydzień” dla chwili. |
| `Rooms/RoomsController.cs:62:38` | `FinanceWeek.cs:7` `public static DateTimeOffset FollowingMidnightUtc(DateOnly day, TimeZoneInfo zone)` | `Availability` to jedyny obecny użytkownik biblioteki. |
| `Rooms/RoomsController.cs:35:30` | `Rooms/RoomModels.cs:3` `public sealed record Room(` | `Room` jest rekordem pozycyjnym. Nowy parametr dopisujemy na końcu. |
| `Rooms/RoomsController.cs:19:33` | `Infrastructure/Db.cs:55` `public SqliteConnection Open()` | Test może otworzyć połączenie przez `app.Services.GetRequiredService<Db>().Open()`. |
| `Rooms/AdminRoomsController.cs:15:15` | `AdminRoomsController.cs:64` `private bool AllowedOffice(int officeId)` | Metoda jest prywatna. Sprawdza tylko `admin` albo zgodność claimu `office_id`, **bez roli**. Rolę wymusza atrybut klasy `Authorize(Roles = "office_manager,admin")`. |

## Zachowanie `FinanceWeek` w czasie działania

LSP pokazuje tylko sygnatury. Zachowanie sprawdziłem uruchomieniem:

- `LocalDay` zwraca zwykłą datę lokalną, bez przesunięcia o 06:00.
- `Bounds(day)` zwraca poniedziałek 06:00 i następny poniedziałek 06:00 jako **czas lokalny** (`DateTimeKind.Unspecified`).
- Dla Lizbony przy `2026-11-30T05:30Z` krok 4 z `REZ-101.md` daje tydzień `[30.11 06:00, 07.12 06:00)` zamiast `[2026-11-23T06:00Z, 2026-11-30T06:00Z)`.

Krok 4 planu jest więc błędny, a warunek z kroku 5 („zatrzymaj się przy rozbieżności”) jest spełniony.

## Plan implementacji (poprawiony)

### Etap 1: testy (najpierw powinny nie przechodzić)

1. Dodaj `api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs` z tabelą rezerwacji i oczekiwaniami z `REZ-101.md` (bez zmian).
2. Ustaw `app.Clock.AdjustTime(2026-11-30T05:30:00Z)` przed `CreateClient()`. Po `CreateClient()` otwórz bazę przez `Db.Open()`, usuń rezerwacje z seeda i wstaw własne z `DateTime` w UTC.
3. Uruchom `./check.sh api`. Nowe testy nie przechodzą, pozostałe przechodzą.

### Etap 2: granice tygodnia

4. Wstrzyknij `TimeProvider` do `RoomsController` (`RoomsController(Db db, TimeProvider time)`).
5. Dodaj prywatną metodę (albo `internal static` w `Rooms/`) liczącą bieżący tydzień biura w UTC:
   ```
   day = FinanceWeek.LocalDay(now, zone)
   (s, e) = FinanceWeek.Bounds(day, zone)
   start = ConvertTimeToUtc(s, zone); end = ConvertTimeToUtc(e, zone)
   if now < start: (s, e) = Bounds(day.AddDays(-7), zone), przelicz ponownie na UTC
   zwróć (start, end) z Kind = Utc
   ```
6. **Nie zmieniaj biblioteki.** Zmiana `LocalDay` zepsułaby `Availability`, którego jedyny test HTTP sprawdza tylko kod 200.
7. Nie używaj `OccupancyWindow.ForOffice`. Liczy tydzień od poniedziałku 00:00.

### Etap 3: zapytanie, kontrakt i dostęp

8. W `List` dołącz `offices`. Kolumny sal poprzedź `r.`, bo `offices` też ma `id` i `name`. Dodaj `time_zone` do `RoomRow`, z nazwą zgodną z aliasem w `SELECT`.
9. Dodaj do `Room` ostatni parametr `[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? bookings_in_week`.
10. Widoczność: `User.IsInRole("admin")` → wszystkie biura; `User.IsInRole("office_manager")` i claim `office_id` → tylko to biuro; pozostali → żadne. **Nie kopiuj samego warunku z `AllowedOffice`.** Bez sprawdzenia roli pracownik z biura 1 dostałby pole, bo trasa `GET /rooms` nie ma `[Authorize]`.
11. Zlicz potwierdzone rezerwacje tylko dla widocznych biur: `starts_at_utc >= @start AND starts_at_utc < @end`, jedno zapytanie na biuro. Sale bez wyniku dostają 0, a sale z biur niewidocznych `null`.
12. Uruchom `./check.sh api`, a potem `../rezerwo-e2e` z `REZERWO_API_URL` (`api-rooms.spec.ts`).

## Kryteria akceptacji

Bez zmian względem `REZ-101.md`. Dodatkowo:

- pracownik z biura sali (`X-User-Id: 1`, biuro 1) nie dostaje pola (test na regułę z kroku 10),
- `GET /rooms/{id}/availability` zwraca te same przedziały co przed zmianą.

## Ryzyka

- Rozbieżność z `rezerwo-reports` (poniedziałek 00:00) pozostaje do decyzji D3.
- `Bounds` zwraca czas lokalny. Pominięcie konwersji na UTC przesuwa tydzień o 1–2 godziny i nie widać tego w typie.
