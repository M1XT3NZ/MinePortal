using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public enum InstanceEditorSection
{
    Overview,
    Content,
    Java,
    Version
}

public sealed record MemoryPreset(int MaxMb, string Label);

public sealed record JavaChoice(string Path, string Label, string Detail);

public sealed record LoaderKindChoice(InstanceType Type, string Label);

public sealed partial class ContentUpdateItemViewModel : ObservableObject
{
    public ContentUpdateItemViewModel(ContentUpdateInfo info)
    {
        Info = info;
        IsSelected = info.HasUpdate;
    }

    public ContentUpdateInfo Info { get; }

    public string Id => Info.Id;

    public string Name => Info.Name;

    public string Provider => Info.Provider;

    public string DetailLabel => Info.HasUpdate
        ? $"{Info.FileName} → {Info.LatestDisplayName}"
        : "Up to date";

    public bool HasUpdate => Info.HasUpdate;

    public string BadgeLabel => Info.HasUpdate ? "Update" : "Current";

    [ObservableProperty]
    private bool _isSelected;
}

public sealed partial class InstanceEditorViewModel(
    IInstanceService instanceService,
    IMinecraftService minecraftService,
    ICurseForgeService curseForgeService,
    IModrinthService modrinthService,
    IModLoaderPreparationService modLoaderPreparationService,
    ISettingsService settingsService,
    IFilePickerService filePickerService,
    IJavaService javaService,
    IJavaCompatibilityService javaCompatibilityService,
    IJavaRuntimeInstaller javaRuntimeInstaller,
    IInstanceContentService instanceContentService,
    IConfirmationDialogService confirmationDialogService,
    INavigationService navigationService,
    IAppDataPaths appDataPaths) : PageViewModelBase("Instance Editor"), IInitializableViewModel, IDisposable
{
    private string? _editingInstanceId;
    private string? _lockedMinecraftVersionId;
    private int _currentModpackFileId;
    private string _currentModrinthVersionId = string.Empty;
    private LauncherSettings? _settings;
    private CancellationTokenSource? _maintenanceCancellationSource;
    private CancellationTokenSource? _loadCancellationSource;
    private CancellationTokenSource? _contentCancellationSource;
    private bool _disposed;
    private bool _isChangingEditableInstance;
    private bool _isPopulatingForm;
    private bool _isSyncingJavaChoice;
    private bool _javaChoicesLoaded;
    private bool _contentItemsLoaded;
    private bool _modpackVersionsLoaded;
    private bool _loaderVersionsLoaded;
    private InstanceType _storedInstanceType = InstanceType.Vanilla;
    private string? _storedModLoaderVersion;
    private string? _storedMinecraftVersion;
    private int _contentLoadVersion;
    private int _summaryLoadVersion;
    private MinecraftInstanceConfiguration? _originalConfiguration;

    [ObservableProperty]
    private LoaderKindChoice? _selectedLoaderKindChoice;

    [ObservableProperty]
    private MinecraftModLoaderIndex? _selectedLoaderVersion;

    [ObservableProperty]
    private string _editorTitle = "Create Instance";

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
    [NotifyPropertyChangedFor(nameof(IsLoaderEditable))]
    [NotifyPropertyChangedFor(nameof(RequiresLoaderVersion))]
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
    [NotifyPropertyChangedFor(nameof(JavaPathSummary))]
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
    private bool _isCheckingContentUpdates;

    [ObservableProperty]
    private bool _isContentDropHintVisible;

    [ObservableProperty]
    private string _contentStatusMessage = "Open Content to scan installed mods and worlds.";

    [ObservableProperty]
    private string _contentUpdatesStatusMessage = string.Empty;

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

    public ObservableCollection<MinecraftModLoaderIndex> AvailableLoaderVersions { get; } = [];

    public IReadOnlyList<LoaderKindChoice> LoaderKindChoices { get; } =
    [
        new(InstanceType.Vanilla, "Vanilla"),
        new(InstanceType.Forge, "Forge"),
        new(InstanceType.NeoForge, "NeoForge"),
        new(InstanceType.Fabric, "Fabric"),
        new(InstanceType.Quilt, "Quilt")
    ];

    public ObservableCollection<MinecraftInstance> EditableInstances { get; } = [];

    public ObservableCollection<ModpackFileVersion> AvailableModpackVersions { get; } = [];

    public ObservableCollection<MemoryPreset> MemoryPresets { get; } = [];

    public ObservableCollection<JavaChoice> JavaChoices { get; } = [];

    public string JavaPathSummary
    {
        get
        {
            var globalPath = string.IsNullOrWhiteSpace(_settings?.JavaExecutablePath)
                ? "(not set — install or browse in Settings)"
                : _settings.JavaExecutablePath;
            if (string.IsNullOrWhiteSpace(JavaExecutablePath))
            {
                return $"Using launcher default: {globalPath}";
            }

            return $"Instance override: {JavaExecutablePath}{Environment.NewLine}Global default: {globalPath}";
        }
    }

    public ObservableCollection<InstanceContentItem> Mods { get; } = [];

    public ObservableCollection<InstanceContentItem> ResourcePacks { get; } = [];

    public ObservableCollection<InstanceContentItem> ShaderPacks { get; } = [];

    public ObservableCollection<InstanceContentItem> Worlds { get; } = [];

    public ObservableCollection<ContentMod> ModSearchResults { get; } = [];

    public ObservableCollection<ContentModFile> ModFiles { get; } = [];

    public ObservableCollection<ContentUpdateItemViewModel> ContentUpdates { get; } = [];

    public bool HasContentUpdates => ContentUpdates.Any(item => item.HasUpdate);

    public bool HasContentUpdateResults => ContentUpdates.Count > 0;

    [ObservableProperty]
    private bool _isModBrowserVisible;

    [ObservableProperty]
    private string _modSearchQuery = string.Empty;

    [ObservableProperty]
    private ContentMod? _selectedContentMod;

    [ObservableProperty]
    private ContentModFile? _selectedModFile;

    [ObservableProperty]
    private string _selectedModProvider = "CurseForge";

    public ObservableCollection<string> ModProviders { get; } = ["CurseForge", "Modrinth"];

    public bool IsCurseForgeModProvider => SelectedModProvider == "CurseForge";

    public bool UsesModrinthContentProvider =>
        IsCurseForgeContentBrowserCategory && !IsCurseForgeModProvider;

    public bool HasModFiles => ModFiles.Count > 0;

    public bool IsEditingExistingInstance => !IsCreateMode;

    public bool CanChooseInstance => IsEditingExistingInstance && EditableInstances.Count > 1;

    public bool CanChooseModpackVersion => IsModpackInstance && AvailableModpackVersions.Count > 0;

    public bool CanRepairModpack => IsModpackInstance && IsEditingExistingInstance && !IsBusy && IsEditorReady;

    public bool CanCancelMaintenance => _maintenanceCancellationSource is { IsCancellationRequested: false };

    public bool CanCancelContent => IsContentBusy
                                    && _contentCancellationSource is { IsCancellationRequested: false };

    public bool IsFormEnabled => !IsBusy && IsEditorReady;

    public bool IsMinecraftVersionLocked => !IsMinecraftVersionEditable;

    public bool IsLoaderEditable => !IsModpackInstance;

    public bool RequiresLoaderVersion =>
        IsLoaderEditable && SelectedLoaderKindChoice?.Type is not null and not InstanceType.Vanilla;

    public bool CanChooseLoaderVersion => RequiresLoaderVersion && AvailableLoaderVersions.Count > 0;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstanceSizeLabel))]
    private bool _isCalculatingInstanceSize;

    public string InstanceSizeLabel => IsCalculatingInstanceSize
        ? "Calculating…"
        : InstanceSizeBytes > 0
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

    public bool IsCurseForgeContentBrowserCategory => SelectedContentCategory is
        InstanceContentCategory.Mods or InstanceContentCategory.ResourcePacks or InstanceContentCategory.ShaderPacks;

    public string BrowseCurseForgeButtonLabel => SelectedContentCategory switch
    {
        InstanceContentCategory.ResourcePacks => "Browse resource packs",
        InstanceContentCategory.ShaderPacks => "Browse shaders",
        _ => "Browse mods"
    };

    public string CurseForgeBrowserTitle => SelectedContentCategory switch
    {
        InstanceContentCategory.ResourcePacks when !IsCurseForgeModProvider => "Browse Modrinth resource packs",
        InstanceContentCategory.ResourcePacks => "Browse CurseForge resource packs",
        InstanceContentCategory.ShaderPacks when !IsCurseForgeModProvider => "Browse Modrinth shaders",
        InstanceContentCategory.ShaderPacks => "Browse CurseForge shaders",
        InstanceContentCategory.Mods when !IsCurseForgeModProvider => "Browse Modrinth mods",
        _ => "Browse CurseForge mods"
    };

    public string ContentBrowserSubtitle => SelectedContentCategory switch
    {
        InstanceContentCategory.ResourcePacks when !IsCurseForgeModProvider =>
            "Search Modrinth and install resource packs into this instance's resourcepacks folder.",
        InstanceContentCategory.ShaderPacks when !IsCurseForgeModProvider =>
            "Search Modrinth and install shader packs into this instance's shaderpacks folder.",
        InstanceContentCategory.Mods when !IsCurseForgeModProvider =>
            "Search Modrinth and install mods into this instance's mods folder.",
        InstanceContentCategory.ResourcePacks =>
            "Search CurseForge and install resource packs for this instance's Minecraft version.",
        InstanceContentCategory.ShaderPacks =>
            "Search CurseForge and install shader packs for this instance's Minecraft version.",
        _ => "Search CurseForge and install content for this instance's Minecraft version."
    };

    public string CurseForgeSearchPlaceholder => SelectedContentCategory switch
    {
        InstanceContentCategory.ResourcePacks when !IsCurseForgeModProvider =>
            "Search Modrinth resource packs for this Minecraft version",
        InstanceContentCategory.ResourcePacks => "Search CurseForge resource packs for this Minecraft version",
        InstanceContentCategory.ShaderPacks when !IsCurseForgeModProvider =>
            "Search Modrinth shaders for this Minecraft version",
        InstanceContentCategory.ShaderPacks => "Search CurseForge shaders for this Minecraft version",
        InstanceContentCategory.Mods when !IsCurseForgeModProvider => "Search Modrinth mods for this Minecraft version",
        _ => "Search CurseForge mods for this Minecraft version"
    };

    public string InstallCurseForgeSelectionLabel => SelectedContentCategory switch
    {
        InstanceContentCategory.ResourcePacks => "Install selected resource pack",
        InstanceContentCategory.ShaderPacks => "Install selected shader pack",
        _ => "Install selected mod"
    };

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

    public string? PendingReturnInstanceId { get; set; }

    public InstanceEditorSection? PendingInitialSection { get; set; }

    public void OpenForEdit(
        string instanceId,
        string? returnToDetailInstanceId = null,
        InstanceEditorSection? initialSection = null)
    {
        _editingInstanceId = instanceId;
        IsCreateMode = false;
        PendingReturnInstanceId = returnToDetailInstanceId;
        PendingInitialSection = initialSection;
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        BeginLoadOperation();
        var cancellationToken = _loadCancellationSource!.Token;

        IsBusy = true;
        IsEditorReady = true;
        SelectedSection = InstanceEditorSection.Overview;
        _contentItemsLoaded = false;
        _modpackVersionsLoaded = false;
        _loaderVersionsLoaded = false;
        _javaChoicesLoaded = false;
        StatusMessage = "Loading editor...";
        SystemMemoryMb = DetectSystemMemoryMb();
        RecommendedMaxRamMb = CalculateRecommendedMaxRam(SystemMemoryMb);
        BuildMemoryPresets();

        try
        {
            _settings = await settingsService.LoadAsync(cancellationToken);

            if (IsCreateMode)
            {
                await LoadVersionsAsync();
                cancellationToken.ThrowIfCancellationRequested();
                EditableInstances.Clear();
                SetSelectedEditableInstance(null);
                OnPropertyChanged(nameof(CanChooseInstance));
                ClearModpackVersions();
                ClearContentState();
                PopulateCreateForm(_settings);
                StatusMessage = "Ready to create an instance.";
                return;
            }

            await LoadEditableInstancesAsync();
            cancellationToken.ThrowIfCancellationRequested();
            await PopulateEditFormAsync();
            cancellationToken.ThrowIfCancellationRequested();

            IsBusy = false;
            StatusMessage = SelectedEditableInstance is null
                ? "Ready."
                : $"Editing {SelectedEditableInstance.Name}.";

            var backgroundTasks = new List<Task> { LoadSummaryAsync(cancellationToken) };
            if (!IsMinecraftVersionLocked)
            {
                backgroundTasks.Add(ReloadVersionsPreservingSelectionAsync());
            }

            await Task.WhenAll(backgroundTasks);

            if (PendingInitialSection is { } initialSection)
            {
                PendingInitialSection = null;
                await SelectSectionAsync(initialSection.ToString());
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Editor load cancelled.";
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
            if (!_contentItemsLoaded)
            {
                // Skip per-item and full-tree sizing so the list appears quickly; Overview already has summary size.
                await LoadSnapshotAsync(includeSizes: false);
                _contentItemsLoaded = true;
            }
        }
        else if (section == InstanceEditorSection.Version && IsModpackInstance && !_modpackVersionsLoaded)
        {
            var instance = SelectedEditableInstance ?? await GetEditingInstanceAsync();
            if (instance is not null)
            {
                StatusMessage = "Loading modpack versions...";
                await LoadModpackVersionsAsync(instance);
                _modpackVersionsLoaded = true;
                StatusMessage = CanChooseModpackVersion
                    ? "Choose a modpack file to upgrade or downgrade."
                    : $"Editing {instance.Name}.";
            }
        }
        else if (section == InstanceEditorSection.Version && IsLoaderEditable && !_loaderVersionsLoaded)
        {
            StatusMessage = "Loading mod loader versions...";
            await LoadLoaderVersionsAsync(cancellationToken: default);
            _loaderVersionsLoaded = true;
            StatusMessage = RequiresLoaderVersion
                ? CanChooseLoaderVersion
                    ? "Choose a mod loader version."
                    : "No mod loader versions were found for this Minecraft release."
                : SelectedEditableInstance is null
                    ? "Ready to create an instance."
                    : $"Editing {SelectedEditableInstance.Name}.";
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
                javaService.InvalidateDiscoveryCache();
                _javaChoicesLoaded = false;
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
            await LoadSnapshotAsync(includeSizes: false, showErrors: false);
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
            await LoadSnapshotAsync(includeSizes: false, showErrors: false);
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

    [RelayCommand(CanExecute = nameof(CanCheckContentUpdates))]
    private async Task CheckContentUpdatesAsync()
    {
        var instance = SelectedEditableInstance;
        if (instance is null)
        {
            return;
        }

        IsCheckingContentUpdates = true;
        IsContentBusy = true;
        ClearError();
        ContentUpdatesStatusMessage = "Checking managed content for updates…";
        try
        {
            var cfTask = curseForgeService.CheckContentUpdatesAsync(instance);
            var mrTask = modrinthService.CheckContentUpdatesAsync(instance);
            await Task.WhenAll(cfTask, mrTask);
            var combined = cfTask.Result.Concat(mrTask.Result)
                .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            ContentUpdates.Clear();
            foreach (var item in combined)
            {
                ContentUpdates.Add(new ContentUpdateItemViewModel(item));
            }

            var updateCount = ContentUpdates.Count(item => item.HasUpdate);
            ContentUpdatesStatusMessage = updateCount == 0
                ? (ContentUpdates.Count == 0
                    ? "No managed CurseForge/Modrinth content with project ids was found."
                    : "Managed content is up to date.")
                : $"{updateCount} content update{(updateCount == 1 ? "" : "s")} available.";
            OnPropertyChanged(nameof(HasContentUpdates));
            OnPropertyChanged(nameof(HasContentUpdateResults));
            InstallSelectedContentUpdatesCommand.NotifyCanExecuteChanged();
            InstallAllContentUpdatesCommand.NotifyCanExecuteChanged();
        }
        catch (Exception exception)
        {
            ContentUpdatesStatusMessage = $"Content update check failed: {exception.Message}";
            ReportError(ContentUpdatesStatusMessage);
        }
        finally
        {
            IsCheckingContentUpdates = false;
            IsContentBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallSelectedContentUpdates))]
    private async Task InstallSelectedContentUpdatesAsync()
    {
        var selected = ContentUpdates.Where(item => item.IsSelected && item.HasUpdate).Select(item => item.Id).ToList();
        await InstallContentUpdatesCoreAsync(selected);
    }

    [RelayCommand(CanExecute = nameof(CanInstallAllContentUpdates))]
    private async Task InstallAllContentUpdatesAsync()
    {
        var selected = ContentUpdates.Where(item => item.HasUpdate).Select(item => item.Id).ToList();
        await InstallContentUpdatesCoreAsync(selected);
    }

    private async Task InstallContentUpdatesCoreAsync(IReadOnlyList<string> selectedIds)
    {
        var instance = SelectedEditableInstance;
        if (instance is null || selectedIds.Count == 0)
        {
            return;
        }

        IsContentBusy = true;
        ClearError();
        ContentUpdatesStatusMessage = $"Installing {selectedIds.Count} content update(s)…";
        try
        {
            var cfIds = selectedIds.Where(id => id.StartsWith("cf:", StringComparison.OrdinalIgnoreCase)).ToList();
            var mrIds = selectedIds.Where(id => id.StartsWith("mr:", StringComparison.OrdinalIgnoreCase)).ToList();
            if (cfIds.Count > 0)
            {
                await curseForgeService.InstallContentUpdatesAsync(instance, cfIds);
            }

            if (mrIds.Count > 0)
            {
                await modrinthService.InstallContentUpdatesAsync(instance, mrIds);
            }

            ContentUpdatesStatusMessage = "Content updates installed.";
            await CheckContentUpdatesAsync();
            await LoadSnapshotAsync(includeSizes: false);
        }
        catch (Exception exception)
        {
            ContentUpdatesStatusMessage = $"Content update install failed: {exception.Message}";
            ReportError(ContentUpdatesStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
        }
    }

    private bool CanCheckContentUpdates() =>
        SelectedEditableInstance is not null && !IsContentBusy && !IsBusy && IsEditorReady;

    private bool CanInstallSelectedContentUpdates() =>
        CanCheckContentUpdates() && ContentUpdates.Any(item => item.IsSelected && item.HasUpdate);

    private bool CanInstallAllContentUpdates() =>
        CanCheckContentUpdates() && ContentUpdates.Any(item => item.HasUpdate);

    [RelayCommand(CanExecute = nameof(CanManageContent))]
    private void ShowContentCategory(string? categoryName)
    {
        if (!Enum.TryParse<InstanceContentCategory>(categoryName, ignoreCase: true, out var category))
        {
            return;
        }

        SelectedContentCategory = category;
    }

    [RelayCommand(CanExecute = nameof(CanToggleModBrowser))]
    private void ToggleModBrowser()
    {
        if (!IsCurseForgeContentBrowserCategory)
        {
            return;
        }

        IsModBrowserVisible = !IsModBrowserVisible;
    }

    [RelayCommand(CanExecute = nameof(CanImportContentFiles))]
    private async Task AddContentFilesAsync()
    {
        var instance = SelectedEditableInstance;
        if (instance is null)
        {
            return;
        }

        var filters = GetContentImportFilters(SelectedContentCategory);
        if (filters.Count == 0)
        {
            return;
        }

        IReadOnlyList<string> selectedPaths;
        try
        {
            selectedPaths = await filePickerService.PickOpenFilesAsync(
                $"Add {ContentCategoryTitle.ToLowerInvariant()}",
                filters,
                instanceContentService.GetCategoryDirectory(instance, SelectedContentCategory));
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not open the file picker: {exception.Message}";
            ReportError(ContentStatusMessage);
            return;
        }

        if (selectedPaths.Count == 0)
        {
            return;
        }

        await ImportContentFilesAsync(selectedPaths);
    }

    [RelayCommand(CanExecute = nameof(CanImportContentFiles))]
    private async Task ImportContentFilesAsync(IReadOnlyList<string>? sourcePaths)
    {
        var instance = SelectedEditableInstance;
        if (instance is null || sourcePaths is null || sourcePaths.Count == 0)
        {
            return;
        }

        IsContentBusy = true;
        ClearError();
        ContentStatusMessage = $"Importing {sourcePaths.Count} item(s)...";
        var cancellationToken = BeginContentOperation();
        try
        {
            var importedPaths = await instanceContentService.ImportFilesAsync(
                instance,
                SelectedContentCategory,
                sourcePaths,
                cancellationToken);
            await LoadSnapshotAsync(includeSizes: false, showErrors: false, cancellationToken: cancellationToken);
            ContentStatusMessage = importedPaths.Count == 1
                ? "Imported 1 item."
                : $"Imported {importedPaths.Count} items.";
            StatusMessage = ContentStatusMessage;
        }
        catch (OperationCanceledException)
        {
            ContentStatusMessage = "Import cancelled.";
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Import failed: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
            EndContentOperation();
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
        ClearError();
        ContentStatusMessage = UsesModrinthContentProvider switch
        {
            true when SelectedContentCategory == InstanceContentCategory.ResourcePacks =>
                "Searching Modrinth resource packs...",
            true when SelectedContentCategory == InstanceContentCategory.ShaderPacks =>
                "Searching Modrinth shaders...",
            true => "Searching Modrinth mods...",
            false when SelectedContentCategory == InstanceContentCategory.ResourcePacks =>
                "Searching CurseForge resource packs...",
            false when SelectedContentCategory == InstanceContentCategory.ShaderPacks =>
                "Searching CurseForge shaders...",
            _ => "Searching CurseForge mods..."
        };
        var cancellationToken = BeginContentOperation();
        try
        {
            var loader = ResolveInstanceModLoader(instance);

            IReadOnlyList<ContentMod> results;
            if (UsesModrinthContentProvider)
            {
                results = await modrinthService.SearchContentAsync(
                    ModSearchQuery,
                    MapModrinthProjectType(SelectedContentCategory),
                    instance.MinecraftVersion,
                    IsModsCategory ? loader : null,
                    cancellationToken);
            }
            else
            {
                results = await curseForgeService.SearchContentAsync(
                    ModSearchQuery,
                    GetCurseForgeClassId(SelectedContentCategory),
                    instance.MinecraftVersion,
                    loader,
                    cancellationToken);
            }

            ModSearchResults.Clear();
            foreach (var mod in results)
            {
                ModSearchResults.Add(mod);
            }

            SelectedContentMod = ModSearchResults.FirstOrDefault();
            ContentStatusMessage = ModSearchResults.Count == 0
                ? "No results matched that search."
                : $"Found {ModSearchResults.Count} result(s).";
        }
        catch (OperationCanceledException)
        {
            ContentStatusMessage = "Mod search cancelled.";
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Mod search failed: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
            EndContentOperation();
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
        ClearError();
        var cancellationToken = BeginContentOperation();
        try
        {
            if (UsesModrinthContentProvider)
            {
                ContentStatusMessage = $"Installing {SelectedContentMod.Name}...";
                await modrinthService.InstallModAsync(
                    instance,
                    SelectedContentMod,
                    SelectedModFile,
                    SelectedContentCategory,
                    cancellationToken);
                await LoadSnapshotAsync(includeSizes: false, showErrors: false, cancellationToken: cancellationToken);
                ContentStatusMessage = $"Installed {SelectedContentMod.Name}.";
                StatusMessage = ContentStatusMessage;
                return;
            }

            var dependencyCount = await curseForgeService.CountInstallDependenciesAsync(
                instance,
                SelectedContentMod,
                SelectedModFile,
                SelectedContentCategory,
                cancellationToken);
            ContentStatusMessage = dependencyCount > 0
                ? $"Installing {SelectedContentMod.Name} (+{dependencyCount} dependencies)..."
                : $"Installing {SelectedContentMod.Name}...";

            var result = await curseForgeService.InstallModAsync(
                instance,
                SelectedContentMod,
                SelectedModFile,
                SelectedContentCategory,
                cancellationToken);
            await LoadSnapshotAsync(includeSizes: false, showErrors: false, cancellationToken: cancellationToken);
            ContentStatusMessage = result.DependencyCount > 0
                ? $"Installed {SelectedContentMod.Name} and {result.DependencyCount} dependencies."
                : $"Installed {SelectedContentMod.Name}.";
            StatusMessage = ContentStatusMessage;
        }
        catch (OperationCanceledException)
        {
            ContentStatusMessage = "Mod install cancelled.";
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Mod install failed: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            EndContentOperation();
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

        if (mod is null || SelectedEditableInstance is null)
        {
            return;
        }

        var cancellationToken = BeginContentOperation();
        try
        {
            IReadOnlyList<ContentModFile> files;
            if (IsCurseForgeModProvider || mod.Provider == "CurseForge")
            {
                if (mod.CurseForgeProjectId <= 0)
                {
                    return;
                }

                files = await curseForgeService.GetModFilesAsync(
                    mod.CurseForgeProjectId,
                    SelectedEditableInstance.MinecraftVersion,
                    cancellationToken);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(mod.ModrinthProjectId))
                {
                    return;
                }

                files = await modrinthService.GetModVersionsAsync(
                    mod.ModrinthProjectId,
                    SelectedEditableInstance.MinecraftVersion,
                    IsModsCategory ? ResolveInstanceModLoader(SelectedEditableInstance) : null,
                    cancellationToken);
            }

            foreach (var file in files)
            {
                ModFiles.Add(file);
            }

            SelectedModFile = ModFiles.FirstOrDefault();
            OnPropertyChanged(nameof(HasModFiles));
            InstallSelectedModCommand.NotifyCanExecuteChanged();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not load mod files: {exception.Message}";
        }
        finally
        {
            EndContentOperation();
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
        ClearError();
        IsBusy = true;

        try
        {
            var instance = await GetEditingInstanceAsync()
                ?? throw new InvalidOperationException("The selected instance no longer exists.");

            StatusMessage = $"Repairing {instance.Name}. Progress is available on Downloads.";
            var repaired = instance.Type == InstanceType.Modrinth
                ? await modrinthService.RepairInstanceAsync(instance, cancellationToken)
                : await curseForgeService.RepairInstanceAsync(instance, cancellationToken);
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

    [RelayCommand(CanExecute = nameof(CanCancelContent))]
    private void CancelContent()
    {
        if (_contentCancellationSource is not { IsCancellationRequested: false } cancellationSource)
        {
            return;
        }

        ContentStatusMessage = "Cancelling content operation...";
        cancellationSource.Cancel();
        OnPropertyChanged(nameof(CanCancelContent));
        CancelContentCommand.NotifyCanExecuteChanged();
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
        ClearError();
        IsBusy = true;

        try
        {
            MinecraftInstance? modpackInstance = null;
            MinecraftInstance? currentInstance = null;
            if (IsModpackInstance
                && !string.IsNullOrWhiteSpace(_editingInstanceId)
                && SelectedModpackVersion is not null
                && IsSelectedModpackVersionChanged())
            {
                StatusMessage = $"Installing modpack version {SelectedModpackVersion.DisplayName}...";
                currentInstance = await GetEditingInstanceAsync()
                    ?? throw new InvalidOperationException("The selected instance no longer exists.");
                modpackInstance = currentInstance.Type == InstanceType.Modrinth
                    ? await modrinthService.InstallModpackVersionAsync(
                        currentInstance,
                        SelectedModpackVersion.ModrinthVersionId,
                        cancellationToken)
                    : await curseForgeService.InstallModpackFileAsync(
                        currentInstance,
                        SelectedModpackVersion.FileId,
                        cancellationToken);
                _currentModpackFileId = modpackInstance.CurseForgeFileId;
                _currentModrinthVersionId = modpackInstance.ModrinthVersionId;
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
                savedInstance = configuration.InstanceType == InstanceType.Vanilla
                    ? await instanceService.CreateVanillaInstanceAsync(configuration, cancellationToken)
                    : await instanceService.CreateModLoaderInstanceAsync(
                        configuration,
                        configuration.InstanceType,
                        configuration.ModLoaderVersion
                        ?? throw new InvalidOperationException("A mod loader version is required."),
                        cancellationToken);
                StatusMessage = $"Created {savedInstance.Name}.";

                var createSettings = _settings ?? await settingsService.LoadAsync(cancellationToken);
                if (createSettings.OpenFolderAfterCreate
                    && !string.IsNullOrWhiteSpace(savedInstance.GameDirectory)
                    && Directory.Exists(savedInstance.GameDirectory))
                {
                    OpenPath(savedInstance.GameDirectory);
                }
            }
            else
            {
                savedInstance = await instanceService.UpdateInstanceAsync(_editingInstanceId, configuration, cancellationToken);
                StatusMessage = modpackInstance is not null
                    ? modpackInstance.Type == InstanceType.Modrinth
                        ? $"Updated {savedInstance.Name} to Modrinth version {modpackInstance.ModrinthVersionId}."
                        : $"Updated {savedInstance.Name} to modpack file {modpackInstance.CurseForgeFileId}."
                    : $"Updated {savedInstance.Name}.";
            }

            if (ShouldPrepareModLoaderAfterSave(savedInstance, string.IsNullOrWhiteSpace(_editingInstanceId)))
            {
                StatusMessage = $"Installing {savedInstance.Type} for {savedInstance.Name}. Progress is available on Downloads.";
                var settings = _settings ?? await settingsService.LoadAsync(cancellationToken);
                await modLoaderPreparationService.PrepareModLoaderAsync(savedInstance, settings, cancellationToken);
                StatusMessage = string.IsNullOrWhiteSpace(_editingInstanceId)
                    ? $"Created {savedInstance.Name}."
                    : $"Updated {savedInstance.Name}.";
            }

            ReturnToHome(savedInstance.Id);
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

        ReturnToHome(_editingInstanceId);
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
        ClearError();
        try
        {
            await instanceService.DeleteInstanceAsync(instance.Id);
            StatusMessage = $"Deleted {instance.Name}.";
            ReturnToHome(null);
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
        ClearError();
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

    private async Task ReloadVersionsPreservingSelectionAsync()
    {
        var selectedId = SelectedMinecraftVersion?.Id;
        await LoadVersionsAsync();
        if (!string.IsNullOrWhiteSpace(selectedId))
        {
            SelectedMinecraftVersion = SelectInstanceVersion(selectedId);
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
            EditorTitle = "Create Instance";
            InstanceMetaLabel = "Vanilla · new profile";
            InstanceTypeLabel = "Vanilla";
            SelectedLoaderKindChoice = LoaderKindChoices[0];
            SelectedLoaderVersion = null;
            AvailableLoaderVersions.Clear();
            _storedInstanceType = InstanceType.Vanilla;
            _storedModLoaderVersion = null;
            _storedMinecraftVersion = null;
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
            JvmArguments = settings.DefaultJvmArguments ?? string.Empty;
            ScreenWidth = settings.DefaultScreenWidth > 0 ? settings.DefaultScreenWidth : 1280;
            ScreenHeight = settings.DefaultScreenHeight > 0 ? settings.DefaultScreenHeight : 720;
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

    private Task PopulateEditFormAsync(MinecraftInstance instance)
    {
        if (_settings is null)
        {
            IsEditorReady = false;
            StatusMessage = "Editor settings were not loaded.";
            return Task.CompletedTask;
        }

        _isPopulatingForm = true;
        try
        {
            _editingInstanceId = instance.Id;
            var isModpack = instance.Type is InstanceType.CurseForge or InstanceType.Modrinth;
            _lockedMinecraftVersionId = isModpack ? instance.MinecraftVersion : null;
            _currentModpackFileId = instance.CurseForgeFileId;
            _currentModrinthVersionId = instance.ModrinthVersionId;
            IsModpackInstance = isModpack;
            _storedInstanceType = instance.Type;
            _storedModLoaderVersion = instance.ModLoaderVersion;
            _storedMinecraftVersion = instance.MinecraftVersion;
            if (!isModpack)
            {
                SelectedLoaderKindChoice = ResolveLoaderKindChoice(instance.Type);
                SelectedLoaderVersion = null;
                AvailableLoaderVersions.Clear();
            }

            EditorTitle = instance.Name;
            InstanceMetaLabel = FormatInstanceMeta(instance);
            InstanceTypeLabel = instance.Type switch
            {
                InstanceType.CurseForge => "CurseForge modpack",
                InstanceType.Modrinth => "Modrinth modpack",
                _ => instance.Type.ToString()
            };
            IsMinecraftVersionEditable = !isModpack;
            InstanceName = instance.Name;
            SelectedMinecraftVersion = SelectInstanceVersion(instance.MinecraftVersion);
            MinecraftVersionDisplayLabel = $"Minecraft {instance.MinecraftVersion}";
            GameDirectory = instance.GameDirectory;
            MinimumRamMb = instance.MinimumRamMb > 0 ? instance.MinimumRamMb : _settings.MinimumRamMb;
            MaximumRamMb = instance.MaximumRamMb > 0 ? instance.MaximumRamMb : _settings.MaximumRamMb;
            // Empty means launcher default — do not bake the global path into the form baseline.
            JavaExecutablePath = instance.JavaExecutablePath;
            JvmArguments = instance.JvmArguments;
            ScreenWidth = instance.ScreenWidth > 0 ? instance.ScreenWidth : 1280;
            ScreenHeight = instance.ScreenHeight > 0 ? instance.ScreenHeight : 720;
            var lastPlayed = instance.LastPlayed is null
                ? LocalizationLoader.Get("Editor.NeverLaunched", "Never launched")
                : LocalizationLoader.Format(
                    "Editor.LastPlayedFormat",
                    "Last played {0:MMM d, yyyy}",
                    instance.LastPlayed.Value.ToLocalTime());
            LastPlayedLabel = instance.TotalPlayTimeSeconds > 0
                ? $"{lastPlayed} · {LocalizationLoader.Format("Editor.PlayTimeFormat", "Played {0}", PlayTimeFormatter.Format(instance.TotalPlayTimeSeconds))}"
                : lastPlayed;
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

        _modpackVersionsLoaded = false;
        _loaderVersionsLoaded = false;
        _contentItemsLoaded = false;
        ClearModpackVersions();
        AvailableLoaderVersions.Clear();
        SelectedLoaderVersion = null;
        StatusMessage = $"Editing {instance.Name}.";
        return Task.CompletedTask;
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

        if (instance.Type == InstanceType.Modrinth)
        {
            if (string.IsNullOrWhiteSpace(instance.ModrinthProjectId))
            {
                StatusMessage = "This modpack is missing Modrinth project metadata, so version switching is unavailable.";
                return;
            }

            try
            {
                var versions = await modrinthService.GetModpackVersionsAsync(instance.ModrinthProjectId);
                foreach (var version in versions)
                {
                    AvailableModpackVersions.Add(version);
                }

                SelectedModpackVersion = AvailableModpackVersions
                                             .FirstOrDefault(file => string.Equals(
                                                 file.ModrinthVersionId,
                                                 instance.ModrinthVersionId,
                                                 StringComparison.OrdinalIgnoreCase))
                                         ?? AvailableModpackVersions.FirstOrDefault();
                OnPropertyChanged(nameof(CanChooseModpackVersion));

                if (AvailableModpackVersions.Count == 0)
                {
                    StatusMessage = "No Modrinth versions were returned for this modpack.";
                }
            }
            catch (Exception exception)
            {
                StatusMessage = $"Could not load modpack versions: {exception.Message}";
                ReportError(StatusMessage);
            }

            return;
        }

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

        EnsureDefaultJavaChoices();
        SyncJavaChoice();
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
            StatusMessage = installations.Count == 0
                ? string.IsNullOrWhiteSpace(_settings?.JavaExecutablePath)
                    ? "No Java installations were found. Install a runtime in Settings or browse for a java executable. “Launcher default” cannot launch until a global path is set."
                    : "No local Java installs discovered; this instance can still use the launcher default from Settings."
                : $"Found {installations.Count} Java installation(s).";
            OnPropertyChanged(nameof(JavaPathSummary));
            // Compatibility check is secondary; don't block the Java tab on it.
            _ = RefreshJavaCompatibilityAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not detect Java installations: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    private void EnsureDefaultJavaChoices()
    {
        if (JavaChoices.Count > 0)
        {
            return;
        }

        JavaChoices.Add(new JavaChoice(string.Empty, "Launcher default", "Use the global Java setting"));
        if (!string.IsNullOrWhiteSpace(JavaExecutablePath)
            && !JavaChoices.Any(choice => string.Equals(choice.Path, JavaExecutablePath, StringComparison.OrdinalIgnoreCase)))
        {
            JavaChoices.Add(new JavaChoice(JavaExecutablePath, "Current selection", JavaExecutablePath));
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
                SelectedEditableInstance?.Type
                ?? (IsModpackInstance ? InstanceType.CurseForge : InstanceType.Vanilla),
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
        ClearError();
        StatusMessage = $"Installing Java runtime for Minecraft {versionId}...";
        try
        {
            await javaRuntimeInstaller.InstallRuntimeForVersionAsync(versionId);
            javaService.InvalidateDiscoveryCache();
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

    private async Task LoadSummaryAsync(CancellationToken cancellationToken = default)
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

        // Summary must not share IsContentBusy / content load version with the Mods list scan.
        var loadVersion = ++_summaryLoadVersion;
        try
        {
            // Counts only — full tree size walks make Overview feel stuck on large packs.
            var summary = await instanceContentService.GetSummaryAsync(instance, includeSize: false, cancellationToken);
            if (loadVersion != _summaryLoadVersion)
            {
                return;
            }

            ApplySummary(summary);
            if (!_contentItemsLoaded)
            {
                ContentStatusMessage = $"{summary.EnabledModCount} mods enabled · {summary.DisabledModCount} disabled · {summary.WorldCount} worlds";
            }

            if (InstanceSizeBytes <= 0 && instance.SizeBytes > 0)
            {
                InstanceSizeBytes = instance.SizeBytes;
                OnPropertyChanged(nameof(InstanceSizeLabel));
            }

            IsCalculatingInstanceSize = true;
            OnPropertyChanged(nameof(InstanceSizeLabel));
            _ = LoadInstanceSizeAsync(instance, loadVersion, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Stale or cancelled load.
        }
        catch (Exception exception)
        {
            if (loadVersion != _summaryLoadVersion)
            {
                return;
            }

            if (!_contentItemsLoaded)
            {
                ContentStatusMessage = $"Could not summarize instance content: {exception.Message}";
            }
        }
    }

    private async Task LoadInstanceSizeAsync(
        MinecraftInstance instance,
        int summaryVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            var sized = await instanceContentService.GetSummaryAsync(instance, includeSize: true, cancellationToken);
            if (summaryVersion != _summaryLoadVersion)
            {
                return;
            }

            InstanceSizeBytes = sized.InstanceSizeBytes;
            IsCalculatingInstanceSize = false;
            OnPropertyChanged(nameof(InstanceSizeLabel));
            if (sized.InstanceSizeBytes > 0)
            {
                try
                {
                    await instanceService.SetInstanceSizeAsync(instance.Id, sized.InstanceSizeBytes, cancellationToken);
                }
                catch
                {
                    // Persisting size is best-effort for Home cards.
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (summaryVersion == _summaryLoadVersion)
            {
                IsCalculatingInstanceSize = false;
                OnPropertyChanged(nameof(InstanceSizeLabel));
            }
        }
        catch
        {
            if (summaryVersion == _summaryLoadVersion)
            {
                IsCalculatingInstanceSize = false;
                OnPropertyChanged(nameof(InstanceSizeLabel));
            }
        }
    }

    private async Task LoadSnapshotAsync(
        bool includeSizes,
        bool showErrors = true,
        CancellationToken cancellationToken = default)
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

        var ownsContentOperation = cancellationToken == default;
        if (ownsContentOperation)
        {
            cancellationToken = BeginContentOperation();
        }

        var loadVersion = ++_contentLoadVersion;
        IsContentBusy = true;
        ContentStatusMessage = includeSizes ? "Scanning mods, packs, and worlds..." : "Listing mods and packs...";

        try
        {
            var snapshot = await instanceContentService.GetSnapshotAsync(instance, includeSizes, cancellationToken);
            if (loadVersion != _contentLoadVersion)
            {
                return;
            }

            // Drop busy before binding large collections so the UI can paint.
            IsContentBusy = false;
            ContentStatusMessage = "Updating list...";
            ApplySnapshot(snapshot);
            _contentItemsLoaded = true;
            ContentStatusMessage = $"{snapshot.EnabledModCount} mods enabled · {snapshot.DisabledModCount} disabled · {snapshot.WorldCount} worlds";
        }
        catch (OperationCanceledException)
        {
            // Stale or cancelled load.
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
                if (ownsContentOperation)
                {
                    EndContentOperation();
                }
            }
        }
    }

    private void ApplySummary(InstanceContentSummary summary)
    {
        EnabledModCount = summary.EnabledModCount;
        DisabledModCount = summary.DisabledModCount;
        WorldCount = summary.WorldCount;
        ResourcePackCount = summary.ResourcePackCount;
        ShaderPackCount = summary.ShaderPackCount;
        InstanceSizeBytes = summary.InstanceSizeBytes;
        NotifyContentState();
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
        _contentItemsLoaded = false;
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

    private void BeginLoadOperation()
    {
        _loadCancellationSource?.Cancel();
        _loadCancellationSource?.Dispose();
        _loadCancellationSource = new CancellationTokenSource();
    }

    private CancellationToken BeginContentOperation()
    {
        _contentCancellationSource?.Cancel();
        _contentCancellationSource?.Dispose();
        _contentCancellationSource = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanCancelContent));
        CancelContentCommand.NotifyCanExecuteChanged();
        return _contentCancellationSource.Token;
    }

    private void EndContentOperation()
    {
        _contentCancellationSource?.Dispose();
        _contentCancellationSource = null;
        OnPropertyChanged(nameof(CanCancelContent));
        CancelContentCommand.NotifyCanExecuteChanged();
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
        if (_disposed)
        {
            return;
        }

        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    private bool CanEditFields() => !IsBusy && IsEditorReady;

    private bool CanOpenGameDirectory() => !IsBusy && IsEditorReady && IsEditingExistingInstance;

    private bool CanOpenContentFolder() => CanManageContent() && SelectedEditableInstance is not null;

    private bool CanManageContent() => IsEditingExistingInstance && !IsContentBusy && !IsBusy && IsEditorReady;

    private bool CanImportContentFiles() => CanManageContent() && SelectedEditableInstance is not null;

    private bool CanToggleModBrowser() => CanManageContent() && IsCurseForgeContentBrowserCategory;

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
            // Minecraft version is locked on modpacks. Only require a file selection when the
            // Version tab has loaded versions (switching packs). Java/memory/etc. must still save.
            if (_modpackVersionsLoaded && AvailableModpackVersions.Count > 0 && SelectedModpackVersion is null)
            {
                return false;
            }

            return true;
        }

        return SelectedMinecraftVersion is not null
               && (!RequiresLoaderVersion
                   || SelectedLoaderVersion is not null
                   || !string.IsNullOrWhiteSpace(_storedModLoaderVersion));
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
                          && IsSelectedModpackVersionChanged());

        if (HasUnsavedChanges == changed)
        {
            OnPropertyChanged(nameof(SaveStateLabel));
            return;
        }

        HasUnsavedChanges = changed;
    }

    private MinecraftInstanceConfiguration BuildConfiguration()
    {
        var loaderType = SelectedLoaderKindChoice?.Type ?? InstanceType.Vanilla;
        if (IsModpackInstance)
        {
            loaderType = SelectedEditableInstance?.Type ?? InstanceType.Vanilla;
        }

        var modLoaderVersion = loaderType == InstanceType.Vanilla
            ? null
            : SelectedLoaderVersion?.Name ?? _storedModLoaderVersion;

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
            ScreenHeight = ScreenHeight,
            InstanceType = loaderType,
            ModLoaderVersion = modLoaderVersion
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
               && left.ScreenHeight == right.ScreenHeight
               && left.InstanceType == right.InstanceType
               && string.Equals(left.ModLoaderVersion, right.ModLoaderVersion, StringComparison.OrdinalIgnoreCase);
    }

    private bool ShouldPrepareModLoaderAfterSave(MinecraftInstance savedInstance, bool isCreate)
    {
        if (IsModpackInstance || savedInstance.Type == InstanceType.Vanilla)
        {
            return false;
        }

        if (isCreate)
        {
            return true;
        }

        return _storedInstanceType != savedInstance.Type
               || !string.Equals(_storedModLoaderVersion, savedInstance.ModLoaderVersion, StringComparison.OrdinalIgnoreCase)
               || !string.Equals(_storedMinecraftVersion, savedInstance.MinecraftVersion, StringComparison.Ordinal);
    }

    private async Task LoadLoaderVersionsAsync(CancellationToken cancellationToken)
    {
        AvailableLoaderVersions.Clear();
        SelectedLoaderVersion = null;
        OnPropertyChanged(nameof(CanChooseLoaderVersion));
        OnPropertyChanged(nameof(RequiresLoaderVersion));

        if (!IsLoaderEditable || SelectedLoaderKindChoice?.Type is null or InstanceType.Vanilla)
        {
            return;
        }

        var minecraftVersion = _lockedMinecraftVersionId ?? SelectedMinecraftVersion?.Id;
        if (string.IsNullOrWhiteSpace(minecraftVersion))
        {
            return;
        }

        var loaderType = MapLoaderKindToModLoaderType(SelectedLoaderKindChoice.Type);
        try
        {
            var indexes = await curseForgeService.GetMinecraftModLoadersAsync(
                minecraftVersion,
                includeAll: true,
                cancellationToken);
            foreach (var index in indexes
                         .Where(candidate => candidate.Type == loaderType)
                         .OrderByDescending(candidate => candidate.Recommended)
                         .ThenByDescending(candidate => candidate.Latest)
                         .ThenByDescending(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase))
            {
                AvailableLoaderVersions.Add(index);
            }

            SelectedLoaderVersion = SelectLoaderVersion(AvailableLoaderVersions, _storedModLoaderVersion);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not load mod loader versions: {exception.Message}";
            ReportError(StatusMessage);
        }

        OnPropertyChanged(nameof(CanChooseLoaderVersion));
        SaveCommand.NotifyCanExecuteChanged();
    }

    private static MinecraftModLoaderType MapLoaderKindToModLoaderType(InstanceType loaderType) => loaderType switch
    {
        InstanceType.Forge => MinecraftModLoaderType.Forge,
        InstanceType.NeoForge => MinecraftModLoaderType.NeoForge,
        InstanceType.Fabric => MinecraftModLoaderType.Fabric,
        InstanceType.Quilt => MinecraftModLoaderType.Quilt,
        _ => MinecraftModLoaderType.Any
    };

    private static LoaderKindChoice ResolveLoaderKindChoice(InstanceType instanceType) =>
        instanceType switch
        {
            InstanceType.Forge => new LoaderKindChoice(InstanceType.Forge, "Forge"),
            InstanceType.NeoForge => new LoaderKindChoice(InstanceType.NeoForge, "NeoForge"),
            InstanceType.Fabric => new LoaderKindChoice(InstanceType.Fabric, "Fabric"),
            InstanceType.Quilt => new LoaderKindChoice(InstanceType.Quilt, "Quilt"),
            _ => new LoaderKindChoice(InstanceType.Vanilla, "Vanilla")
        };

    private static MinecraftModLoaderIndex? SelectLoaderVersion(
        IEnumerable<MinecraftModLoaderIndex> versions,
        string? storedModLoaderVersion)
    {
        var materialized = versions.ToList();
        if (materialized.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(storedModLoaderVersion))
        {
            var exact = materialized.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, storedModLoaderVersion, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            var partial = materialized.FirstOrDefault(candidate =>
                candidate.Name.Contains(storedModLoaderVersion, StringComparison.OrdinalIgnoreCase)
                || storedModLoaderVersion.Contains(candidate.Name, StringComparison.OrdinalIgnoreCase));
            if (partial is not null)
            {
                return partial;
            }
        }

        return materialized.FirstOrDefault(candidate => candidate.Recommended)
               ?? materialized.FirstOrDefault(candidate => candidate.Latest)
               ?? materialized[0];
    }

    private static string DefaultInstanceNameForLoader(InstanceType loaderType) => loaderType switch
    {
        InstanceType.Forge => "New Forge Instance",
        InstanceType.NeoForge => "New NeoForge Instance",
        InstanceType.Fabric => "New Fabric Instance",
        InstanceType.Quilt => "New Quilt Instance",
        _ => "New Vanilla Instance"
    };

    private void UpdateInstanceMetaFromForm()
    {
        if (IsModpackInstance)
        {
            return;
        }

        var loaderType = SelectedLoaderKindChoice?.Type ?? InstanceType.Vanilla;
        InstanceTypeLabel = loaderType.ToString();
        var loaderLabel = loaderType == InstanceType.Vanilla
            ? "Vanilla profile"
            : SelectedLoaderVersion?.Name ?? _storedModLoaderVersion ?? "Select loader version";
        var minecraftVersion = _lockedMinecraftVersionId ?? SelectedMinecraftVersion?.Id ?? "unknown";
        InstanceMetaLabel = $"{loaderType} instance · {loaderLabel} · Minecraft {minecraftVersion}";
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

    private void ReturnToHome(string? selectedInstanceId)
    {
        if (!string.IsNullOrWhiteSpace(PendingReturnInstanceId))
        {
            var detailId = PendingReturnInstanceId;
            PendingReturnInstanceId = null;
            navigationService.NavigateTo<InstanceDetailViewModel>(viewModel => viewModel.OpenForInstance(detailId));
            return;
        }

        navigationService.NavigateTo<HomeViewModel>(viewModel =>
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
        if (value == InstanceContentCategory.Worlds)
        {
            IsModBrowserVisible = false;
        }

        OnPropertyChanged(nameof(IsModsCategory));
        OnPropertyChanged(nameof(IsResourcePacksCategory));
        OnPropertyChanged(nameof(IsShaderPacksCategory));
        OnPropertyChanged(nameof(IsWorldsCategory));
        OnPropertyChanged(nameof(IsCurseForgeContentBrowserCategory));
        OnPropertyChanged(nameof(BrowseCurseForgeButtonLabel));
        OnPropertyChanged(nameof(CurseForgeBrowserTitle));
        OnPropertyChanged(nameof(ContentBrowserSubtitle));
        OnPropertyChanged(nameof(CurseForgeSearchPlaceholder));
        OnPropertyChanged(nameof(InstallCurseForgeSelectionLabel));
        OnPropertyChanged(nameof(IsContentCategoryEmpty));
        OnPropertyChanged(nameof(ContentCategoryTitle));
        OnPropertyChanged(nameof(ContentEmptyMessage));
        OpenContentFolderCommand.NotifyCanExecuteChanged();
        AddContentFilesCommand.NotifyCanExecuteChanged();
        ImportContentFilesCommand.NotifyCanExecuteChanged();
        ToggleModBrowserCommand.NotifyCanExecuteChanged();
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
        OnPropertyChanged(nameof(CanCancelContent));
        CancelContentCommand.NotifyCanExecuteChanged();
        ToggleContentItemCommand.NotifyCanExecuteChanged();
        DeleteContentItemCommand.NotifyCanExecuteChanged();
        RevealContentItemCommand.NotifyCanExecuteChanged();
        OpenContentFolderCommand.NotifyCanExecuteChanged();
        RefreshContentCommand.NotifyCanExecuteChanged();
        AddContentFilesCommand.NotifyCanExecuteChanged();
        ImportContentFilesCommand.NotifyCanExecuteChanged();
        ToggleModBrowserCommand.NotifyCanExecuteChanged();
        SearchModsCommand.NotifyCanExecuteChanged();
        InstallSelectedModCommand.NotifyCanExecuteChanged();
    }

    partial void OnInstanceNameChanged(string value)
    {
        EditorTitle = string.IsNullOrWhiteSpace(value)
            ? IsCreateMode ? "Create Instance" : "Instance"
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

        if (IsLoaderEditable && _loaderVersionsLoaded)
        {
            _ = ReloadLoaderVersionsPreservingSelectionAsync();
        }

        UpdateInstanceMetaFromForm();
        SaveCommand.NotifyCanExecuteChanged();
        RefreshDirtyState();
    }

    partial void OnSelectedLoaderKindChoiceChanged(LoaderKindChoice? value)
    {
        OnPropertyChanged(nameof(RequiresLoaderVersion));
        OnPropertyChanged(nameof(IsLoaderEditable));
        OnPropertyChanged(nameof(CanChooseLoaderVersion));

        if (_isPopulatingForm)
        {
            return;
        }

        if (IsCreateMode
            && (InstanceName.StartsWith("New ", StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(InstanceName)))
        {
            InstanceName = DefaultInstanceNameForLoader(value?.Type ?? InstanceType.Vanilla);
        }

        UpdateInstanceMetaFromForm();
        _loaderVersionsLoaded = false;
        AvailableLoaderVersions.Clear();
        SelectedLoaderVersion = null;

        if (SelectedSection == InstanceEditorSection.Version && IsLoaderEditable)
        {
            _ = LoadLoaderVersionsAsync(CancellationToken.None);
            _loaderVersionsLoaded = true;
        }

        SaveCommand.NotifyCanExecuteChanged();
        RefreshDirtyState();
    }

    partial void OnSelectedLoaderVersionChanged(MinecraftModLoaderIndex? value)
    {
        UpdateInstanceMetaFromForm();
        SaveCommand.NotifyCanExecuteChanged();
        RefreshDirtyState();
    }

    private async Task ReloadLoaderVersionsPreservingSelectionAsync()
    {
        var selectedName = SelectedLoaderVersion?.Name ?? _storedModLoaderVersion;
        _loaderVersionsLoaded = false;
        await LoadLoaderVersionsAsync(CancellationToken.None);
        _loaderVersionsLoaded = true;
        if (!string.IsNullOrWhiteSpace(selectedName))
        {
            SelectedLoaderVersion = SelectLoaderVersion(AvailableLoaderVersions, selectedName);
        }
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
        OnPropertyChanged(nameof(JavaPathSummary));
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

        BeginLoadOperation();
        var cancellationToken = _loadCancellationSource!.Token;

        IsBusy = true;
        IsEditorReady = true;
        SelectedSection = InstanceEditorSection.Overview;
        _contentItemsLoaded = false;
        _modpackVersionsLoaded = false;
        _javaChoicesLoaded = false;
        StatusMessage = $"Switching to {instance.Name}...";

        try
        {
            await PopulateEditFormAsync(instance);
            cancellationToken.ThrowIfCancellationRequested();
            IsBusy = false;
            await LoadSummaryAsync(cancellationToken);
            if (!IsMinecraftVersionLocked)
            {
                await ReloadVersionsPreservingSelectionAsync();
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Instance switch cancelled.";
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
        var kind = instance.Type switch
        {
            InstanceType.CurseForge => "CurseForge modpack",
            InstanceType.Modrinth => "Modrinth modpack",
            _ => $"{instance.Type} instance"
        };
        var loader = string.IsNullOrWhiteSpace(instance.ModLoaderVersion)
            ? instance.Type is InstanceType.CurseForge or InstanceType.Modrinth
                ? "Modpack profile"
                : "Vanilla profile"
            : instance.ModLoaderVersion;
        return $"{kind} · {loader} · Minecraft {instance.MinecraftVersion}";
    }

    private bool IsSelectedModpackVersionChanged()
    {
        if (SelectedModpackVersion is null)
        {
            return false;
        }

        return SelectedEditableInstance?.Type == InstanceType.Modrinth
            ? !string.Equals(
                SelectedModpackVersion.ModrinthVersionId,
                _currentModrinthVersionId,
                StringComparison.OrdinalIgnoreCase)
            : SelectedModpackVersion.FileId != _currentModpackFileId;
    }

    partial void OnSelectedModProviderChanged(string value)
    {
        OnPropertyChanged(nameof(IsCurseForgeModProvider));
        OnPropertyChanged(nameof(CurseForgeBrowserTitle));
        OnPropertyChanged(nameof(ContentBrowserSubtitle));
        OnPropertyChanged(nameof(CurseForgeSearchPlaceholder));
        ModSearchResults.Clear();
        ModFiles.Clear();
        SelectedContentMod = null;
        SelectedModFile = null;
        OnPropertyChanged(nameof(HasModFiles));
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

    private static int GetCurseForgeClassId(InstanceContentCategory category) => category switch
    {
        InstanceContentCategory.ResourcePacks => 12,
        InstanceContentCategory.ShaderPacks => 6552,
        _ => 6
    };

    private static string MapModrinthProjectType(InstanceContentCategory category) => category switch
    {
        InstanceContentCategory.ResourcePacks => "resourcepack",
        InstanceContentCategory.ShaderPacks => "shader",
        _ => "mod"
    };

    private static string? ResolveCurseForgeModLoader(MinecraftInstance instance) => ResolveInstanceModLoader(instance);

    private static string? ResolveInstanceModLoader(MinecraftInstance instance) => instance.Type switch
    {
        InstanceType.Forge => "forge",
        InstanceType.NeoForge => "neoforge",
        InstanceType.Fabric => "fabric",
        InstanceType.Quilt => "quilt",
        InstanceType.CurseForge or InstanceType.Modrinth when !string.IsNullOrWhiteSpace(instance.ModLoaderVersion) =>
            instance.ModLoaderVersion.Contains("fabric", StringComparison.OrdinalIgnoreCase) ? "fabric"
            : instance.ModLoaderVersion.Contains("quilt", StringComparison.OrdinalIgnoreCase) ? "quilt"
            : instance.ModLoaderVersion.Contains("neo", StringComparison.OrdinalIgnoreCase) ? "neoforge"
            : "forge",
        _ => null
    };

    private static IReadOnlyList<FilePickerTypeFilter> GetContentImportFilters(InstanceContentCategory category) =>
        category switch
        {
            InstanceContentCategory.Mods =>
            [
                new FilePickerTypeFilter("Minecraft mods", [".jar"])
            ],
            InstanceContentCategory.ResourcePacks =>
            [
                new FilePickerTypeFilter("Resource packs", [".zip"])
            ],
            InstanceContentCategory.ShaderPacks =>
            [
                new FilePickerTypeFilter("Shader packs", [".zip"])
            ],
            InstanceContentCategory.Worlds => [],
            _ => []
        };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _loadCancellationSource?.Cancel();
        _loadCancellationSource?.Dispose();
        _loadCancellationSource = null;
        // Keep repair/update running after navigate-away; cancel from Downloads.
        // EndMaintenanceOperation disposes the CTS when the task finishes.
        _contentCancellationSource?.Cancel();
        _contentCancellationSource?.Dispose();
        _contentCancellationSource = null;
    }
}
