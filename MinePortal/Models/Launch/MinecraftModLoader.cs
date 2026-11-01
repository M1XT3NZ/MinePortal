namespace MinePortal.Models.Launch;

public enum MinecraftModLoaderType
{
    Any = 0,
    Forge = 1,
    Cauldron = 2,
    LiteLoader = 3,
    Fabric = 4,
    Quilt = 5,
    NeoForge = 6
}

public enum MinecraftModLoaderInstallMethod
{
    ForgeInstaller = 1,
    ForgeJarInstall = 2,
    ForgeInstallerV2 = 3,
    FabricInstaller = 4,
    QuiltInstaller = 5,
    NeoForgeInstaller = 6
}

public sealed record MinecraftModLoader(
    string Name,
    MinecraftModLoaderType Type,
    MinecraftModLoaderInstallMethod InstallMethod,
    string MinecraftVersion,
    string DownloadUrl,
    string FileName,
    string MavenVersionString,
    string VersionJson,
    string AdditionalFilesJson,
    string InstallProfileJson);

public sealed record MinecraftModLoaderIndex(
    string Name,
    string GameVersion,
    MinecraftModLoaderType Type,
    bool Latest,
    bool Recommended);
