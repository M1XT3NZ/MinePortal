using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class InstancesViewModel(
    IInstanceService instanceService,
    IMinecraftService minecraftService,
    ISettingsService settingsService,
    ICurseForgeService curseForgeService,
    ILaunchLogService launchLogService) : PageViewModelBase("Instances"), IInitializableViewModel
{
    [ObservableProperty]
    private MinecraftInstance? _selectedInstance;

    [ObservableProperty]
    private string _statusMessage = "Manage installed Minecraft instances.";

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _editorTitle = "Create Vanilla Instance";

    [ObservableProperty]
    private string _instanceName = string.Empty;

    [ObservableProperty]
    private MinecraftVersion? _selectedMinecraftVersion;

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

    [ObservableProperty]
    private string _latestLaunchLogPath = "No launch log yet.";

    private string? _editingInstanceId;

    public ObservableCollection<MinecraftInstance> Instances { get; } = [];

    public ObservableCollection<MinecraftVersion> AvailableVersions { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        StatusMessage = "Loading instances and Minecraft versions...";
        await LoadVersionsAsync();
        await RefreshAsync();
        StatusMessage = "Manage installed Minecraft instances.";
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var settings = await settingsService.LoadAsync();
        _editingInstanceId = null;

        EditorTitle = "Create Vanilla Instance";
        InstanceName = "New Vanilla Instance";
        SelectedMinecraftVersion = AvailableVersions.FirstOrDefault(version => version.IsLatest)
                                   ?? AvailableVersions.FirstOrDefault(version => version.Type == MinecraftReleaseType.Release)
                                   ?? AvailableVersions.FirstOrDefault();
        GameDirectory = string.Empty;
        MinimumRamMb = settings.MinimumRamMb;
        MaximumRamMb = settings.MaximumRamMb;
        JavaExecutablePath = settings.JavaExecutablePath;
        JvmArguments = string.Empty;
        ScreenWidth = 1280;
        ScreenHeight = 720;
        IsEditorOpen = true;
        StatusMessage = "Configure the new Vanilla instance.";
        SaveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(HasSelectedInstance))]
    private async Task EditAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        var settings = await settingsService.LoadAsync();
        _editingInstanceId = SelectedInstance.Id;

        EditorTitle = $"Edit {SelectedInstance.Name}";
        InstanceName = SelectedInstance.Name;
        SelectedMinecraftVersion = AvailableVersions.FirstOrDefault(version => version.Id == SelectedInstance.MinecraftVersion)
                                   ?? AvailableVersions.FirstOrDefault(version => version.IsLatest)
                                   ?? AvailableVersions.FirstOrDefault();
        GameDirectory = SelectedInstance.GameDirectory;
        MinimumRamMb = SelectedInstance.MinimumRamMb > 0 ? SelectedInstance.MinimumRamMb : settings.MinimumRamMb;
        MaximumRamMb = SelectedInstance.MaximumRamMb > 0 ? SelectedInstance.MaximumRamMb : settings.MaximumRamMb;
        JavaExecutablePath = string.IsNullOrWhiteSpace(SelectedInstance.JavaExecutablePath)
            ? settings.JavaExecutablePath
            : SelectedInstance.JavaExecutablePath;
        JvmArguments = SelectedInstance.JvmArguments;
        ScreenWidth = SelectedInstance.ScreenWidth > 0 ? SelectedInstance.ScreenWidth : 1280;
        ScreenHeight = SelectedInstance.ScreenHeight > 0 ? SelectedInstance.ScreenHeight : 720;
        IsEditorOpen = true;
        StatusMessage = $"Editing {SelectedInstance.Name}.";
        SaveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(HasSelectedInstance))]
    private async Task DeleteAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        await instanceService.DeleteInstanceAsync(SelectedInstance.Id);
        StatusMessage = $"Deleted {SelectedInstance.Name}.";
        await RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(HasSelectedInstance))]
    private async Task DuplicateAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        await instanceService.DuplicateInstanceAsync(SelectedInstance.Id);
        StatusMessage = $"Duplicated {SelectedInstance.Name}.";
        await RefreshAsync();
    }

    [RelayCommand]
    private void ImportExport()
    {
        StatusMessage = "Import/export flow is ready for a file picker implementation.";
    }

    [RelayCommand(CanExecute = nameof(HasSelectedCurseForgeInstance))]
    private async Task CheckUpdatesAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = $"Checking updates for {SelectedInstance.Name}...";
            var updated = await curseForgeService.CheckForUpdatesAsync(SelectedInstance);
            StatusMessage = updated.HasUpdate
                ? $"{updated.Name} has an available CurseForge update."
                : $"{updated.Name} is up to date.";
            await RefreshAsync(updated.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update check failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedCurseForgeInstance))]
    private async Task RepairAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = $"Repairing {SelectedInstance.Name}. Progress is available on Downloads.";
            await curseForgeService.RepairInstanceAsync(SelectedInstance);
            StatusMessage = $"{SelectedInstance.Name} repair completed. Loader artifacts are checked again on next launch.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Repair failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedInstance))]
    private async Task OpenLatestLogAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            await launchLogService.OpenLatestLogAsync(SelectedInstance);
            StatusMessage = $"Opened latest launch log for {SelectedInstance.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open launch log: {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedInstance))]
    private async Task CopyLatestLogTailAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            var text = await launchLogService.ReadLastLinesAsync(SelectedInstance, 100);
            if (string.IsNullOrWhiteSpace(text))
            {
                StatusMessage = $"No launch log exists for {SelectedInstance.Name}.";
                return;
            }

            await launchLogService.CopyTextAsync(text);
            StatusMessage = "Copied last 100 launch log lines.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not copy launch log: {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedInstance))]
    private async Task CopyLikelyErrorAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            var text = await launchLogService.ReadLikelyErrorAsync(SelectedInstance, 80);
            if (string.IsNullOrWhiteSpace(text))
            {
                StatusMessage = $"No launch log exists for {SelectedInstance.Name}.";
                return;
            }

            await launchLogService.CopyTextAsync(text);
            StatusMessage = "Copied likely launch error.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not copy launch error: {exception.Message}";
        }
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditorOpen = false;
        _editingInstanceId = null;
        StatusMessage = "Edit cancelled.";
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (SelectedMinecraftVersion is null)
        {
            StatusMessage = "Select a Minecraft version first.";
            return;
        }

        IsBusy = true;
        SaveCommand.NotifyCanExecuteChanged();

        try
        {
            StatusMessage = $"Saving Minecraft {SelectedMinecraftVersion.Id} metadata...";
            await minecraftService.DownloadVersionMetadataAsync(SelectedMinecraftVersion.Id);

            var configuration = new MinecraftInstanceConfiguration
            {
                Name = InstanceName,
                MinecraftVersion = SelectedMinecraftVersion.Id,
                GameDirectory = GameDirectory,
                MinimumRamMb = MinimumRamMb,
                MaximumRamMb = MaximumRamMb,
                JavaExecutablePath = JavaExecutablePath,
                JvmArguments = JvmArguments,
                ScreenWidth = ScreenWidth,
                ScreenHeight = ScreenHeight
            };

            MinecraftInstance savedInstance;
            if (string.IsNullOrWhiteSpace(_editingInstanceId))
            {
                savedInstance = await instanceService.CreateVanillaInstanceAsync(configuration);
                StatusMessage = $"Created {savedInstance.Name}.";
            }
            else
            {
                savedInstance = await instanceService.UpdateInstanceAsync(_editingInstanceId, configuration);
                StatusMessage = $"Updated {savedInstance.Name}.";
            }

            IsEditorOpen = false;
            _editingInstanceId = null;
            await RefreshAsync(savedInstance.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not save instance: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            SaveCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task LoadVersionsAsync()
    {
        try
        {
            AvailableVersions.Clear();
            foreach (var version in (await minecraftService.GetAvailableVersionsAsync())
                     .OrderByDescending(version => version.IsLatest)
                     .ThenByDescending(version => version.Type == MinecraftReleaseType.Release)
                     .ThenByDescending(version => version.ReleaseTime))
            {
                AvailableVersions.Add(version);
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not load Minecraft versions: {exception.Message}";
        }
    }

    private async Task RefreshAsync(string? selectedInstanceId = null)
    {
        Instances.Clear();
        foreach (var instance in await instanceService.GetInstancesAsync())
        {
            Instances.Add(instance);
        }

        SelectedInstance = string.IsNullOrWhiteSpace(selectedInstanceId)
            ? Instances.FirstOrDefault()
            : Instances.FirstOrDefault(instance => instance.Id == selectedInstanceId) ?? Instances.FirstOrDefault();
    }

    private bool HasSelectedInstance()
    {
        return SelectedInstance is not null;
    }

    private bool HasSelectedCurseForgeInstance()
    {
        return SelectedInstance is { Type: InstanceType.CurseForge } && !IsBusy;
    }

    private bool CanSave()
    {
        return !IsBusy
               && !string.IsNullOrWhiteSpace(InstanceName)
               && SelectedMinecraftVersion is not null;
    }

    partial void OnSelectedInstanceChanged(MinecraftInstance? value)
    {
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
        OpenLatestLogCommand.NotifyCanExecuteChanged();
        CopyLatestLogTailCommand.NotifyCanExecuteChanged();
        CopyLikelyErrorCommand.NotifyCanExecuteChanged();
        _ = RefreshLatestLaunchLogAsync(value);
    }

    partial void OnInstanceNameChanged(string value)
    {
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedMinecraftVersionChanged(MinecraftVersion? value)
    {
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        SaveCommand.NotifyCanExecuteChanged();
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    private async Task RefreshLatestLaunchLogAsync(MinecraftInstance? instance)
    {
        if (instance is null)
        {
            LatestLaunchLogPath = "No launch log yet.";
            return;
        }

        var log = await launchLogService.GetLatestLogAsync(instance);
        LatestLaunchLogPath = log?.Path ?? "No launch log yet.";
    }
}
