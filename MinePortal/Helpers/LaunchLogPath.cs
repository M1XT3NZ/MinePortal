namespace MinePortal.Helpers;

public static class LaunchLogPath
{
    private const int MaxSafeNameLength = 80;

    public static string Create(string instanceName, string minecraftDirectory, DateTimeOffset? timestamp = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(minecraftDirectory);

        var logsDirectory = Path.Combine(minecraftDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);

        var safeName = SanitizeFileName(instanceName);
        var stamp = (timestamp ?? DateTimeOffset.Now).ToString("yyyyMMdd-HHmmss");
        return Path.Combine(logsDirectory, $"mineportal-launch-{stamp}-{safeName}.log");
    }

    public static string SanitizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return "instance";
        }

        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var sanitized = new string(fileName
            .Select(character => invalid.Contains(character) ? '-' : character)
            .ToArray());

        sanitized = sanitized.Trim().Trim('.', ' ', '-');
        if (string.IsNullOrWhiteSpace(sanitized) || sanitized is "." or "..")
        {
            return "instance";
        }

        if (sanitized.Length > MaxSafeNameLength)
        {
            sanitized = sanitized[..MaxSafeNameLength].Trim('.', ' ', '-');
        }

        return string.IsNullOrWhiteSpace(sanitized) ? "instance" : sanitized;
    }
}
