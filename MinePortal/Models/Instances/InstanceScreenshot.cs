namespace MinePortal.Models.Instances;

public sealed record InstanceScreenshot(
    string Path,
    string FileName,
    DateTimeOffset TakenAt,
    long SizeBytes)
{
    public string TakenAtLabel => TakenAt.ToLocalTime().ToString("g");

    public string SizeLabel
    {
        get
        {
            var size = (double)SizeBytes;
            string[] units = ["B", "KB", "MB", "GB"];
            var unit = 0;
            while (size >= 1024 && unit < units.Length - 1)
            {
                size /= 1024;
                unit++;
            }

            return unit == 0 ? $"{size:0} {units[unit]}" : $"{size:0.#} {units[unit]}";
        }
    }
}

public sealed record InstanceServerEntry(string Name, string Address, bool HiddenAddress = false);

public sealed record LoadedPluginInfo(
    string Id,
    string Name,
    string Version,
    string AssemblyPath,
    string Status,
    string? ErrorMessage = null,
    bool IsEnabled = true)
{
    public string EnableToggleLabel => IsEnabled ? "Disable" : "Enable";
}
