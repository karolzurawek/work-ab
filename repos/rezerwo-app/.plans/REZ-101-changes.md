# REZ-101: Lista zmian w plikach

Ścieżki są podane względem katalogu głównego klonu warsztatowego. Decyzje D1–D3 opisuje `REZ-101-clarifications.md`.

## Zmień `repos/rezerwo-app/api/src/Rezerwo.Api/Rooms/RoomsController.cs`

- Wstrzyknij `TimeProvider` do `RoomsController`, obok `Db`.
- W `List` pobierz `time_zone` biura razem z salą, przez `JOIN offices` w zapytaniu i nowe pole w `RoomRow`.
- Ustal, które biura użytkownik może zobaczyć z licznikiem:
  - administrator widzi wszystkie,
  - `office_manager` widzi tylko biuro z claimu `office_id`,
  - pozostali nie widzą żadnego.
- Dla każdego takiego biura wyznacz granice tygodnia:
  - `now = time.GetUtcNow()`,
  - `day = FinanceWeek.LocalDay(now, zone)`,
  - `(start, endExclusive) = FinanceWeek.Bounds(day, zone)`.
- Zlicz potwierdzone rezerwacje sal tego biura warunkiem `starts_at_utc >= @start AND starts_at_utc < @end`. Przekaż granice jako `DateTime` w UTC.
- Ustaw `bookings_in_week` na wynik albo 0 dla widocznych biur, a `null` dla pozostałych.
- Nie zmieniaj `Availability`.

## Zmień `repos/rezerwo-app/api/src/Rezerwo.Api/Rooms/RoomModels.cs`

- Dodaj do `Room` ostatni parametr `[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? bookings_in_week`.
- `Room` jest używany tylko w `RoomsController.List`. Nie zmieniaj `Office` ani `RoomRequest`.

## Dodaj `repos/rezerwo-app/api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs`

- Ustaw `ApiFactory.Clock.AdjustTime(2026-11-30T05:30:00Z)` przed `CreateClient()`.
- Usuń rezerwacje z seeda i wstaw rezerwacje z tabeli w `REZ-101.md`. Wstawiaj je bezpośrednio do odizolowanej bazy, z parametrami `DateTime` w UTC.
- Sprawdź odpowiedzi jako `JsonElement`:
  - dokładne identyfikatory sal i liczniki dla administratora, managera Warszawy, filtra `officeId`, filtra `equipment` (`PROJEKTOR`, `Projektor`) i połączenia filtrów,
  - brak pola dla pracownika i dla sal z obcego biura,
  - brak pola w `GET /rooms/{id}/availability` i `GET /offices`.

## Sprawdź bez zmian `repos/rezerwo-e2e/tests/api-rooms.spec.ts`

Przy wariancie D2 pracownik nie dostaje pola, więc kontrakt kluczy się nie zmienia. Zmień test tylko wtedy, gdy D2 zostanie rozstrzygnięte inaczej.
