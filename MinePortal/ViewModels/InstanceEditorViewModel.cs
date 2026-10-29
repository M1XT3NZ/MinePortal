using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public enum InstanceEditorSection
{
    Overview,
    Content,
    Java,
    Version
}

public sealed record MemoryPreset(int MaxMb, string Label);

public sealed record JavaChoice(string Path, string Label, string Detail);

public sealed partial class InstanceEditorViewModel(
    IInstanceService instanceService,
    IMinecraftService minecraftService,
    ICurseForgeService curseForgeService,
    IModLoaderPreparationService modLoaderPreparationService,
    ISettingsService settingsService,
    IFilePickerService filePickerService,
    IJavaService javaService,
    IJavaCompatibilityService javaCompatibilityService,
    IJavaRuntimeInstaller javaRuntimeInstaller,
    IInstanceContentService instanceContentService,
    IConfirmationDialogService confirmationDialogService,
    INavigationService navigationService,
    IAppDataPaths appDataPaths) : PageViewModelBase("Instance Editor"), IInitializableViewModel
{
    private string? _editingInstanceId;
    private string? _lockedMinecraftVersionId;
    private int _currentModpackFileId;
    private LauncherSettings? _settings;
    private CancellationTokenSource? _maintenanceCancellationSource;
    private bool _isChangingEditableInstance;
    private bool _isPopulatingForm;
    private bool _isSyncingJavaChoice;
    private bool _javaChoicesLoaded;
    private int _contentLoadVersion;
    private MinecraftInstanceConfiguration? _originalConfiguration;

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
    private InstanceEditorSection _selectedSection = InstanceEditorSection.Overview;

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

    [ObservableProperty]
    private JavaChoice? _selectedJavaChoice;

    [ObservableProperty]
    private string _javaCompatibilityMessage = string.Empty;

    [ObservableProperty]
    private bool _hasJavaCompatibilityWarning;

    [ObservableProperty]
    private int _systemMemoryMb = 8192;

    [ObservableProperty]
    private int _recommendedMaxRamMb = 4096;

    [ObservableProperty]
    private string _nameValidationMessage = string.Empty;

    [ObservableProperty]
    private string _memoryValidationMessage = string.Empty;

    [ObservableProperty]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private string _lastPlayedLabel = "Never launched";

    [ObservableProperty]
    private string _instanceTypeLabel = "Vanilla";

    [ObservableProperty]
    private InstanceContentCategory _selectedContentCategory = InstanceContentCategory.Mods;

    [ObservableProperty]
    private bool _isContentBusy;

    [ObservableProperty]
    private string _contentStatusMessage = "Open Content to scan installed mods and worlds.";

    [ObservableProperty]
    private int _enabledModCount;

    [ObservableProperty]
    private int _disabledModCount;

    [ObservableProperty]
    private int _worldCount;

    [ObservableProperty]
    private int _resourcePackCount;

    [ObservableProperty]
    private int _shaderPackCount;

    [ObservableProperty]
    private long _instanceSizeBytes;

    public override string Title => EditorTitle;

    public ObservableCollection<MinecraftVersion> AvailableVersions { get; } = [];

    public ObservableCollection<MinecraftInstance> EditableInstances { get; } = [];

    public ObservableCollection<ModpackFileVersion> AvailableModpackVersions { get; } = [];

    public ObservableCollection<MemoryPreset> MemoryPresets { get; } = [];

    public ObservableCollection<JavaChoice> JavaChoices { get; } = [];

    public ObservableCollection<InstanceContentItem> Mods { get; } = [];

    public ObservableCollection<InstanceContentItem> ResourcePacks { get; } = [];

    public ObservableCollection<InstanceContentItem> ShaderPacks { get; } = [];

    public ObservableCollection<InstanceContentItem> Worlds { get; } = [];

    public ObservableCollection<ContentMod> ModSearchResults { get; } = [];

    public ObservableCollection<ContentModFile> ModFiles { get; } = [];

    [ObservableProperty]
    private bool _isModBrowserVisible;

    [ObservableProperty]
    private string _modSearchQuery = string.Empty;

    [ObservableProperty]
    private ContentMod? _selectedContentMod;

    [ObservableProperty]
    private ContentModFile? _selectedModFile;

    public bool HasModFiles => ModFiles.Count > 0;

    public bool IsEditingExistingInstance => !IsCreateMode;

    public bool CanChooseInstance => IsEditingExistingInstance && EditableInstances.Count > 1;

    public bool CanChooseModpackVersion => IsModpackInstance && AvailableModpackVersions.Count > 0;

    public bool CanRepairModpack => IsModpackInstance && IsEditingExistingInstance && !IsBusy && IsEditorReady;

    public bool CanCancelMaintenance => _maintenanceCancellationSource is { IsCancellationRequested: false };

    public bool IsFormEnabled => !IsBusy && IsEditorReady;

    public bool IsMinecraftVersionLocked => !IsMinecraftVersionEditable;

    public string SaveButtonLabel => IsCreateMode ? "Create instance" : "Save changes";

    public string SaveStateLabel => IsCreateMode
        ? "New instance"
        : HasUnsavedChanges ? "Unsaved changes" : "All changes saved";

    public bool HasNameError => !string.IsNullOrWhiteSpace(NameValidationMessage);

    public bool HasMemoryError => !string.IsNullOrWhiteSpace(MemoryValidationMessage);

    public string InstanceAvatarLabel => string.IsNullOrWhiteSpace(InstanceName)
        ? "MC"
        : InstanceName.Trim()[..Math.Min(2, InstanceName.Trim().Length)].ToUpperInvariant();

    public string InstanceLocationLabel => string.IsNullOrWhiteSpace(GameDirectory)
        ? "Default instance folder"
        : GameDirectory;

    public string MemorySummaryLabel => $"{MaximumRamMb / 1024.0:0.#} GB maximum · {MinimumRamMb} MB minimum";

    public string MemoryHintLabel =>
        $"Detected {SystemMemoryMb / 1024.0:0.#} GB of system memory. {RecommendedMaxRamMb / 1024.0:0.#} GB is a good starting point for large modpacks.";

    public string ModSummaryLabel => $"{EnabledModCount} enabled";

    public string ModDetailLabel => DisabledModCount > 0
        ? $"{DisabledModCount} disabled"
        : "No disabled mods";

    public string WorldSummaryLabel => WorldCount == 1 ? "1 world" : $"{WorldCount} worlds";

    public string ResourcePackSummaryLabel => ResourcePackCount == 1 ? "1 pack" : $"{ResourcePackCount} packs";

    public string ShaderPackSummaryLabel => ShaderPackCount == 1 ? "1 pack" : $"{ShaderPackCount} packs";

    public string InstanceSizeLabel => InstanceSizeBytes > 0
        ? InstanceContentItem.FormatSize(InstanceSizeBytes)
        : "—";

    public bool IsOverviewSection => SelectedSection == InstanceEditorSection.Overview;

    public bool IsContentSection => SelectedSection == InstanceEditorSection.Content;

    public bool IsJavaSection => SelectedSection == InstanceEditorSection.Java;

    public bool IsVersionSection => SelectedSection == InstanceEditorSection.Version;

    public bool IsModsCategory => SelectedContentCategory == InstanceContentCategory.Mods;

    public bool IsResourcePacksCategory => SelectedContentCategory == InstanceContentCategory.ResourcePacks;

    public bool IsShaderPacksCategory => SelectedContentCategory == InstanceContentCategory.ShaderPacks;

    public bool IsWorldsCategory => SelectedContentCategory == InstanceContentCategory.Worlds;

    public bool IsContentAvailable => IsEditingExistingInstance;

    public bool IsContentCategoryEmpty => SelectedContentCategory switch
    {
        InstanceContentCategory.Mods => Mods.Count == 0,
        InstanceContentCategory.ResourcePacks => ResourcePacks.Count == 0,
        InstanceContentCategory.ShaderPacks => ShaderPacks.Count == 0,
        InstanceContentCategory.Worlds => Worlds.Count == 0,
        _ => true
    };

    public string ContentCategoryTitle => SelectedContentCategory switch
    {
        InstanceContentCategory.Mods => "Mods",
        InstanceContentCategory.ResourcePacks => "Resource packs",
        InstanceContentCategory.ShaderPacks => "Shader packs",
        InstanceContentCategory.Worlds => "Worlds",
        _ => "Content"
    };

    public string ContentEmptyMessage => SelectedContentCategory switch
    {
        InstanceContentCategory.Mods => "No mods found. Drop .jar files into the mods folder or install a modpack.",
        InstanceContentCategory.ResourcePacks => "No resource packs found. Drop .zip files into the resourcepacks folder.",
        InstanceContentCategory.ShaderPacks => "No shader packs found. Drop .zip files into the shaderpacks folder.",
        InstanceContentCategory.Worlds => "No worlds found. Worlds appear here after you create or import one.",
        _ => "Nothing here yet."
    };

    public bool HasInstanceActions => IsEditingExistingInstance && IsEditorReady && !IsBusy;

    public bool CanChooseSection => IsEditorReady && !IsBusy;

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
        SelectedSection = InstanceEditorSection.Overview;
        StatusMessage = "Loading editor...";
        SystemMemoryMb = DetectSystemMemoryMb();
        RecommendedMaxRamMb = CalculateRecommendedMaxRam(SystemMemoryMb);
        BuildMemoryPresets();

        try
        {
            _settings = await settingsService.LoadAsync();
            await LoadVersionsAsync();

            if (IsCreateMode)
            {
                EditableInstances.Clear();
                SetSelectedEditableInstance(null);
                OnPropertyChanged(nameof(CanChooseInstance));
                ClearModpackVersions();
                ClearContentState();
                PopulateCreateForm(_settings);
                StatusMessage = "Ready to create a Vanilla instance.";
                return;
            }

            await LoadEditableInstancesAsync();
            await PopulateEditFormAsync();
            await LoadSnapshotAsync(includeSizes: true);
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

    [RelayCommand(CanExecute = nameof(CanChooseSection))]
    private async Task SelectSectionAsync(string? sectionName)
    {
        if (!Enum.TryParse<InstanceEditorSection>(sectionName, ignoreCase: true, out var section))
        {
            return;
        }

        SelectedSection = section;

        if (section == InstanceEditorSection.Java)
        {
            await LoadJavaChoicesAsync();
        }
        else if (section == InstanceEditorSection.Content && IsContentAvailable)
        {
            await LoadSnapshotAsync(includeSizes: true);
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
                SyncJavaChoice();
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

        OpenPathSafely(path, "game directory");
    }

    [RelayCommand(CanExecute = nameof(CanOpenContentFolder))]
    private void OpenContentFolder()
    {
        var instance = SelectedEditableInstance;
        if (instance is null)
        {
            return;
        }

        try
        {
            var directory = instanceContentService.GetCategoryDirectory(instance, SelectedContentCategory);
            Directory.CreateDirectory(directory);
            OpenPathSafely(directory, $"{ContentCategoryTitle} folder");
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the content folder: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageContentItem))]
    private async Task ToggleContentItemAsync(InstanceContentItem? item)
    {
        var instance = SelectedEditableInstance;
        if (instance is null || item is null)
        {
            return;
        }

        IsContentBusy = true;
        try
        {
            await instanceContentService.SetEnabledAsync(instance, item, !item.IsEnabled);
            await LoadSnapshotAsync(includeSizes: true, showErrors: false);
            StatusMessage = item.IsEnabled
                ? $"Disabled {item.DisplayName}."
                : $"Enabled {item.DisplayName}.";
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not update {item.DisplayName}: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageContentItem))]
    private async Task RevealContentItemAsync(InstanceContentItem? item)
    {
        var instance = SelectedEditableInstance;
        if (instance is null || item is null)
        {
            return;
        }

        try
        {
            await instanceContentService.RevealAsync(instance, item);
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not open {item.DisplayName}: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageContentItem))]
    private async Task DeleteContentItemAsync(InstanceContentItem? item)
    {
        var instance = SelectedEditableInstance;
        if (instance is null || item is null)
        {
            return;
        }

        try
        {
            if (!await confirmationDialogService.ConfirmContentDeletionAsync(item.DisplayName, instance.Name))
            {
                return;
            }
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not confirm deletion: {exception.Message}";
            ReportError(ContentStatusMessage);
            return;
        }

        IsContentBusy = true;
        try
        {
            await instanceContentService.DeleteAsync(instance, item);
            await LoadSnapshotAsync(includeSizes: true, showErrors: false);
            StatusMessage = $"Deleted {item.DisplayName}.";
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not delete {item.DisplayName}: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageContent))]
    private async Task RefreshContentAsync()
    {
        await LoadSnapshotAsync(includeSizes: true);
    }

    [RelayCommand(CanExecute = nameof(CanManageContent))]
    private void ShowContentCategory(string? categoryName)
    {
        if (!Enum.TryParse<InstanceContentCategory>(categoryName, ignoreCase: true, out var category))
        {
            return;
        }

        SelectedContentCategory = category;
    }

    [RelayCommand(CanExecute = nameof(CanManageContent))]
    private void ToggleModBrowser()
    {
        IsModBrowserVisible = !IsModBrowserVisible;
        if (IsModBrowserVisible)
        {
            SelectedContentCategory = InstanceContentCategory.Mods;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageContent))]
    private async Task SearchModsAsync()
    {
        var instance = SelectedEditableInstance;
        if (instance is null)
        {
            return;
        }

        IsContentBusy = true;
        ContentStatusMessage = "Searching CurseForge mods...";
        try
        {
            var loader = instance.Type switch
            {
                InstanceType.Forge => "forge",
                InstanceType.NeoForge => "neoforge",
                InstanceType.Fabric => "fabric",
                InstanceType.Quilt => "quilt",
                InstanceType.CurseForge when !string.IsNullOrWhiteSpace(instance.ModLoaderVersion) =>
                    instance.ModLoaderVersion.Contains("fabric", StringComparison.OrdinalIgnoreCase) ? "fabric"
                    : instance.ModLoaderVersion.Contains("quilt", StringComparison.OrdinalIgnoreCase) ? "quilt"
                    : instance.ModLoaderVersion.Contains("neo", StringComparison.OrdinalIgnoreCase) ? "neoforge"
                    : "forge",
                _ => null
            };

            var results = await curseForgeService.SearchModsAsync(
                ModSearchQuery,
                instance.MinecraftVersion,
                loader);
            ModSearchResults.Clear();
            foreach (var mod in results)
            {
                ModSearchResults.Add(mod);
            }

            SelectedContentMod = ModSearchResults.FirstOrDefault();
            ContentStatusMessage = ModSearchResults.Count == 0
                ? "No mods matched that search."
                : $"Found {ModSearchResults.Count} mods.";
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Mod search failed: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallSelectedMod))]
    private async Task InstallSelectedModAsync()
    {
        var instance = SelectedEditableInstance;
        if (instance is null || SelectedContentMod is null || SelectedModFile is null)
        {
            return;
        }

        IsContentBusy = true;
        ContentStatusMessage = $"Installing {SelectedContentMod.Name}...";
        try
        {
            await curseForgeService.InstallModAsync(instance, SelectedContentMod, SelectedModFile);
            await LoadSnapshotAsync(includeSizes: true, showErrors: false);
            ContentStatusMessage = $"Installed {SelectedContentMod.Name}.";
            StatusMessage = ContentStatusMessage;
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Mod install failed: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
        }
    }

    private bool CanInstallSelectedMod() =>
        CanManageContent()
        && SelectedContentMod is not null
        && SelectedModFile is not null
        && !IsContentBusy;

    partial void OnSelectedContentModChanged(ContentMod? value) => _ = LoadModFilesAsync(value);

    private async Task LoadModFilesAsync(ContentMod? mod)
    {
        ModFiles.Clear();
        SelectedModFile = null;
        OnPropertyChanged(nameof(HasModFiles));
        InstallSelectedModCommand.NotifyCanExecuteChanged();

        if (mod is null || mod.CurseForgeProjectId <= 0 || SelectedEditableInstance is null)
        {
            return;
        }

        try
        {
            var files = await curseForgeService.GetModFilesAsync(
                mod.CurseForgeProjectId,
                SelectedEditableInstance.MinecraftVersion);
            foreach (var file in files)
            {
                ModFiles.Add(file);
            }

            SelectedModFile = ModFiles.FirstOrDefault();
            OnPropertyChanged(nameof(HasModFiles));
            InstallSelectedModCommand.NotifyCanExecuteChanged();
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not load mod files: {exception.Message}";
        }
    }

    partial void OnSelectedModFileChanged(ContentModFile? value) =>
        InstallSelectedModCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanApplyMemoryPreset))]
    private void ApplyMemoryPreset(int megabytes)
    {
        MaximumRamMb = Math.Max(MinimumRamMb, megabytes);
    }

    [RelayCommand(CanExecute = nameof(CanEditFields))]
    private void ApplyWindowPreset(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset))
        {
            return;
        }

        var parts = preset.Split('x', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 2
            && int.TryParse(parts[0], out var width)
            && int.TryParse(parts[1], out var height))
        {
            ScreenWidth = width;
            ScreenHeight = height;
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
            await LoadSnapshotAsync(includeSizes: true, showErrors: false);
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
        if (!ValidateForm())
        {
            StatusMessage = HasNameError ? NameValidationMessage : MemoryValidationMessage;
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

            var configuration = BuildConfiguration();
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
    private async Task CancelAsync()
    {
        if (HasUnsavedChanges && IsEditingExistingInstance)
        {
            try
            {
                if (!await confirmationDialogService.ConfirmDiscardInstanceChangesAsync(InstanceName))
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                StatusMessage = $"Could not confirm navigation: {exception.Message}";
                ReportError(StatusMessage);
                return;
            }
        }

        ReturnToLibrary(_editingInstanceId);
    }

    [RelayCommand(CanExecute = nameof(CanRunInstanceAction))]
    private async Task DeleteInstanceAsync()
    {
        var instance = SelectedEditableInstance;
        if (instance is null)
        {
            return;
        }

        try
        {
            if (!await confirmationDialogService.ConfirmInstanceDeletionAsync(instance.Name))
            {
                return;
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not confirm deletion: {exception.Message}";
            ReportError(StatusMessage);
            return;
        }

        IsBusy = true;
        try
        {
            await instanceService.DeleteInstanceAsync(instance.Id);
            StatusMessage = $"Deleted {instance.Name}.";
            ReturnToLibrary(null);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Delete failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunInstanceAction))]
    private async Task DuplicateInstanceAsync()
    {
        var instance = SelectedEditableInstance;
        if (instance is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var copy = await instanceService.DuplicateInstanceAsync(instance.Id);
            await LoadEditableInstancesAsync();
            var editableCopy = EditableInstances.FirstOrDefault(candidate => candidate.Id == copy.Id) ?? copy;
            SetSelectedEditableInstance(editableCopy);
            SelectedSection = InstanceEditorSection.Overview;
            await PopulateEditFormAsync(editableCopy);
            await LoadSnapshotAsync(includeSizes: true);
            StatusMessage = $"Duplicated {instance.Name} as {editableCopy.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Duplicate failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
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
        _isPopulatingForm = true;
        try
        {
            _lockedMinecraftVersionId = null;
            _currentModpackFileId = 0;
            IsModpackInstance = false;
            EditorTitle = "Create Vanilla Instance";
            InstanceMetaLabel = "Vanilla · new profile";
            InstanceTypeLabel = "Vanilla";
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
            LastPlayedLabel = "Not launched yet";
            _originalConfiguration = BuildConfiguration();
        }
        finally
        {
            _isPopulatingForm = false;
        }

        HasUnsavedChanges = false;
        RefreshValidation();
        OnPropertyChanged(nameof(InstanceAvatarLabel));
        OnPropertyChanged(nameof(InstanceLocationLabel));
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

        _isPopulatingForm = true;
        try
        {
            _editingInstanceId = instance.Id;
            var isModpack = instance.Type == InstanceType.CurseForge;
            _lockedMinecraftVersionId = isModpack ? instance.MinecraftVersion : null;
            _currentModpackFileId = instance.CurseForgeFileId;
            IsModpackInstance = isModpack;
            EditorTitle = instance.Name;
            InstanceMetaLabel = FormatInstanceMeta(instance);
            InstanceTypeLabel = isModpack ? "CurseForge modpack" : instance.Type.ToString();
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
            LastPlayedLabel = instance.LastPlayed is null
                ? "Never launched"
                : $"Last played {instance.LastPlayed.Value.ToLocalTime():MMM d, yyyy}";
            _originalConfiguration = BuildConfiguration();
        }
        finally
        {
            _isPopulatingForm = false;
        }

        HasUnsavedChanges = false;
        SyncJavaChoice();
        RefreshValidation();
        OnPropertyChanged(nameof(InstanceAvatarLabel));
        OnPropertyChanged(nameof(InstanceLocationLabel));

        if (IsModpackInstance)
        {
            StatusMessage = "Loading modpack versions...";
            await LoadModpackVersionsAsync(instance);
            StatusMessage = CanChooseModpackVersion
                ? "Choose a modpack file in Version & pack to upgrade or downgrade."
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

        try
        {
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
        catch (Exception exception)
        {
            StatusMessage = $"Could not load modpack versions: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    private void ClearModpackVersions()
    {
        AvailableModpackVersions.Clear();
        SelectedModpackVersion = null;
        OnPropertyChanged(nameof(CanChooseModpackVersion));
    }

    private async Task LoadJavaChoicesAsync()
    {
        if (_javaChoicesLoaded)
        {
            SyncJavaChoice();
            return;
        }

        IsBusy = true;
        StatusMessage = "Looking for Java installations...";
        try
        {
            var installations = await javaService.FindInstallationsAsync();
            JavaChoices.Clear();
            JavaChoices.Add(new JavaChoice(string.Empty, "Launcher default", "Use the global Java setting"));

            foreach (var installation in installations)
            {
                JavaChoices.Add(new JavaChoice(
                    installation.Path,
                    $"Java {installation.MajorVersion}",
                    $"{installation.Version} · {installation.Path}"));
            }

            _javaChoicesLoaded = true;
            SyncJavaChoice();
            await RefreshJavaCompatibilityAsync();
            StatusMessage = installations.Count == 0
                ? "No Java installations were found. Browse for a java executable manually."
                : $"Found {installations.Count} Java installation(s).";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not detect Java installations: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshJavaCompatibilityAsync()
    {
        var versionId = _lockedMinecraftVersionId ?? SelectedMinecraftVersion?.Id;
        if (string.IsNullOrWhiteSpace(versionId))
        {
            HasJavaCompatibilityWarning = false;
            JavaCompatibilityMessage = string.Empty;
            InstallMatchingJavaCommand.NotifyCanExecuteChanged();
            return;
        }

        try
        {
            var settings = _settings ?? await settingsService.LoadAsync();
            var probeInstance = new MinecraftInstance(
                _editingInstanceId ?? "preview",
                string.IsNullOrWhiteSpace(InstanceName) ? "Preview" : InstanceName.Trim(),
                IsModpackInstance ? InstanceType.CurseForge : InstanceType.Vanilla,
                versionId,
                string.Empty,
                string.Empty,
                DateTimeOffset.MinValue,
                0,
                false,
                false)
            {
                GameDirectory = GameDirectory,
                JavaExecutablePath = JavaExecutablePath
            };

            var result = await javaCompatibilityService.CheckAsync(probeInstance, settings);
            HasJavaCompatibilityWarning = !result.IsCompatible;
            JavaCompatibilityMessage = result.RequiredMajorVersion <= 0 && result.IsCompatible
                ? string.Empty
                : result.Message;
            if (result.IsCompatible && result.RequiredMajorVersion <= 0)
            {
                HasJavaCompatibilityWarning = false;
            }
        }
        catch
        {
            HasJavaCompatibilityWarning = false;
            JavaCompatibilityMessage = string.Empty;
        }

        InstallMatchingJavaCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanInstallMatchingJava))]
    private async Task InstallMatchingJavaAsync()
    {
        var versionId = _lockedMinecraftVersionId ?? SelectedMinecraftVersion?.Id;
        if (string.IsNullOrWhiteSpace(versionId))
        {
            return;
        }

        IsBusy = true;
        StatusMessage = $"Installing Java runtime for Minecraft {versionId}...";
        try
        {
            await javaRuntimeInstaller.InstallRuntimeForVersionAsync(versionId);
            _javaChoicesLoaded = false;
            await LoadJavaChoicesAsync();
            StatusMessage = $"Java runtime for Minecraft {versionId} installed.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Java install failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanInstallMatchingJava() =>
        HasJavaCompatibilityWarning
        && !IsBusy
        && (!string.IsNullOrWhiteSpace(_lockedMinecraftVersionId) || SelectedMinecraftVersion is not null);

    private void SyncJavaChoice()
    {
        if (JavaChoices.Count == 0)
        {
            return;
        }

        _isSyncingJavaChoice = true;
        try
        {
            var match = JavaChoices.FirstOrDefault(choice =>
                string.Equals(choice.Path, JavaExecutablePath, StringComparison.OrdinalIgnoreCase));

            if (match is null && !string.IsNullOrWhiteSpace(JavaExecutablePath))
            {
                match = new JavaChoice(JavaExecutablePath, "Custom executable", JavaExecutablePath);
                JavaChoices.Add(match);
            }

            SelectedJavaChoice = match ?? JavaChoices[0];
        }
        finally
        {
            _isSyncingJavaChoice = false;
        }
    }

    private async Task LoadSnapshotAsync(bool includeSizes, bool showErrors = true)
    {
        if (!IsEditingExistingInstance)
        {
            return;
        }

        var instance = SelectedEditableInstance;
        if (instance is null || string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            instance = await GetEditingInstanceAsync();
        }

        if (instance is null)
        {
            return;
        }

        var loadVersion = ++_contentLoadVersion;
        IsContentBusy = true;
        ContentStatusMessage = includeSizes ? "Scanning mods, packs, and worlds..." : "Scanning instance...";

        try
        {
            var snapshot = await instanceContentService.GetSnapshotAsync(instance, includeSizes);
            if (loadVersion != _contentLoadVersion)
            {
                return;
            }

            ApplySnapshot(snapshot);
            ContentStatusMessage = $"{snapshot.EnabledModCount} mods enabled · {snapshot.DisabledModCount} disabled · {snapshot.WorldCount} worlds";
        }
        catch (Exception exception)
        {
            if (loadVersion != _contentLoadVersion)
            {
                return;
            }

            ContentStatusMessage = $"Could not scan instance content: {exception.Message}";
            if (showErrors)
            {
                ReportError(ContentStatusMessage);
            }
        }
        finally
        {
            if (loadVersion == _contentLoadVersion)
            {
                IsContentBusy = false;
            }
        }
    }

    private void ApplySnapshot(InstanceContentSnapshot snapshot)
    {
        ReplaceItems(Mods, snapshot.Mods);
        ReplaceItems(ResourcePacks, snapshot.ResourcePacks);
        ReplaceItems(ShaderPacks, snapshot.ShaderPacks);
        ReplaceItems(Worlds, snapshot.Worlds);

        EnabledModCount = snapshot.EnabledModCount;
        DisabledModCount = snapshot.DisabledModCount;
        WorldCount = snapshot.WorldCount;
        ResourcePackCount = snapshot.ResourcePackCount;
        ShaderPackCount = snapshot.ShaderPackCount;
        InstanceSizeBytes = snapshot.InstanceSizeBytes;

        NotifyContentState();
    }

    private void ClearContentState()
    {
        _contentLoadVersion++;
        Mods.Clear();
        ResourcePacks.Clear();
        ShaderPacks.Clear();
        Worlds.Clear();
        EnabledModCount = 0;
        DisabledModCount = 0;
        WorldCount = 0;
        ResourcePackCount = 0;
        ShaderPackCount = 0;
        InstanceSizeBytes = 0;
        ContentStatusMessage = "Save the instance before managing its content.";
        NotifyContentState();
    }

    private void NotifyContentState()
    {
        OnPropertyChanged(nameof(IsContentCategoryEmpty));
        OnPropertyChanged(nameof(ContentCategoryTitle));
        OnPropertyChanged(nameof(ContentEmptyMessage));
        OnPropertyChanged(nameof(ModSummaryLabel));
        OnPropertyChanged(nameof(ModDetailLabel));
        OnPropertyChanged(nameof(WorldSummaryLabel));
        OnPropertyChanged(nameof(ResourcePackSummaryLabel));
        OnPropertyChanged(nameof(ShaderPackSummaryLabel));
        OnPropertyChanged(nameof(InstanceSizeLabel));
        ToggleContentItemCommand.NotifyCanExecuteChanged();
        DeleteContentItemCommand.NotifyCanExecuteChanged();
        RevealContentItemCommand.NotifyCanExecuteChanged();
    }

    private static void ReplaceItems(
        ObservableCollection<InstanceContentItem> target,
        IReadOnlyList<InstanceContentItem> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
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

    private bool CanOpenContentFolder() => CanManageContent() && SelectedEditableInstance is not null;

    private bool CanManageContent() => IsEditingExistingInstance && !IsContentBusy && !IsBusy && IsEditorReady;

    private bool CanManageContentItem(InstanceContentItem? item) => item is not null && CanManageContent();

    private bool CanApplyMemoryPreset(int megabytes) => CanEditFields() && megabytes > 0;

    private bool CanRunInstanceAction() => IsEditingExistingInstance && IsEditorReady && !IsBusy;

    private bool CanSave()
    {
        if (!CanEditFields()
            || string.IsNullOrWhiteSpace(InstanceName)
            || NameValidationMessage.Length > 0
            || MemoryValidationMessage.Length > 0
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

    private bool ValidateForm()
    {
        RefreshValidation();
        return string.IsNullOrWhiteSpace(NameValidationMessage)
               && string.IsNullOrWhiteSpace(MemoryValidationMessage);
    }

    private void RefreshValidation()
    {
        NameValidationMessage = string.IsNullOrWhiteSpace(InstanceName)
            ? "Enter an instance name."
            : InstanceName.Trim().Length > 64
                ? "Keep the instance name under 64 characters."
                : string.Empty;

        MemoryValidationMessage = MinimumRamMb > MaximumRamMb
            ? "Minimum memory cannot be greater than maximum memory."
            : MaximumRamMb < 1024
                ? "Allocate at least 1 GB of memory."
                : string.Empty;

        OnPropertyChanged(nameof(HasNameError));
        OnPropertyChanged(nameof(HasMemoryError));
        OnPropertyChanged(nameof(MemorySummaryLabel));
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void RefreshDirtyState()
    {
        if (_isPopulatingForm || IsCreateMode || _originalConfiguration is null)
        {
            return;
        }

        var changed = !ConfigurationEquals(_originalConfiguration, BuildConfiguration())
                      || (IsModpackInstance
                          && SelectedModpackVersion is not null
                          && SelectedModpackVersion.FileId != _currentModpackFileId);

        if (HasUnsavedChanges == changed)
        {
            OnPropertyChanged(nameof(SaveStateLabel));
            return;
        }

        HasUnsavedChanges = changed;
    }

    private MinecraftInstanceConfiguration BuildConfiguration()
    {
        return new MinecraftInstanceConfiguration
        {
            Name = InstanceName.Trim(),
            MinecraftVersion = _lockedMinecraftVersionId
                               ?? SelectedMinecraftVersion?.Id
                               ?? string.Empty,
            GameDirectory = GameDirectory.Trim(),
            MinimumRamMb = MinimumRamMb,
            MaximumRamMb = MaximumRamMb,
            JavaExecutablePath = JavaExecutablePath.Trim(),
            JvmArguments = JvmArguments.Trim(),
            ScreenWidth = ScreenWidth,
            ScreenHeight = ScreenHeight
        };
    }

    private static bool ConfigurationEquals(
        MinecraftInstanceConfiguration left,
        MinecraftInstanceConfiguration right)
    {
        return string.Equals(left.Name, right.Name, StringComparison.Ordinal)
               && string.Equals(left.MinecraftVersion, right.MinecraftVersion, StringComparison.Ordinal)
               && string.Equals(left.GameDirectory, right.GameDirectory, StringComparison.Ordinal)
               && string.Equals(left.JavaExecutablePath, right.JavaExecutablePath, StringComparison.Ordinal)
               && string.Equals(left.JvmArguments, right.JvmArguments, StringComparison.Ordinal)
               && left.MinimumRamMb == right.MinimumRamMb
               && left.MaximumRamMb == right.MaximumRamMb
               && left.ScreenWidth == right.ScreenWidth
               && left.ScreenHeight == right.ScreenHeight;
    }

    private void BuildMemoryPresets()
    {
        MemoryPresets.Clear();
        foreach (var gigabytes in new[] { 2, 4, 6, 8, 12, 16, 24, 32 })
        {
            var megabytes = gigabytes * 1024;
            if (megabytes > SystemMemoryMb)
            {
                continue;
            }

            MemoryPresets.Add(new MemoryPreset(megabytes, $"{gigabytes} GB"));
        }

        if (MemoryPresets.Count == 0)
        {
            MemoryPresets.Add(new MemoryPreset(2048, "2 GB"));
        }
    }

    private static int DetectSystemMemoryMb()
    {
        try
        {
            var totalBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (totalBytes > 0)
            {
                return (int)Math.Clamp(totalBytes / (1024 * 1024), 2048, 262144);
            }
        }
        catch
        {
            // Fall back to a conservative default.
        }

        return 8192;
    }

    private static int CalculateRecommendedMaxRam(int systemMemoryMb)
    {
        var half = systemMemoryMb / 2;
        var capped = Math.Min(half, 8192);
        var rounded = Math.Max(2048, capped / 512 * 512);
        return rounded;
    }

    private void ReturnToLibrary(string? selectedInstanceId)
    {
        navigationService.NavigateTo<InstancesViewModel>(viewModel =>
        {
            viewModel.PendingSelectedInstanceId = selectedInstanceId;
        });
    }

    private void OpenPathSafely(string path, string description)
    {
        try
        {
            OpenPath(path);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the {description}: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    partial void OnEditorTitleChanged(string value) => OnPropertyChanged(nameof(Title));

    partial void OnIsCreateModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEditingExistingInstance));
        OnPropertyChanged(nameof(CanChooseInstance));
        OnPropertyChanged(nameof(CanChooseModpackVersion));
        OnPropertyChanged(nameof(CanRepairModpack));
        OnPropertyChanged(nameof(SaveButtonLabel));
        OnPropertyChanged(nameof(SaveStateLabel));
        OnPropertyChanged(nameof(IsContentAvailable));
        OnPropertyChanged(nameof(HasInstanceActions));
        OnPropertyChanged(nameof(CanChooseSection));
        OnPropertyChanged(nameof(InstanceLocationLabel));
        OpenGameDirectoryCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
        DeleteInstanceCommand.NotifyCanExecuteChanged();
        DuplicateInstanceCommand.NotifyCanExecuteChanged();
        OpenContentFolderCommand.NotifyCanExecuteChanged();
        RefreshContentCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedEditableInstanceChanged(MinecraftInstance? value)
    {
        if (_isChangingEditableInstance || IsCreateMode || value is null)
        {
            return;
        }

        _ = SwitchEditableInstanceAsync(value);
    }

    partial void OnSelectedSectionChanged(InstanceEditorSection value)
    {
        OnPropertyChanged(nameof(IsOverviewSection));
        OnPropertyChanged(nameof(IsContentSection));
        OnPropertyChanged(nameof(IsJavaSection));
        OnPropertyChanged(nameof(IsVersionSection));
    }

    partial void OnSelectedContentCategoryChanged(InstanceContentCategory value)
    {
        OnPropertyChanged(nameof(IsModsCategory));
        OnPropertyChanged(nameof(IsResourcePacksCategory));
        OnPropertyChanged(nameof(IsShaderPacksCategory));
        OnPropertyChanged(nameof(IsWorldsCategory));
        OnPropertyChanged(nameof(IsContentCategoryEmpty));
        OnPropertyChanged(nameof(ContentCategoryTitle));
        OnPropertyChanged(nameof(ContentEmptyMessage));
        OpenContentFolderCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsEditorReadyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsFormEnabled));
        OnPropertyChanged(nameof(CanRepairModpack));
        OnPropertyChanged(nameof(HasInstanceActions));
        OnPropertyChanged(nameof(CanChooseSection));
        SaveCommand.NotifyCanExecuteChanged();
        BrowseGameDirectoryCommand.NotifyCanExecuteChanged();
        BrowseJavaExecutableCommand.NotifyCanExecuteChanged();
        OpenGameDirectoryCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
        SelectSectionCommand.NotifyCanExecuteChanged();
        DeleteInstanceCommand.NotifyCanExecuteChanged();
        DuplicateInstanceCommand.NotifyCanExecuteChanged();
        ApplyWindowPresetCommand.NotifyCanExecuteChanged();
        OpenContentFolderCommand.NotifyCanExecuteChanged();
        RefreshContentCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsFormEnabled));
        OnPropertyChanged(nameof(CanRepairModpack));
        OnPropertyChanged(nameof(HasInstanceActions));
        OnPropertyChanged(nameof(CanChooseSection));
        SaveCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        BrowseGameDirectoryCommand.NotifyCanExecuteChanged();
        BrowseJavaExecutableCommand.NotifyCanExecuteChanged();
        OpenGameDirectoryCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
        SelectSectionCommand.NotifyCanExecuteChanged();
        DeleteInstanceCommand.NotifyCanExecuteChanged();
        DuplicateInstanceCommand.NotifyCanExecuteChanged();
        ApplyWindowPresetCommand.NotifyCanExecuteChanged();
        ApplyMemoryPresetCommand.NotifyCanExecuteChanged();
        OpenContentFolderCommand.NotifyCanExecuteChanged();
        ToggleContentItemCommand.NotifyCanExecuteChanged();
        DeleteContentItemCommand.NotifyCanExecuteChanged();
        RevealContentItemCommand.NotifyCanExecuteChanged();
        RefreshContentCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsContentBusyChanged(bool value)
    {
        ToggleContentItemCommand.NotifyCanExecuteChanged();
        DeleteContentItemCommand.NotifyCanExecuteChanged();
        RevealContentItemCommand.NotifyCanExecuteChanged();
        OpenContentFolderCommand.NotifyCanExecuteChanged();
        RefreshContentCommand.NotifyCanExecuteChanged();
    }

    partial void OnInstanceNameChanged(string value)
    {
        EditorTitle = string.IsNullOrWhiteSpace(value)
            ? IsCreateMode ? "Create Vanilla Instance" : "Instance"
            : value.Trim();
        OnPropertyChanged(nameof(InstanceAvatarLabel));
        RefreshValidation();
        RefreshDirtyState();
    }

    partial void OnSelectedMinecraftVersionChanged(MinecraftVersion? value)
    {
        if (IsMinecraftVersionEditable)
        {
            MinecraftVersionDisplayLabel = value is null
                ? "No Minecraft version selected"
                : $"Minecraft {value.Id}";
        }

        SaveCommand.NotifyCanExecuteChanged();
        RefreshDirtyState();
    }

    partial void OnSelectedModpackVersionChanged(ModpackFileVersion? value)
    {
        SaveCommand.NotifyCanExecuteChanged();
        RefreshDirtyState();
    }

    partial void OnMinimumRamMbChanged(int value)
    {
        RefreshValidation();
        RefreshDirtyState();
    }

    partial void OnMaximumRamMbChanged(int value)
    {
        RefreshValidation();
        RefreshDirtyState();
    }

    partial void OnGameDirectoryChanged(string value)
    {
        OnPropertyChanged(nameof(InstanceLocationLabel));
        RefreshDirtyState();
    }

    partial void OnJavaExecutablePathChanged(string value)
    {
        if (_isPopulatingForm || _isSyncingJavaChoice)
        {
            return;
        }

        SyncJavaChoice();
        RefreshDirtyState();
    }

    partial void OnSelectedJavaChoiceChanged(JavaChoice? value)
    {
        if (_isSyncingJavaChoice || _isPopulatingForm || value is null)
        {
            return;
        }

        _isSyncingJavaChoice = true;
        try
        {
            JavaExecutablePath = value.Path;
        }
        finally
        {
            _isSyncingJavaChoice = false;
        }

        RefreshDirtyState();
        _ = RefreshJavaCompatibilityAsync();
    }

    partial void OnJvmArgumentsChanged(string value) => RefreshDirtyState();

    partial void OnScreenWidthChanged(int value) => RefreshDirtyState();

    partial void OnScreenHeightChanged(int value) => RefreshDirtyState();

    partial void OnHasUnsavedChangesChanged(bool value) => OnPropertyChanged(nameof(SaveStateLabel));

    private async Task SwitchEditableInstanceAsync(MinecraftInstance instance)
    {
        if (IsBusy)
        {
            SetSelectedEditableInstance(EditableInstances.FirstOrDefault(candidate => candidate.Id == _editingInstanceId));
            return;
        }

        if (HasUnsavedChanges)
        {
            try
            {
                if (!await confirmationDialogService.ConfirmDiscardInstanceChangesAsync(InstanceName))
                {
                    SetSelectedEditableInstance(EditableInstances.FirstOrDefault(candidate => candidate.Id == _editingInstanceId));
                    return;
                }
            }
            catch (Exception exception)
            {
                StatusMessage = $"Could not confirm instance switch: {exception.Message}";
                ReportError(StatusMessage);
                SetSelectedEditableInstance(EditableInstances.FirstOrDefault(candidate => candidate.Id == _editingInstanceId));
                return;
            }
        }

        IsBusy = true;
        IsEditorReady = true;
        SelectedSection = InstanceEditorSection.Overview;
        StatusMessage = $"Switching to {instance.Name}...";

        try
        {
            await PopulateEditFormAsync(instance);
            await LoadSnapshotAsync(includeSizes: true);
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

    private static string FormatInstanceMeta(MinecraftInstance instance)
    {
        var kind = instance.Type == InstanceType.CurseForge ? "CurseForge modpack" : $"{instance.Type} instance";
        var loader = string.IsNullOrWhiteSpace(instance.ModLoaderVersion)
            ? (instance.Type == InstanceType.CurseForge ? "Modpack profile" : "Vanilla profile")
            : instance.ModLoaderVersion;
        return $"{kind} · {loader} · Minecraft {instance.MinecraftVersion}";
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
