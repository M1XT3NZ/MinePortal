namespace MinePortal.Models.Instances;

public sealed class InstanceExportDocument
{
    /// <summary>
    /// Current MinePortal instance archive schema. v1 archives import by migrating
    /// <see cref="FormatVersion"/> to 2 (payload shape is unchanged; v2 is the explicit current version).
    /// </summary>
    public const int CurrentFormatVersion = 2;

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    public MinecraftInstance? Instance { get; set; }

    public static bool IsSupportedFormatVersion(int version) => version is 1 or 2;

    public void MigrateToCurrent()
    {
        if (!IsSupportedFormatVersion(FormatVersion))
        {
            throw new InvalidDataException(
                $"Unsupported instance archive format version '{FormatVersion}'.");
        }

        if (FormatVersion < CurrentFormatVersion)
        {
            FormatVersion = CurrentFormatVersion;
        }
    }
}
