namespace Rezerwo.Api.Rooms;

// Office week bounds in UTC (REZ-101).
// Policy (OpenWiki, workshop, openwiki/week-policy.md#finance-week): the week starts on Monday
// at 06:00 local time (inclusive) and ends before 06:00 local time on the next Monday
// (exclusive), in the office's own time zone. On Monday before 06:00 the previous week is
// still current.
//
// Computed with TimeZoneInfo instead of Rezerwo.Finance.Weeks.FinanceWeek, because the
// library does not implement this policy: FinanceWeek.LocalDay returns the plain local
// calendar date (no 06:00 shift), and FinanceWeek.Bounds returns local wall-clock Monday
// 06:00 values with DateTimeKind.Unspecified, not UTC instants. See REZ-101 report.
public static class OfficeWeek
{
    private static readonly TimeSpan WeekStartTime = TimeSpan.FromHours(6);

    public static (DateTime StartUtc, DateTime EndExclusiveUtc) Bounds(
        DateTimeOffset now,
        TimeZoneInfo zone
    )
    {
        var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var shiftedDay = (local - WeekStartTime).Date;
        var daysSinceMonday = ((int)shiftedDay.DayOfWeek + 6) % 7;
        var startLocal = DateTime.SpecifyKind(
            shiftedDay.AddDays(-daysSinceMonday) + WeekStartTime,
            DateTimeKind.Unspecified
        );
        return (
            TimeZoneInfo.ConvertTimeToUtc(startLocal, zone),
            TimeZoneInfo.ConvertTimeToUtc(startLocal.AddDays(7), zone)
        );
    }
}
