using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class InstanceEditorViewModel(
    IInstanceService instanceService,
    IMinecraftService minecraftService,
    ICurseForgeService curseForgeService,
    IModLoaderPreparationService modLoaderPreparationService,
    ISettingsService settingsService,
    IFilePickerService filePickerService,
    INavigationService navigationService,
    IAppDataPaths appDataPaths) : PageViewModelBase("Instance Editor"), IInitializableViewModel
{
    private string? _editingInstanceId;
    private string? _lockedMinecraftVersionId;
    private int _currentModpackFileId;
    private LauncherSettings? _settings;
    private CancellationTokenSource? _maintenanceCancellationSource;
    private bool _isChangingEditableInstance;

    [ObservableProperty]
    private string _editorTitle = "Create Vanilla Instance";

    [ObservableProperty]
    private string _statusMessage = "Loading editor...";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isCreateMode = true;

    [ObservableProperty]
    private bool _isEditorReady = true;

    [ObservableProperty]
    private MinecraftInstance? _selectedEditableInstance;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseModpackVersion))]
    [NotifyPropertyChangedFor(nameof(CanRepairModpack))]
    private bool _isModpackInstance;

    [ObservableProperty]
    private string _instanceMetaLabel = "Vanilla · new profile";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMinecraftVersionLocked))]
    private bool _isMinecraftVersionEditable = true;

    [ObservableProperty]
    private string _minecraftVersionDisplayLabel = "Select a Minecraft version";

    [ObservableProperty]
    private string _instanceName = string.Empty;

    [ObservableProperty]
    private MinecraftVersion? _selectedMinecraftVersion;

    [ObservableProperty]
    private ModpackFileVersion? _selectedModpackVersion;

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

    public override string Title => EditorTitle;

    public ObservableCollection<MinecraftVersion> AvailableVersions { get; } = [];

    public ObservableCollection<MinecraftInstance> EditableInstances { get; } = [];

    public ObservableCollection<ModpackFileVersion> AvailableModpackVersions { get; } = [];

    public bool IsEditingExistingInstance => !IsCreateMode;

    public bool CanChooseInstance => IsEditingExistingInstance && EditableInstances.Count > 1;

    public bool CanChooseModpackVersion => IsModpackInstance && AvailableModpackVersions.Count > 0;

    public bool CanRepairModpack => IsModpackInstance && IsEditingExistingInstance && !IsBusy && IsEditorReady;

    public bool CanCancelMaintenance => _maintenanceCancellationSource is { IsCancellationRequested: false };

    public bool IsFormEnabled => !IsBusy && IsEditorReady;

    public bool IsMinecraftVersionLocked => !IsMinecraftVersionEditable;

    public string SaveButtonLabel => IsCreateMode ? "Create instance" : "Save changes";

    public void OpenForCreate()
    {
        _editingInstanceId = null;
        IsCreateMode = true;
    }

    public void OpenForEdit(string instanceId)
    {
        _editingInstanceId = instanceId;
        IsCreateMode = false;
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsBusy = true;
        IsEditorReady = true;
        StatusMessage = "Loading Minecraft versions...";

        try
        {
            _settings = await settingsService.LoadAsync();
            await LoadVersionsAsync();

            if (IsCreateMode)
            {
                EditableInstances.Clear();
                SelectedEditableInstance = null;
                OnPropertyChanged(nameof(CanChooseInstance));
                ClearModpackVersions();
                PopulateCreateForm(_settings);
                StatusMessage = "Ready to create a Vanilla instance.";
                return;
            }

            await LoadEditableInstancesAsync();
            await PopulateEditFormAsync();
        }
        catch (Exception exception)
        {
            IsEditorReady = false;
            StatusMessage = $"Could not load instance editor: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditFields))]
    private async Task BrowseGameDirectoryAsync()
    {
        try
        {
            var selectedPath = await filePickerService.PickFolderAsync("Select instance game directory", GameDirectory);
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                GameDirectory = selectedPath;
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the folder picker: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditFields))]
    private async Task BrowseJavaExecutableAsync()
    {
        try
        {
            var selectedPath = await filePickerService.PickExecutableAsync("Select Java executable", JavaExecutablePath);
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                JavaExecutablePath = selectedPath;
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the file picker: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenGameDirectory))]
    private void OpenGameDirectory()
    {
        var path = ResolveGameDirectoryPath();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            StatusMessage = "Game directory does not exist yet.";
            return;
        }

        try
        {
            OpenPath(path);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the game directory: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRepairModpack))]
    private async Task RepairAsync()
    {
        if (string.IsNullOrWhiteSpace(_editingInstanceId))
        {
            return;
        }

        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;

        try
        {
            var instance = await GetEditingInstanceAsync()
                ?? throw new InvalidOperationException("The selected instance no longer exists.");

            StatusMessage = $"Repairing {instance.Name}. Progress is available on Downloads.";
            var repaired = await curseForgeService.RepairInstanceAsync(instance, cancellationToken);
            var settings = await settingsService.LoadAsync(cancellationToken);
            await modLoaderPreparationService.PrepareModLoaderAsync(repaired, settings, cancellationToken);
            StatusMessage = $"{repaired.Name} repair completed.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Repair cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Repair failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenanceOperation();
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelMaintenance))]
    private void CancelMaintenance()
    {
        if (_maintenanceCancellationSource is not { IsCancellationRequested: false } cancellationSource)
        {
            return;
        }

        StatusMessage = "Cancelling operation...";
        cancellationSource.Cancel();
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (SelectedMinecraftVersion is null && !IsModpackInstance)
        {
            StatusMessage = "Select a Minecraft version first.";
            return;
        }

        if (IsModpackInstance && SelectedModpackVersion is null)
        {
            StatusMessage = "Select a modpack version first.";
            return;
        }

        if (MinimumRamMb > MaximumRamMb)
        {
            StatusMessage = "Minimum RAM cannot be greater than maximum RAM.";
            return;
        }

        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;

        try
        {
            MinecraftInstance? modpackInstance = null;
            if (IsModpackInstance
                && !string.IsNullOrWhiteSpace(_editingInstanceId)
                && SelectedModpackVersion is not null
                && SelectedModpackVersion.FileId != _currentModpackFileId)
            {
                StatusMessage = $"Installing modpack version {SelectedModpackVersion.DisplayName}...";
                var currentInstance = await GetEditingInstanceAsync()
                    ?? throw new InvalidOperationException("The selected instance no longer exists.");
                modpackInstance = await curseForgeService.InstallModpackFileAsync(
                    currentInstance,
                    SelectedModpackVersion.FileId,
                    cancellationToken);
                _currentModpackFileId = modpackInstance.CurseForgeFileId;
                _lockedMinecraftVersionId = modpackInstance.MinecraftVersion;
                MinecraftVersionDisplayLabel = $"Minecraft {modpackInstance.MinecraftVersion}";
                InstanceMetaLabel = FormatInstanceMeta(modpackInstance);
                SelectedMinecraftVersion = SelectInstanceVersion(modpackInstance.MinecraftVersion);
            }

            var selectedMinecraftVersionId = _lockedMinecraftVersionId
                ?? SelectedMinecraftVersion?.Id
                ?? throw new InvalidOperationException("A Minecraft version is required.");
            StatusMessage = $"Saving Minecraft {selectedMinecraftVersionId} metadata...";
            await minecraftService.DownloadVersionMetadataAsync(selectedMinecraftVersionId, cancellationToken);

            var configuration = new MinecraftInstanceConfiguration
            {
                Name = InstanceName,
                MinecraftVersion = selectedMinecraftVersionId,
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
                savedInstance = await instanceService.CreateVanillaInstanceAsync(configuration, cancellationToken);
                StatusMessage = $"Created {savedInstance.Name}.";
            }
            else
            {
                savedInstance = await instanceService.UpdateInstanceAsync(_editingInstanceId, configuration, cancellationToken);
                StatusMessage = modpackInstance is not null
                    ? $"Updated {savedInstance.Name} to modpack file {modpackInstance.CurseForgeFileId}."
                    : $"Updated {savedInstance.Name}.";
            }

            ReturnToLibrary(savedInstance.Id);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Instance save cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not save instance: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenanceOperation();
        }
    }

    [RelayCommand(CanExecute = nameof(CanLeaveEditor))]
    private void Cancel()
    {
        ReturnToLibrary(_editingInstanceId);
    }

    private async Task LoadVersionsAsync()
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

    private void PopulateCreateForm(LauncherSettings settings)
    {
        _lockedMinecraftVersionId = null;
        _currentModpackFileId = 0;
        IsModpackInstance = false;
        EditorTitle = "Create Vanilla Instance";
        InstanceMetaLabel = "Vanilla · new profile";
        IsMinecraftVersionEditable = true;
        InstanceName = "New Vanilla Instance";
        SelectedMinecraftVersion = SelectDefaultVersion();
        MinecraftVersionDisplayLabel = SelectedMinecraftVersion is null
            ? "No Minecraft version selected"
            : $"Minecraft {SelectedMinecraftVersion.Id}";
        SelectedModpackVersion = null;
        GameDirectory = string.Empty;
        MinimumRamMb = settings.MinimumRamMb;
        MaximumRamMb = settings.MaximumRamMb;
        JavaExecutablePath = settings.JavaExecutablePath;
        JvmArguments = string.Empty;
        ScreenWidth = 1280;
        ScreenHeight = 720;
    }

    private async Task PopulateEditFormAsync()
    {
        if (string.IsNullOrWhiteSpace(_editingInstanceId))
        {
            IsEditorReady = false;
            StatusMessage = "No instance was selected for editing.";
            return;
        }

        if (_settings is null)
        {
            IsEditorReady = false;
            StatusMessage = "Editor settings were not loaded.";
            return;
        }

        var instance = EditableInstances.FirstOrDefault(candidate => candidate.Id == _editingInstanceId)
                       ?? await GetEditingInstanceAsync();
        if (instance is null)
        {
            IsEditorReady = false;
            StatusMessage = "The selected instance no longer exists.";
            return;
        }

        SetSelectedEditableInstance(instance);
        await PopulateEditFormAsync(instance);
    }

    private async Task PopulateEditFormAsync(MinecraftInstance instance)
    {
        if (_settings is null)
        {
            IsEditorReady = false;
            StatusMessage = "Editor settings were not loaded.";
            return;
        }

        _editingInstanceId = instance.Id;
        var isModpack = instance.Type == InstanceType.CurseForge;
        _lockedMinecraftVersionId = isModpack ? instance.MinecraftVersion : null;
        _currentModpackFileId = instance.CurseForgeFileId;
        IsModpackInstance = isModpack;
        EditorTitle = instance.Name;
        InstanceMetaLabel = FormatInstanceMeta(instance);
        IsMinecraftVersionEditable = !isModpack;
        InstanceName = instance.Name;
        SelectedMinecraftVersion = SelectInstanceVersion(instance.MinecraftVersion);
        MinecraftVersionDisplayLabel = $"Minecraft {instance.MinecraftVersion}";
        GameDirectory = instance.GameDirectory;
        MinimumRamMb = instance.MinimumRamMb > 0 ? instance.MinimumRamMb : _settings.MinimumRamMb;
        MaximumRamMb = instance.MaximumRamMb > 0 ? instance.MaximumRamMb : _settings.MaximumRamMb;
        JavaExecutablePath = string.IsNullOrWhiteSpace(instance.JavaExecutablePath)
            ? _settings.JavaExecutablePath
            : instance.JavaExecutablePath;
        JvmArguments = instance.JvmArguments;
        ScreenWidth = instance.ScreenWidth > 0 ? instance.ScreenWidth : 1280;
        ScreenHeight = instance.ScreenHeight > 0 ? instance.ScreenHeight : 720;

        if (isModpack)
        {
            StatusMessage = "Loading modpack versions...";
            await LoadModpackVersionsAsync(instance);
            StatusMessage = CanChooseModpackVersion
                ? "Choose a modpack file to upgrade or downgrade, then save."
                : $"Editing {instance.Name}.";
        }
        else
        {
            ClearModpackVersions();
            StatusMessage = $"Editing {instance.Name}.";
        }
    }

    private async Task LoadEditableInstancesAsync()
    {
        EditableInstances.Clear();
        foreach (var instance in await instanceService.GetInstancesAsync())
        {
            EditableInstances.Add(instance);
        }

        OnPropertyChanged(nameof(CanChooseInstance));
    }

    private async Task LoadModpackVersionsAsync(MinecraftInstance instance)
    {
        AvailableModpackVersions.Clear();
        SelectedModpackVersion = null;
        OnPropertyChanged(nameof(CanChooseModpackVersion));

        if (instance.CurseForgeProjectId <= 0)
        {
            StatusMessage = "This modpack is missing CurseForge project metadata, so version switching is unavailable.";
            return;
        }

        var files = await curseForgeService.GetModpackFilesAsync(instance.CurseForgeProjectId);
        foreach (var file in files)
        {
            AvailableModpackVersions.Add(file);
        }

        SelectedModpackVersion = AvailableModpackVersions
                                     .FirstOrDefault(file => file.FileId == instance.CurseForgeFileId)
                                 ?? AvailableModpackVersions.FirstOrDefault();
        OnPropertyChanged(nameof(CanChooseModpackVersion));

        if (AvailableModpackVersions.Count == 0)
        {
            StatusMessage = "No CurseForge file versions were returned for this modpack.";
        }
    }

    private void ClearModpackVersions()
    {
        AvailableModpackVersions.Clear();
        SelectedModpackVersion = null;
        OnPropertyChanged(nameof(CanChooseModpackVersion));
    }

    private async Task<MinecraftInstance?> GetEditingInstanceAsync()
    {
        if (string.IsNullOrWhiteSpace(_editingInstanceId))
        {
            return null;
        }

        return (await instanceService.GetInstancesAsync())
            .FirstOrDefault(candidate => candidate.Id == _editingInstanceId);
    }

    private MinecraftVersion? SelectDefaultVersion()
    {
        return AvailableVersions.FirstOrDefault(version => version.IsLatest)
               ?? AvailableVersions.FirstOrDefault(version => version.Type == MinecraftReleaseType.Release)
               ?? AvailableVersions.FirstOrDefault();
    }

    private MinecraftVersion? SelectInstanceVersion(string versionId)
    {
        var version = AvailableVersions.FirstOrDefault(candidate => candidate.Id == versionId);
        if (version is not null)
        {
            return version;
        }

        version = new MinecraftVersion(versionId, MinecraftReleaseType.Release, DateTimeOffset.MinValue, false, false);
        AvailableVersions.Insert(0, version);
        return version;
    }

    private string ResolveGameDirectoryPath()
    {
        if (!string.IsNullOrWhiteSpace(GameDirectory))
        {
            return GameDirectory;
        }

        if (string.IsNullOrWhiteSpace(_editingInstanceId))
        {
            return string.Empty;
        }

        return Path.Combine(appDataPaths.InstancesDirectory, _editingInstanceId);
    }

    private CancellationToken BeginMaintenanceOperation()
    {
        _maintenanceCancellationSource?.Dispose();
        _maintenanceCancellationSource = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        return _maintenanceCancellationSource.Token;
    }

    private void EndMaintenanceOperation()
    {
        _maintenanceCancellationSource?.Dispose();
        _maintenanceCancellationSource = null;
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    private bool CanEditFields() => !IsBusy && IsEditorReady;

    private bool CanOpenGameDirectory() => !IsBusy && IsEditorReady && IsEditingExistingInstance;

    private bool CanSave()
    {
        if (!CanEditFields()
            || string.IsNullOrWhiteSpace(InstanceName)
            || MinimumRamMb > MaximumRamMb)
        {
            return false;
        }

        if (IsModpackInstance)
        {
            return SelectedModpackVersion is not null;
        }

        return SelectedMinecraftVersion is not null;
    }

    private bool CanLeaveEditor() => !IsBusy;

    private void ReturnToLibrary(string? selectedInstanceId)
    {
        navigationService.NavigateTo<InstancesViewModel>(viewModel =>
        {
            viewModel.PendingSelectedInstanceId = selectedInstanceId;
        });
    }

    partial void OnEditorTitleChanged(string value) => OnPropertyChanged(nameof(Title));

    partial void OnIsCreateModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEditingExistingInstance));
        OnPropertyChanged(nameof(CanChooseInstance));
        OnPropertyChanged(nameof(CanChooseModpackVersion));
        OnPropertyChanged(nameof(CanRepairModpack));
        OnPropertyChanged(nameof(SaveButtonLabel));
        OpenGameDirectoryCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedEditableInstanceChanged(MinecraftInstance? value)
    {
        if (_isChangingEditableInstance || IsCreateMode || value is null)
        {
            return;
        }

        _ = SwitchEditableInstanceAsync(value);
    }

    partial void OnIsEditorReadyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsFormEnabled));
        OnPropertyChanged(nameof(CanRepairModpack));
        SaveCommand.NotifyCanExecuteChanged();
        BrowseGameDirectoryCommand.NotifyCanExecuteChanged();
        BrowseJavaExecutableCommand.NotifyCanExecuteChanged();
        OpenGameDirectoryCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsFormEnabled));
        OnPropertyChanged(nameof(CanRepairModpack));
        SaveCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        BrowseGameDirectoryCommand.NotifyCanExecuteChanged();
        BrowseJavaExecutableCommand.NotifyCanExecuteChanged();
        OpenGameDirectoryCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    partial void OnInstanceNameChanged(string value) => SaveCommand.NotifyCanExecuteChanged();

    partial void OnSelectedMinecraftVersionChanged(MinecraftVersion? value)
    {
        if (IsMinecraftVersionEditable)
        {
            MinecraftVersionDisplayLabel = value is null
                ? "No Minecraft version selected"
                : $"Minecraft {value.Id}";
        }

        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedModpackVersionChanged(ModpackFileVersion? value) => SaveCommand.NotifyCanExecuteChanged();

    partial void OnMinimumRamMbChanged(int value) => SaveCommand.NotifyCanExecuteChanged();

    partial void OnMaximumRamMbChanged(int value) => SaveCommand.NotifyCanExecuteChanged();

    private static string FormatInstanceMeta(MinecraftInstance instance)
    {
        var kind = instance.Type == InstanceType.CurseForge ? "CurseForge modpack" : $"{instance.Type} instance";
        var loader = string.IsNullOrWhiteSpace(instance.ModLoaderVersion)
            ? (instance.Type == InstanceType.CurseForge ? "Modpack profile" : "Vanilla profile")
            : instance.ModLoaderVersion;
        return $"{kind} · {loader} · Minecraft {instance.MinecraftVersion}";
    }

    private async Task SwitchEditableInstanceAsync(MinecraftInstance instance)
    {
        if (IsBusy)
        {
            SetSelectedEditableInstance(EditableInstances.FirstOrDefault(candidate => candidate.Id == _editingInstanceId));
            return;
        }

        IsBusy = true;
        IsEditorReady = true;
        StatusMessage = $"Switching to {instance.Name}...";

        try
        {
            await PopulateEditFormAsync(instance);
        }
        catch (Exception exception)
        {
            IsEditorReady = false;
            StatusMessage = $"Could not switch instance: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetSelectedEditableInstance(MinecraftInstance? instance)
    {
        _isChangingEditableInstance = true;
        try
        {
            SelectedEditableInstance = instance;
        }
        finally
        {
            _isChangingEditableInstance = false;
        }
    }

    private static void OpenPath(string path)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo("explorer", $"\"{path}\"") { UseShellExecute = true });
            return;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", path);
            return;
        }

        Process.Start("xdg-open", path);
    }
}
