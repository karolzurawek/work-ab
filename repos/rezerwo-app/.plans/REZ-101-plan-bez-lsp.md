# REZ-101: Weryfikacja planu na podstawie kodu (bez LSP)

Data: 2026-12-15. Zakres: `.plans/REZ-101.md` i `.plans/REZ-101-changes.md` z commita `6b87d47` (gałąź `REZ-101-plan`).

Metoda:
- lektura kodu API, testów, seeda, migracji i klienta webowego,
- uruchomienie poza repozytorium małego programu, który wołał `api/lib/Rezerwo.Finance.Weeks.dll` dla chwil granicznych.

LSP nie był używany.

## Werdykt

Plan zgadza się z kodem prawie we wszystkim, ale **krok 4 (wyznaczanie granic tygodnia) jest błędny**. Kroki 6 i 8 oraz konfiguracja testów wymagają uzupełnień.

## Rzeczywiste zachowanie `FinanceWeek`

| Metoda | Zachowanie |
|---|---|
| `LocalDay(DateTimeOffset now, TimeZoneInfo zone) -> DateOnly` | Zwraca zwykłą datę kalendarzową w strefie biura. Nie przesuwa dnia o 06:00: dla Warszawy w poniedziałek 00:30 zwraca poniedziałek. |
| `Bounds(DateOnly day, TimeZoneInfo zone) -> (DateTime start, DateTime endExclusive)` | Zwraca poniedziałek 06:00 i następny poniedziałek 06:00 tygodnia (od poniedziałku do niedzieli), do którego należy `day`. Oba czasy są **lokalne** (`DateTimeKind.Unspecified`), nie UTC. |
| `FollowingMidnightUtc(DateOnly day, TimeZoneInfo zone) -> DateTimeOffset` | Zwraca północ następnego dnia lokalnego w UTC. Dla Warszawy i dnia 2026-11-30: `2026-11-30T23:00Z`. Dla Lizbony: `2026-12-01T00:00Z`. |

Wyniki programu, które pokazują problem:

| Strefa | `now` (UTC) | Czas lokalny | `LocalDay` | `Bounds` (lokalnie) | Oczekiwane według wiki |
|---|---|---|---|---|---|
| Europe/Warsaw | 2026-11-30T05:30Z | pon. 06:30 | 2026-11-30 | [30.11 06:00, 07.12 06:00) | [30.11 05:00Z, 07.12 05:00Z) |
| Europe/Warsaw | 2026-11-29T23:30Z | pon. 00:30 | 2026-11-30 | [30.11 06:00, 07.12 06:00) | [23.11 05:00Z, 30.11 05:00Z) |
| Europe/Lisbon | 2026-11-30T05:30Z | pon. 05:30 | 2026-11-30 | [30.11 06:00, 07.12 06:00) | [23.11 06:00Z, 30.11 06:00Z) |
| Europe/Lisbon | 2026-11-29T23:30Z | niedz. 23:30 | 2026-11-29 | [23.11 06:00, 30.11 06:00) | [23.11 06:00Z, 30.11 06:00Z) |

Wnioski:
1. W poniedziałek przed 06:00 czasu lokalnego `Bounds(LocalDay(now))` zwraca tydzień, który się jeszcze nie zaczął.
2. Granice z `Bounds` są lokalne. Porównanie ich bez przeliczenia z `starts_at_utc` przesuwa tydzień o przesunięcie strefy: w Warszawie o 1 godzinę zimą i 2 godziny latem.

## Ocena kroków implementacji

