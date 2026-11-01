namespace MinePortal.Models.Instances;

public enum InstanceContentCategory
{
    Mods,
    ResourcePacks,
    ShaderPacks,
    Worlds
}

public sealed record InstanceContentItem(
    string DisplayName,
    string FileName,
    string FullPath,
    InstanceContentCategory Category,
    long SizeBytes,
    bool IsEnabled,
    bool IsDirectory)
{
    public bool CanToggle => Category != InstanceContentCategory.Worlds;

    public string ToggleLabel => IsEnabled ? "Disable" : "Enable";

    public string StateLabel => CanToggle
        ? IsEnabled ? "Enabled" : "Disabled"
        : IsDirectory ? "World" : "File";

    public string SizeLabel => FormatSize(SizeBytes);

    public string KindLabel => Category switch
    {
        InstanceContentCategory.Mods => IsEnabled ? "Mod" : "Disabled mod",
        InstanceContentCategory.ResourcePacks => IsEnabled ? "Resource pack" : "Disabled resource pack",
        InstanceContentCategory.ShaderPacks => IsEnabled ? "Shader pack" : "Disabled shader pack",
        InstanceContentCategory.Worlds => "World",
        _ => "File"
    };

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0)
        {
            return "—";
        }

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unitIndex = 0;
        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{size:0} {units[unitIndex]}"
            : $"{size:0.#} {units[unitIndex]}";
    }
}

public sealed record InstanceContentSnapshot(
    IReadOnlyList<InstanceContentItem> Mods,
    IReadOnlyList<InstanceContentItem> ResourcePacks,
    IReadOnlyList<InstanceContentItem> ShaderPacks,
    IReadOnlyList<InstanceContentItem> Worlds,
    long InstanceSizeBytes)
{
    public static InstanceContentSnapshot Empty { get; } = new([], [], [], [], 0);

    public int EnabledModCount => Mods.Count(mod => mod.IsEnabled);

    public int DisabledModCount => Mods.Count(mod => !mod.IsEnabled);

    public int WorldCount => Worlds.Count;

    public int ResourcePackCount => ResourcePacks.Count;

    public int ShaderPackCount => ShaderPacks.Count;

    public bool IsEmpty => Mods.Count == 0
                           && ResourcePacks.Count == 0
                           && ShaderPacks.Count == 0
                           && Worlds.Count == 0;
}

public sealed record InstanceContentSummary(
    int EnabledModCount,
    int DisabledModCount,
    int ResourcePackCount,
    int ShaderPackCount,
    int WorldCount,
    long InstanceSizeBytes)
{
    public static InstanceContentSummary Empty { get; } = new(0, 0, 0, 0, 0, 0);
}
