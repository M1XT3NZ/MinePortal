using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class PlayViewModel(
    IInstanceService instanceService,
    ILauncherService launcherService,
    ISettingsService settingsService,
    ILaunchLogService launchLogService,
    IJavaRuntimeInstaller javaRuntimeInstaller) : PageViewModelBase("Play"), IInitializableViewModel
{
    [ObservableProperty]
    private MinecraftInstance? _selectedInstance;

    [ObservableProperty]
    private string _launchOptions = "-Xmx6G -XX:+UseG1GC";

    [ObservableProperty]
    private string _gameStatus = "Select an instance to play.";

    [ObservableProperty]
    private bool _hasCrashReport;

    [ObservableProperty]
    private string _crashTitle = "Minecraft closed unexpectedly.";

    [ObservableProperty]
    private string _crashMessage = "Open the launch log or copy the likely error section for troubleshooting.";

    [ObservableProperty]
    private string _crashLogPath = "No launch log yet.";

    [ObservableProperty]
    private bool _canInstallCompatibleJava;

    [ObservableProperty]
    private string? _compatibleJavaVersionId;

    private bool _isSubscribedToLaunchEvents;

    public ObservableCollection<MinecraftInstance> Instances { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        SubscribeToLaunchEvents();
        Instances.Clear();
        foreach (var instance in await instanceService.GetInstancesAsync())
        {
            Instances.Add(instance);
        }

        SelectedInstance = Instances.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task LaunchAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            HasCrashReport = false;
            CanInstallCompatibleJava = false;
            CompatibleJavaVersionId = null;
            CrashLogPath = "No launch log yet.";
            GameStatus = $"Preparing {SelectedInstance.Name}...";
            await launcherService.LaunchAsync(SelectedInstance, await settingsService.LoadAsync());
            GameStatus = $"{SelectedInstance.Name} process started.";
        }
        catch (JavaCompatibilityException exception)
        {
            GameStatus = exception.Message;
            ReportError(GameStatus);
            CrashTitle = "Java compatibility";
            CrashMessage = exception.Message;
            HasCrashReport = true;
            CanInstallCompatibleJava = !string.IsNullOrWhiteSpace(exception.MinecraftVersionId);
            CompatibleJavaVersionId = exception.MinecraftVersionId;
        }
        catch (Exception exception)
        {
            GameStatus = $"Launch failed: {exception.Message}";
            ReportError(GameStatus);
            CrashTitle = "Launch failed.";
            CrashMessage = exception.Message;
            await RefreshCrashLogAsync(SelectedInstance);
            HasCrashReport = true;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallCompatibleJavaRuntime))]
    private async Task InstallCompatibleJavaAsync()
    {
        if (string.IsNullOrWhiteSpace(CompatibleJavaVersionId))
        {
            return;
        }

        try
        {
            GameStatus = $"Installing Java runtime for Minecraft {CompatibleJavaVersionId}...";
            await javaRuntimeInstaller.InstallRuntimeForVersionAsync(CompatibleJavaVersionId);
            CanInstallCompatibleJava = false;
            GameStatus = $"Java runtime for Minecraft {CompatibleJavaVersionId} installed. Try launching again.";
        }
        catch (Exception exception)
        {
            GameStatus = $"Java install failed: {exception.Message}";
            ReportError(GameStatus);
        }
    }

    private bool CanInstallCompatibleJavaRuntime() => CanInstallCompatibleJava;

    partial void OnCanInstallCompatibleJavaChanged(bool value) =>
        InstallCompatibleJavaCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task OpenLatestLogAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            await launchLogService.OpenLatestLogAsync(SelectedInstance);
            GameStatus = $"Opened latest launch log for {SelectedInstance.Name}.";
        }
        catch (Exception exception)
        {
            GameStatus = $"Could not open launch log: {exception.Message}";
            ReportError(GameStatus);
        }
    }

    [RelayCommand(CanExecute = nameof(CanLaunch))]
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
                GameStatus = $"No launch log exists for {SelectedInstance.Name}.";
                return;
            }

            await launchLogService.CopyTextAsync(text);
            GameStatus = "Copied likely launch error.";
        }
        catch (Exception exception)
        {
            GameStatus = $"Could not copy launch error: {exception.Message}";
            ReportError(GameStatus);
        }
    }

    private bool CanLaunch()
    {
        return SelectedInstance is not null;
    }

    partial void OnSelectedInstanceChanged(MinecraftInstance? value)
    {
        GameStatus = value is null ? "Select an instance to play." : $"{value.Name} selected.";
        HasCrashReport = false;
        CrashLogPath = "No launch log yet.";
        LaunchCommand.NotifyCanExecuteChanged();
        OpenLatestLogCommand.NotifyCanExecuteChanged();
        CopyLikelyErrorCommand.NotifyCanExecuteChanged();
    }

    private void SubscribeToLaunchEvents()
    {
        if (_isSubscribedToLaunchEvents)
        {
            return;
        }

        launcherService.LaunchProcessExited += OnLaunchProcessExited;
        _isSubscribedToLaunchEvents = true;
    }

    private void OnLaunchProcessExited(object? sender, LaunchProcessResult result)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (SelectedInstance?.Id != result.InstanceId)
            {
                return;
            }

            CrashLogPath = result.LogPath;
            if (result.ExitCode == 0)
            {
                HasCrashReport = false;
                GameStatus = $"{result.InstanceName} closed.";
                return;
            }

            CrashTitle = $"{result.InstanceName} crashed.";
            CrashMessage = $"Minecraft exited with code {result.ExitCode}.";
            HasCrashReport = true;
            GameStatus = CrashMessage;
        });
    }

    private async Task RefreshCrashLogAsync(MinecraftInstance? instance)
    {
        if (instance is null)
        {
            CrashLogPath = "No launch log yet.";
            return;
        }

        var log = await launchLogService.GetLatestLogAsync(instance);
        CrashLogPath = log?.Path ?? "No launch log yet.";
    }
}
