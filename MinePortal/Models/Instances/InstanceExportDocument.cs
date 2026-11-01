namespace MinePortal.Models.Instances;

/// <summary>
/// Root document for <c>.mineportal.zip</c> instance archives.
/// </summary>
public sealed class InstanceExportDocument
{
    /// <summary>
    /// Archive schema version written by <see cref="CurrentFormatVersion"/>.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>v1 — legacy exports; import migrates to v2 without changing payload fields.</description></item>
    /// <item><description>v2 — current schema; <see cref="Instance"/> is a full <see cref="MinecraftInstance"/> snapshot.</description></item>
    /// </list>
    /// The zip also contains a <c>minecraft/</c> tree mirroring the instance game directory.
    /// MinePortal-specific Prism/MultiMC keys are stored separately in exported <c>instance.cfg</c> (see import/export service).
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
