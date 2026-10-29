using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class InstancesViewModel(
    IInstanceService instanceService,
    IInstanceImportExportService importExportService,
    IFilePickerService filePickerService,
    ICurseForgeService curseForgeService,
    IModLoaderPreparationService modLoaderPreparationService,
    ISettingsService settingsService,
    IConfirmationDialogService confirmationDialogService,
    INavigationService navigationService) : PageViewModelBase("Library"), IInitializableViewModel
{
    private CancellationTokenSource? _maintenanceCancellationSource;

    [ObservableProperty]
    private MinecraftInstance? _selectedInstance;

    [ObservableProperty]
    private string _statusMessage = "Manage installed Minecraft instances.";

    [ObservableProperty]
    private bool _isBusy;

    public string? PendingSelectedInstanceId { get; set; }

    public bool PendingRepairOnInitialize { get; set; }

    public ObservableCollection<MinecraftInstance> Instances { get; } = [];

    public bool HasInstances => Instances.Count > 0;

    public bool HasSelectedInstance => SelectedInstance is not null;

    public bool ShowEmptyInstances => !IsBusy && !HasInstances;

    public string InstanceCountLabel => Instances.Count == 1
        ? "1 instance"
        : $"{Instances.Count} instances";

    public string SelectedInstanceHeader => SelectedInstance?.Name ?? "No instance selected";

    public string SelectedInstanceVersionLabel => SelectedInstance is null
        ? "Select an instance to manage it."
        : SelectedInstance.HasUpdate
            ? $"Minecraft {SelectedInstance.MinecraftVersion} · update available"
            : $"Minecraft {SelectedInstance.MinecraftVersion}";

    public string SelectedInstanceLoaderLabel => SelectedInstance is null
        ? string.Empty
        : string.IsNullOrWhiteSpace(SelectedInstance.ModLoaderVersion)
            ? SelectedInstance.Type.ToString()
            : $"{SelectedInstance.Type} · {SelectedInstance.ModLoaderVersion}";

    public bool CanCancelMaintenance => IsBusy
                                        && _maintenanceCancellationSource is { IsCancellationRequested: false };

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsBusy = true;
        StatusMessage = "Loading instances...";

        var selectedInstanceId = PendingSelectedInstanceId;
        PendingSelectedInstanceId = null;

        try
        {
            await RefreshAsync(selectedInstanceId);
            StatusMessage = "Manage installed Minecraft instances.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not load instances: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }

        if (PendingRepairOnInitialize && SelectedInstance is { Type: InstanceType.CurseForge })
        {
            PendingRepairOnInitialize = false;
            await RepairAsync();
            return;
        }

        PendingRepairOnInitialize = false;
    }

    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private void Create()
    {
        navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForCreate());
    }

    [RelayCommand(CanExecute = nameof(CanRunLibraryAction))]
    private async Task ImportAsync()
    {
        try
        {
            var archivePath = await filePickerService.PickOpenFileAsync(
                "Import MinePortal instance",
                [new FilePickerTypeFilter("MinePortal instance", ["*.mineportal.zip", "*.zip"])]);
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                return;
            }

            IsBusy = true;
            StatusMessage = "Importing instance archive...";
            var imported = await importExportService.ImportAsync(archivePath);
            StatusMessage = $"Imported {imported.Name}.";
            await RefreshAsync(imported.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Import failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedInstance))]
    private async Task ExportAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            var safeName = string.Concat(SelectedInstance.Name.Select(ch =>
                Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            var destinationPath = await filePickerService.PickSaveFileAsync(
                "Export MinePortal instance",
                [new FilePickerTypeFilter("MinePortal instance", ["*.mineportal.zip"])],
                $"{safeName}.mineportal.zip");
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                return;
            }

            if (!destinationPath.EndsWith(".mineportal.zip", StringComparison.OrdinalIgnoreCase)
                && !destinationPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                destinationPath += ".mineportal.zip";
            }

            IsBusy = true;
            StatusMessage = $"Exporting {SelectedInstance.Name}...";
            await importExportService.ExportAsync(SelectedInstance, destinationPath);
            StatusMessage = $"Exported {SelectedInstance.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Export failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRunLibraryAction() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanEditSelectedInstance))]
    private void Edit()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForEdit(SelectedInstance.Id));
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedInstance))]
    private async Task DeleteAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        var deletedName = SelectedInstance.Name;

        try
        {
            if (!await confirmationDialogService.ConfirmInstanceDeletionAsync(deletedName))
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
            await instanceService.DeleteInstanceAsync(SelectedInstance.Id);
            StatusMessage = $"Deleted {deletedName}.";
            await RefreshAsync();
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

    [RelayCommand(CanExecute = nameof(CanEditSelectedInstance))]
    private async Task DuplicateAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        IsBusy = true;

        try
        {
            var duplicated = await instanceService.DuplicateInstanceAsync(SelectedInstance.Id);
            StatusMessage = $"Duplicated {SelectedInstance.Name}.";
            await RefreshAsync(duplicated.Id);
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

    [RelayCommand(CanExecute = nameof(HasSelectedCurseForgeInstance))]
    private async Task CheckUpdatesAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        try
        {
            StatusMessage = $"Checking updates for {SelectedInstance.Name}...";
            var updated = await curseForgeService.CheckForUpdatesAsync(SelectedInstance, cancellationToken);
            StatusMessage = updated.HasUpdate
                ? $"{updated.Name} has an available CurseForge update."
                : $"{updated.Name} is up to date.";
            await RefreshAsync(updated.Id, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Update check cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update check failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenanceOperation();
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedCurseForgeInstanceWithUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        try
        {
            StatusMessage = $"Installing update for {SelectedInstance.Name}. Progress is available on Downloads.";
            var updated = await curseForgeService.InstallUpdateAsync(SelectedInstance, cancellationToken);
            StatusMessage = $"{updated.Name} updated to CurseForge file {updated.CurseForgeFileId}.";
            await RefreshAsync(updated.Id, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Update installation cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update install failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenanceOperation();
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedCurseForgeInstance))]
    private async Task RepairAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        try
        {
            StatusMessage = $"Repairing {SelectedInstance.Name}. Progress is available on Downloads.";
            var repaired = await curseForgeService.RepairInstanceAsync(SelectedInstance, cancellationToken);
            var settings = await settingsService.LoadAsync(cancellationToken);
            await modLoaderPreparationService.PrepareModLoaderAsync(repaired, settings, cancellationToken);
            StatusMessage = $"{repaired.Name} repair completed. Loader artifacts are ready.";
            await RefreshAsync(repaired.Id, cancellationToken);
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

    private async Task RefreshAsync(
        string? selectedInstanceId = null,
        CancellationToken cancellationToken = default)
    {
        Instances.Clear();
        foreach (var instance in await instanceService.GetInstancesAsync(cancellationToken))
        {
            Instances.Add(instance);
        }

        SelectedInstance = string.IsNullOrWhiteSpace(selectedInstanceId)
            ? Instances.FirstOrDefault()
            : Instances.FirstOrDefault(instance => instance.Id == selectedInstanceId) ?? Instances.FirstOrDefault();

        NotifyInstancesState();
    }

    private bool CanOpenEditor()
    {
        return !IsBusy;
    }

    private bool CanEditSelectedInstance()
    {
        return SelectedInstance is not null && !IsBusy;
    }

    private bool HasSelectedCurseForgeInstance()
    {
        return SelectedInstance is { Type: InstanceType.CurseForge } && !IsBusy;
    }

    private bool HasSelectedCurseForgeInstanceWithUpdate()
    {
        return SelectedInstance is { Type: InstanceType.CurseForge, HasUpdate: true } && !IsBusy;
    }

    partial void OnSelectedInstanceChanged(MinecraftInstance? value)
    {
        OnPropertyChanged(nameof(HasSelectedInstance));
        OnPropertyChanged(nameof(SelectedInstanceHeader));
        OnPropertyChanged(nameof(SelectedInstanceVersionLabel));
        OnPropertyChanged(nameof(SelectedInstanceLoaderLabel));
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        InstallUpdateCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyInstances));
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CreateCommand.NotifyCanExecuteChanged();
        ImportCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        InstallUpdateCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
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
    }

    private void NotifyInstancesState()
    {
        OnPropertyChanged(nameof(HasInstances));
        OnPropertyChanged(nameof(ShowEmptyInstances));
        OnPropertyChanged(nameof(InstanceCountLabel));
    }
}