| Krok | Ocena | Uwagi |
|---|---|---|
| 1–2: testy najpierw | Poprawne | Brakuje sposobu dostępu do bazy w teście (sekcja „Kryteria akceptacji i dane testowe”). |
| 3: `TimeProvider` w `RoomsController` | Poprawny | `TimeProvider` jest zarejestrowany w `Program.cs`. `ApiFactory` podmienia go na `FakeTimeProvider`. |
| 4: `LocalDay` + `Bounds` | **Błędny** | Trzeba (a) przeliczyć `start` i `endExclusive` na UTC przez `TimeZoneInfo.ConvertTimeToUtc(..., zone)`; (b) jeśli `now < startUtc`, użyć `Bounds(day.AddDays(-7), zone)`. Lokalna 06:00 zawsze istnieje i jest jednoznaczna, bo zmiany czasu w obu strefach są w nocy z soboty na niedzielę. |
| 5: „przy rozbieżności zatrzymaj się” | Do zastąpienia | Rozbieżność jest potwierdzona. Ten warunek zastępuje korekta z kroku 4. Biblioteki nie trzeba poprawiać. |
| 6: zliczanie przez `starts_at_utc` | Poprawne kierunkowo | Granice trzeba przekazać jako `DateTime` z `Kind = Utc`. Wtedy format parametru zgadza się z zapisem w seedzie i w `BookingService`. |
| 6: `JOIN offices` | Niekompletne | `offices` też ma kolumny `id` i `name`, więc kolumny sal trzeba poprzedzić `r.`. `RoomRow` to rekord pozycyjny mapowany przez Dappera. Nowy parametr `time_zone` musi pasować nazwą do aliasu w `SELECT`. |
| 7: `int? bookings_in_week` z `[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]` | Poprawny | `Room` jest używany tylko w `RoomsController.List`. Domyślna polityka camelCase nie zmienia nazwy pola. Klient webowy (`web/packages/api-client`, typ `ApiRoom`) ignoruje dodatkowe pola. |
| 8: dostęp z claimów | Poprawny | `DevAuthenticationHandler` ustawia `ClaimTypes.Role` i `office_id`. `User.IsInRole` działa jak w `AdminRoomsController.AllowedOffice`. Bez `X-User-Id` uwierzytelnienie się nie udaje, ale trasa nie ma `[Authorize]`, więc odpowiedź jest jak dla pracownika, czyli bez pola. |

## Kryteria akceptacji i dane testowe

- Chwile w tabeli testowej planu są poprawne dla reguły z wiki:
  - Warszawa: `[2026-11-30T05:00Z, 2026-12-07T05:00Z)`,
  - Lizbona: `[2026-11-23T06:00Z, 2026-11-30T06:00Z)`.
- Przypadek „Lizbona, poniedziałek 05:30” wykrywa błąd z kroku 4. Implementacja według obecnego planu nie przejdzie tego testu.
- **Brak w planie:** ścieżka do bazy jest w polu prywatnym `ApiFactory`. Test powinien otwierać połączenie przez `app.Services.GetRequiredService<Db>().Open()`, po `CreateClient()`, czyli po migracji i seedzie.
- `DELETE FROM bookings` jest bezpieczne, bo żadna tabela (`001_init`, `002_billing`) nie ma klucza obcego do `bookings`.
- `FakeTimeProvider.AdjustTime` jest dostępne w `Microsoft.Extensions.TimeProvider.Testing` 9.10.0. Ustawienie zegara przed `CreateClient()` sprawia, że seed liczy dane od tej samej chwili.
- Identyfikatory sal i role z planu zgadzają się z seedem (`SqliteExtensions.SeedAsync`):
  - sale z `projektor`: 1 (Wisła) i 7 (Tejo),
  - sala nieaktywna: 6 (Bzura),
  - użytkownicy: 7 (manager Warszawy), 8 (manager Lizbony), 9 (administrator, biuro 1), 1 (pracownik).
- Test `../rezerwo-e2e/tests/api-rooms.spec.ts` wysyła żądanie jako pracownik (`X-User-Id: 1`), więc przy decyzji D2 nie wymaga zmian. Tego nie uruchamiałem.

## Rekomendowane poprawki planu

1. Krok 4 w `REZ-101.md` i opis w `REZ-101-changes.md`:
   ```
   day = FinanceWeek.LocalDay(now, zone)
   (s, e) = FinanceWeek.Bounds(day, zone)
   startUtc = ConvertTimeToUtc(s, zone); endUtc = ConvertTimeToUtc(e, zone)
   if now < startUtc: (s, e) = Bounds(day.AddDays(-7), zone) i ponowne przeliczenie na UTC
   ```
2. Usunąć warunek z kroku 5 albo zastąpić go odwołaniem do kroku 4.
3. W kroku 6 dopisać kwalifikację kolumn `r.` przy `JOIN offices` i nowy parametr `time_zone` w `RoomRow`.
4. W kryteriach akceptacji i w `REZ-101-changes.md` dopisać dostęp do bazy przez `Db` z `app.Services`.
5. Uaktualnić sekcję „Ustalenia z kodu” w `REZ-101.md`: `Bounds` zwraca lokalne `DateTime` (`Kind = Unspecified`) i nie uwzględnia poniedziałku przed 06:00.

Ten wynik zgadza się z opisem w PR #39 innego uczestnika. Tutaj jest potwierdzony uruchomieniem biblioteki.
