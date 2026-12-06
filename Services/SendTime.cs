namespace MailFlows.Services;

/// <summary>Works out the best time to send from a workspace's historical email OPENS, in the workspace's
/// own timezone. Used for the "best time to send" insight. Pure + testable; needs a minimum sample before
/// it will claim a best time.</summary>
public static class SendTime
{
    private static readonly string[] Days = { "Sundays", "Mondays", "Tuesdays", "Wednesdays", "Thursdays", "Fridays", "Saturdays" };

    public static (int? hour, int? weekday, int sample) Best(IEnumerable<DateTime> openUtc, string? tzId)
    {
        var tz = ResolveTz(tzId);
        var hours = new int[24];
        var days = new int[7];
        int n = 0;
        foreach (var u in openUtc)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(u, DateTimeKind.Utc), tz);
            hours[local.Hour]++;
            days[(int)local.DayOfWeek]++;
            n++;
        }
        if (n < 10) return (null, null, n);  // not enough signal yet
        int bh = Array.IndexOf(hours, hours.Max());
        int bd = Array.IndexOf(days, days.Max());
        return (bh, bd, n);
    }

    /// <summary>One contact's best open hour (0–23) in the given timezone, or null if they've never opened.</summary>
    public static int? BestHour(IEnumerable<DateTime> openUtc, string? tzId)
    {
        var tz = ResolveTz(tzId);
        var hours = new int[24]; int n = 0;
        foreach (var u in openUtc) { var l = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(u, DateTimeKind.Utc), tz); hours[l.Hour]++; n++; }
        return n == 0 ? (int?)null : Array.IndexOf(hours, hours.Max());
    }

    /// <summary>Next UTC instant at the given local hour — today if still ahead, else tomorrow.</summary>
    public static DateTime NextHourOccurrenceUtc(int hour, string? tzId)
    {
        var tz = ResolveTz(tzId);
        hour = Math.Clamp(hour, 0, 23);
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        var target = nowLocal.Date.AddHours(hour);
        if (target <= nowLocal.AddMinutes(1)) target = target.AddDays(1);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(target, DateTimeKind.Unspecified), tz);
    }

    public static TimeZoneInfo ResolveTz(string? tzId)
    {
        if (string.IsNullOrWhiteSpace(tzId)) return TimeZoneInfo.Utc;
        try { return TimeZoneInfo.FindSystemTimeZoneById(tzId); } catch { return TimeZoneInfo.Utc; }
    }

    public static string HourLabel(int h)
    {
        var ampm = h < 12 ? "am" : "pm";
        var hr = h % 12; if (hr == 0) hr = 12;
        return $"{hr}{ampm}";
    }

    public static string DayLabel(int weekday) => weekday is >= 0 and < 7 ? Days[weekday] : "";

    /// <summary>The next date/time (UTC) matching the given local weekday + hour, for one-click scheduling.</summary>
    public static DateTime NextOccurrenceUtc(int weekday, int hour, string? tzId)
    {
        var tz = ResolveTz(tzId);
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        var date = nowLocal.Date.AddHours(hour);
        int add = ((weekday - (int)nowLocal.DayOfWeek) + 7) % 7;
        date = date.AddDays(add);
        if (date <= nowLocal) date = date.AddDays(7);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(date, DateTimeKind.Unspecified), tz);
    }
}
