namespace MinePortal.Models;

public sealed class InstanceExportDocument
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    public MinecraftInstance? Instance { get; set; }
}
