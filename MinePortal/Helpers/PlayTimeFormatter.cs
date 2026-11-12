namespace MinePortal.Helpers;

public static class PlayTimeFormatter
{
    /// <summary>Minimum session length recorded toward total play time.</summary>
    public static readonly TimeSpan MinimumRecordedSession = TimeSpan.FromSeconds(5);

    public static string Format(long totalSeconds)
    {
        if (totalSeconds <= 0)
        {
            return string.Empty;
        }

        var time = TimeSpan.FromSeconds(totalSeconds);
        if (time.TotalHours >= 100)
        {
            return $"{(int)time.TotalHours}h";
        }

        if (time.TotalHours >= 1)
        {
            return time.Minutes > 0
                ? $"{(int)time.TotalHours}h {time.Minutes}m"
                : $"{(int)time.TotalHours}h";
        }

        if (time.TotalMinutes >= 1)
        {
            return time.Seconds >= 15
                ? $"{(int)time.TotalMinutes}m {time.Seconds}s"
                : $"{(int)time.TotalMinutes}m";
        }

        return $"{Math.Max(1, time.Seconds)}s";
    }
}
