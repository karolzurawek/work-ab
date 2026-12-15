using System.Net;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Tests;

// REZ-101: bookings_in_week in GET /rooms.
// Week policy (OpenWiki, workshop, openwiki/week-policy.md#finance-week): an office week runs
// from Monday 06:00 local time (inclusive) to the next Monday 06:00 local time (exclusive),
// in the office's own time zone; bookings are counted by their start.
// Clock 2026-11-30T05:30:00Z:
//   Warsaw (UTC+1) Monday 06:30 -> [2026-11-30T05:00Z, 2026-12-07T05:00Z)
//   Lisbon (UTC+0) Monday 05:30 -> previous week [2026-11-23T06:00Z, 2026-11-30T06:00Z)
[TestFixture]
public sealed class WeeklyRoomCountTests
{
    private const string Field = "bookings_in_week";

    private ApiFactory app = null!;
    private HttpClient client = null!;

    [SetUp]
    public async Task SetUp()
    {
        app = new ApiFactory();
        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-11-30T05:30:00Z"));
        client = app.CreateClient();

        var db = app.Services.GetRequiredService<Db>();
        await using var c = db.Open();
        await c.ExecuteAsync("DELETE FROM bookings");
        // room, start (UTC), end (UTC), status
        var bookings = new (int Room, string Start, string End, string Status)[]
        {
            (1, "2026-11-30T05:00:00Z", "2026-11-30T06:00:00Z", "confirmed"), // WAW week start, counted
            (1, "2026-12-02T10:00:00Z", "2026-12-02T11:00:00Z", "confirmed"), // WAW mid-week, counted
            (1, "2026-12-07T05:00:00Z", "2026-12-07T06:00:00Z", "confirmed"), // WAW week end, excluded
            (1, "2026-11-30T04:30:00Z", "2026-11-30T05:30:00Z", "confirmed"), // starts before week, excluded
            (1, "2026-12-01T09:00:00Z", "2026-12-01T10:00:00Z", "cancelled"), // cancelled, excluded
            (7, "2026-11-23T06:00:00Z", "2026-11-23T07:00:00Z", "confirmed"), // LIS week start, counted
            (7, "2026-11-30T05:00:00Z", "2026-11-30T06:00:00Z", "confirmed"), // LIS Mon 05:00 local, counted
            (7, "2026-11-30T06:00:00Z", "2026-11-30T07:00:00Z", "confirmed"), // LIS week end, excluded
            (7, "2026-11-23T05:59:59Z", "2026-11-23T06:59:59Z", "confirmed"), // before LIS week, excluded
            (6, "2026-12-01T09:00:00Z", "2026-12-01T10:00:00Z", "confirmed"), // inactive room
        };
        foreach (var b in bookings)
        {
            var start = DateTimeOffset.Parse(b.Start).UtcDateTime;
            var end = DateTimeOffset.Parse(b.End).UtcDateTime;
            await c.ExecuteAsync(
                "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                    + "starts_at_utc,ends_at_utc,status,cost_minor,cancellation_fee_minor,"
                    + "created_at_utc,cancelled_at_utc) VALUES(@room,1,1,'REZ-101',1,@start,@end,"
                    + "@status,1000,0,@created,@cancelled)",
                new
                {
                    room = b.Room,
                    start,
                    end,
                    status = b.Status,
                    created = start.AddDays(-2),
                    cancelled = b.Status == "cancelled" ? start.AddHours(-1) : (DateTime?)null,
                }
            );
        }
    }

    [TearDown]
    public void TearDown()
    {
        client.Dispose();
        app.Dispose();
    }

    [Test]
    public async Task Admin_gets_counts_for_all_active_rooms_with_per_office_week()
    {
        var rooms = await GetRooms("/rooms", "9");

        Assert.That(
            Counts(rooms),
            Is.EquivalentTo(
                new Dictionary<int, int?>
                {
                    [1] = 2, [2] = 0, [3] = 0, [4] = 0, [5] = 0,
                    [7] = 2, [8] = 0, [9] = 0,
                }
            )
        );
    }

    [Test]
    public async Task Office_filter_keeps_counts_for_warsaw_manager()
    {
        var rooms = await GetRooms("/rooms?officeId=1", "7");

        Assert.That(
            Counts(rooms),
            Is.EquivalentTo(
                new Dictionary<int, int?> { [1] = 2, [2] = 0, [3] = 0, [4] = 0, [5] = 0 }
            )
        );
    }

