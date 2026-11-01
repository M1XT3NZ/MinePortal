namespace MinePortal.Models.Instances;

public sealed class MinecraftInstanceConfiguration
{
    public string Name { get; set; } = string.Empty;

    public string MinecraftVersion { get; set; } = string.Empty;

    public string GameDirectory { get; set; } = string.Empty;

    public int MinimumRamMb { get; set; } = 2048;

    public int MaximumRamMb { get; set; } = 6144;

    public string JavaExecutablePath { get; set; } = string.Empty;

    public string JvmArguments { get; set; } = string.Empty;

    public int ScreenWidth { get; set; } = 1280;

    public int ScreenHeight { get; set; } = 720;

    public InstanceType InstanceType { get; set; } = InstanceType.Vanilla;

    public string? ModLoaderVersion { get; set; }
}
