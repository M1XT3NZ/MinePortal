using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpackInstallDialogViewModel : ViewModelBase
{
    private readonly IFilePickerService _filePickerService;

    public ModpackInstallDialogViewModel(
        Modpack modpack,
        IReadOnlyList<ModpackFileVersion> versions,
        LauncherSettings settings,
        IFilePickerService filePickerService)
    {
        _filePickerService = filePickerService;
        ModpackName = modpack.Name;
        InstanceName = modpack.Name;
        MinimumRamMb = settings.MinimumRamMb;
        MaximumRamMb = settings.MaximumRamMb;
        JavaExecutablePath = settings.JavaExecutablePath;

        foreach (var version in versions)
        {
            AvailableVersions.Add(version);
        }

        SelectedVersion = SelectDefaultVersion(modpack, AvailableVersions);
    }

    private static ModpackFileVersion? SelectDefaultVersion(
        Modpack modpack,
        IEnumerable<ModpackFileVersion> versions)
    {
        if (!string.IsNullOrWhiteSpace(modpack.ModrinthProjectId)
            || string.Equals(modpack.Provider, "Modrinth", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(modpack.ModrinthVersionId))
            {
                var byModrinthId = versions.FirstOrDefault(version =>
                    string.Equals(version.ModrinthVersionId, modpack.ModrinthVersionId, StringComparison.OrdinalIgnoreCase));
                if (byModrinthId is not null)
                {
                    return byModrinthId;
                }
            }

            return versions.OrderByDescending(version => version.ReleaseDate).FirstOrDefault();
        }

        return versions.FirstOrDefault(version => version.FileId == modpack.CurseForgeFileId)
               ?? versions.FirstOrDefault();
    }

    public string ModpackName { get; }

    public ObservableCollection<ModpackFileVersion> AvailableVersions { get; } = [];

    [ObservableProperty]
    private string _instanceName = string.Empty;

    [ObservableProperty]
    private ModpackFileVersion? _selectedVersion;

    [ObservableProperty]
    private string _gameDirectory = string.Empty;

    [ObservableProperty]
    private int _minimumRamMb = 2048;

    [ObservableProperty]
    private int _maximumRamMb = 6144;

    [ObservableProperty]
    private string _javaExecutablePath = string.Empty;

    [ObservableProperty]
    private string _jvmArguments = string.Empty;

    [ObservableProperty]
    private int _screenWidth = 1280;

    [ObservableProperty]
    private int _screenHeight = 720;

    public bool CanInstall => string.IsNullOrEmpty(ValidationMessage);

    public string ValidationMessage
    {
        get
        {
            if (string.IsNullOrWhiteSpace(InstanceName))
            {
                return "Enter an instance name.";
            }

            if (SelectedVersion is null)
            {
                return "Choose a modpack version.";
            }

            if (MinimumRamMb > MaximumRamMb)
            {
                return "Minimum RAM cannot be greater than maximum RAM.";
            }

            if (ScreenWidth <= 0 || ScreenHeight <= 0)
            {
                return "Window dimensions must be positive.";
            }

            return ValidateDirectory(GameDirectory);
        }
    }

    [RelayCommand]
    private async Task BrowseGameDirectoryAsync()
    {
        var selectedPath = await _filePickerService.PickFolderAsync(
            "Choose modpack game directory",
            GameDirectory);
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            GameDirectory = selectedPath;
        }
    }

    [RelayCommand]
    private async Task BrowseJavaExecutableAsync()
    {
        var selectedPath = await _filePickerService.PickExecutableAsync(
            "Choose Java executable",
            JavaExecutablePath);
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            JavaExecutablePath = selectedPath;
        }
    }

    public ModpackInstallOptions CreateOptions()
    {
        if (!CanInstall || SelectedVersion is null)
        {
            throw new InvalidOperationException(ValidationMessage);
        }

        return new ModpackInstallOptions(
            SelectedVersion.FileId,
            new MinecraftInstanceConfiguration
            {
                Name = InstanceName.Trim(),
                GameDirectory = GameDirectory.Trim(),
                MinimumRamMb = MinimumRamMb,
                MaximumRamMb = MaximumRamMb,
                JavaExecutablePath = JavaExecutablePath.Trim(),
                JvmArguments = JvmArguments.Trim(),
                ScreenWidth = ScreenWidth,
                ScreenHeight = ScreenHeight
            })
        {
            ModrinthVersionId = SelectedVersion.ModrinthVersionId
        };
    }

    private static string ValidateDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return string.Empty;
        }

        try
        {
            return Directory.EnumerateFileSystemEntries(path).Any()
                ? "Choose an empty folder, or leave this blank for a managed folder."
                : string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The selected folder cannot be inspected.";
        }
    }

    private void NotifyValidationChanged()
    {
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(CanInstall));
    }

    partial void OnInstanceNameChanged(string value) => NotifyValidationChanged();
    partial void OnSelectedVersionChanged(ModpackFileVersion? value) => NotifyValidationChanged();
    partial void OnGameDirectoryChanged(string value) => NotifyValidationChanged();
    partial void OnMinimumRamMbChanged(int value) => NotifyValidationChanged();
    partial void OnMaximumRamMbChanged(int value) => NotifyValidationChanged();
    partial void OnScreenWidthChanged(int value) => NotifyValidationChanged();
    partial void OnScreenHeightChanged(int value) => NotifyValidationChanged();
}
