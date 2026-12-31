using System.Globalization;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Daily guide download schedule (TVTV.ca and Gracenote). The time is entered as HH:mm in the browser's local
/// timezone; the IANA timezone id is persisted alongside so the server (often UTC in Docker)
/// runs at the user's chosen wall-clock time and follows daylight-saving changes.
/// </summary>
public static class TvtvSchedule
{
    private static readonly Regex TimePattern = new(
        @"^([01]\d|2[0-3]):([0-5]\d)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool TryParseTime(string? value, out TimeSpan time)
    {
        time = default;
        var text = (value ?? "").Trim();
        var match = TimePattern.Match(text);
        if (!match.Success) return false;
        time = new TimeSpan(
            int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 0);
        return true;
    }

    public static string NormalizeTime(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return "";
        if (!TryParseTime(text, out var time))
            throw new HttpError(400, "Heure de mise à jour automatique invalide (format HH:mm).");
        return ((int)time.TotalHours).ToString("00", CultureInfo.InvariantCulture) + ":" +
               time.Minutes.ToString("00", CultureInfo.InvariantCulture);
    }

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        var value = (timeZoneId ?? "").Trim();
        if (value.Length > 0)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(value); }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
            {
                // Unknown/removed zone id: fall back to the server's local timezone.
            }
        }
        return TimeZoneInfo.Local;
    }

    /// <summary>
    /// True when today's scheduled instant has passed and neither the guide nor a previous
    /// scheduled attempt has happened since then. Manual refreshes count as an update too.
    /// </summary>
    public static bool IsDue(
        DateTimeOffset nowUtc,
        string? autoUpdateTime,
        string? timeZoneId,
        DateTimeOffset? updatedUtc,
        DateTimeOffset? lastAttemptUtc)
    {
        if (!TryParseTime(autoUpdateTime, out var time)) return false;
        var zone = ResolveTimeZone(timeZoneId);
        var now = nowUtc.ToUniversalTime();
        var nowLocal = TimeZoneInfo.ConvertTime(now, zone);
        var localDate = nowLocal.Date;
        var scheduledLocal = DateTime.SpecifyKind(localDate + time, DateTimeKind.Unspecified);
        DateTime scheduledUtc;
        try
        {
            scheduledUtc = TimeZoneInfo.ConvertTimeToUtc(scheduledLocal, zone);
        }
        catch (ArgumentException)
        {
            // Nonexistent wall-clock time during the spring-forward gap: run one hour later.
            scheduledUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(localDate + time + TimeSpan.FromHours(1), DateTimeKind.Unspecified), zone);
        }
        var occurrence = new DateTimeOffset(DateTime.SpecifyKind(scheduledUtc, DateTimeKind.Utc));
        if (now < occurrence) return false;
        if (updatedUtc.HasValue && updatedUtc.Value.ToUniversalTime() >= occurrence) return false;
        if (lastAttemptUtc.HasValue && lastAttemptUtc.Value.ToUniversalTime() >= occurrence) return false;
        return true;
    }

    /// <summary>Next daily wall-clock occurrence (including DST transitions), in UTC.</summary>
    public static DateTimeOffset? NextOccurrence(DateTimeOffset nowUtc, string? timeText, string? zoneId,
        DateTimeOffset? lastAttemptUtc = null, DateTimeOffset? lastSuccessUtc = null)
    {
        if (!TryParseTime(timeText, out var time)) return null;
        var zone = ResolveTimeZone(zoneId);
        var now = nowUtc.ToUniversalTime();
        var day = TimeZoneInfo.ConvertTime(now, zone).Date;
        for (var i = 0; i < 4; i++)
        {
            var local = DateTime.SpecifyKind(day.AddDays(i) + time, DateTimeKind.Unspecified);
            if (zone.IsInvalidTime(local)) local = local.AddHours(1);
            var utc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
            if (utc > now && (!lastAttemptUtc.HasValue || lastAttemptUtc.Value < utc) &&
                (!lastSuccessUtc.HasValue || lastSuccessUtc.Value < utc)) return utc;
        }
        return null;
    }
}