    [Test]
    public async Task Equipment_filter_is_case_insensitive()
    {
        var rooms = await GetRooms("/rooms?equipment=PROJEKTOR", "9");

        Assert.That(Counts(rooms), Is.EquivalentTo(new Dictionary<int, int?> { [1] = 2, [7] = 2 }));
    }

    [Test]
    public async Task Office_and_equipment_filters_combine()
    {
        var rooms = await GetRooms("/rooms?officeId=2&equipment=Projektor", "9");

        Assert.That(Counts(rooms), Is.EquivalentTo(new Dictionary<int, int?> { [7] = 2 }));
    }

    [Test]
    public async Task Warsaw_manager_sees_field_only_for_warsaw_rooms()
    {
        var rooms = await GetRooms("/rooms", "7");

        Assert.That(
            Counts(rooms),
            Is.EquivalentTo(
                new Dictionary<int, int?>
                {
                    [1] = 2, [2] = 0, [3] = 0, [4] = 0, [5] = 0,
                    [7] = null, [8] = null, [9] = null,
                }
            )
        );
    }

    [Test]
    public async Task Lisbon_manager_sees_field_only_for_lisbon_rooms()
    {
        var rooms = await GetRooms("/rooms", "8");

        Assert.That(
            Counts(rooms),
            Is.EquivalentTo(
                new Dictionary<int, int?>
                {
                    [1] = null, [2] = null, [3] = null, [4] = null, [5] = null,
                    [7] = 2, [8] = 0, [9] = 0,
                }
            )
        );
    }

    [Test]
    public async Task Employee_does_not_get_the_field()
    {
        var rooms = await GetRooms("/rooms", "1");

        Assert.That(
            Counts(rooms),
            Is.EquivalentTo(
                new Dictionary<int, int?>
                {
                    [1] = null, [2] = null, [3] = null, [4] = null, [5] = null,
                    [7] = null, [8] = null, [9] = null,
                }
            )
        );
    }

    [Test]
    public async Task Other_routes_do_not_return_the_field()
    {
        foreach (var path in new[] { "/rooms/1/availability?date=2026-12-02", "/rooms/7/availability?date=2026-11-23", "/offices" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("X-User-Id", "9");
            using var response = await client.SendAsync(request);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
            var body = await response.Content.ReadAsStringAsync();
            Assert.That(body, Does.Not.Contain(Field), path);
        }
    }

    [TestCase("Europe/Warsaw", "2026-11-30T05:30:00Z", "2026-11-30T05:00:00Z", "2026-12-07T05:00:00Z")]
    [TestCase("Europe/Lisbon", "2026-11-30T05:30:00Z", "2026-11-23T06:00:00Z", "2026-11-30T06:00:00Z")]
    [TestCase("Europe/Warsaw", "2026-11-30T04:59:59Z", "2026-11-23T05:00:00Z", "2026-11-30T05:00:00Z")]
    [TestCase("Europe/Lisbon", "2026-11-30T06:00:00Z", "2026-11-30T06:00:00Z", "2026-12-07T06:00:00Z")]
    // DST starts on 2026-03-29: the week is one hour shorter in UTC.
    [TestCase("Europe/Warsaw", "2026-03-29T12:00:00Z", "2026-03-23T05:00:00Z", "2026-03-30T04:00:00Z")]
    [TestCase("Europe/Lisbon", "2026-03-29T12:00:00Z", "2026-03-23T06:00:00Z", "2026-03-30T05:00:00Z")]
    public void Office_week_starts_on_monday_0600_local_time(
        string zoneId,
        string now,
        string expectedStart,
        string expectedEnd
    )
    {
        var (start, end) = Rezerwo.Api.Rooms.OfficeWeek.Bounds(
            DateTimeOffset.Parse(now),
            TimeZoneInfo.FindSystemTimeZoneById(zoneId)
        );

        Assert.That(start.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(end.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(start, Is.EqualTo(DateTimeOffset.Parse(expectedStart).UtcDateTime));
        Assert.That(end, Is.EqualTo(DateTimeOffset.Parse(expectedEnd).UtcDateTime));
    }

    private async Task<JsonElement[]> GetRooms(string path, string userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-User-Id", userId);
        using var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return JsonSerializer.Deserialize<JsonElement[]>(await response.Content.ReadAsStringAsync())!;
    }

    // Room id -> bookings_in_week, or null when the property is absent from JSON.
    private static Dictionary<int, int?> Counts(IEnumerable<JsonElement> rooms) =>
        rooms.ToDictionary(
            r => r.GetProperty("id").GetInt32(),
            r => r.TryGetProperty(Field, out var v) ? v.GetInt32() : (int?)null
        );
}
