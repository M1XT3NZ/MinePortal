using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class AccountsViewModel : PageViewModelBase, IInitializableViewModel
{
    private readonly IAuthenticationService _authenticationService;

    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private string _statusMessage = "Connect a Microsoft account to launch Minecraft.";

    public AccountsViewModel(IAuthenticationService authenticationService)
        : base("Accounts")
    {
        _authenticationService = authenticationService;
        _authenticationService.AuthenticationStatusChanged += (_, message) => SetStatusMessage(message);
    }

    public string Username => CurrentAccount?.Username ?? "No account connected";

    public string Email => CurrentAccount?.Email ?? "Sign in with Microsoft";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        try
        {
            StatusMessage = "Starting Microsoft login...";
            CurrentAccount = await _authenticationService.LoginWithMicrosoftAsync();
            StatusMessage = $"Signed in as {CurrentAccount.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Microsoft login failed: {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(HasAccount))]
    private async Task LogoutAsync()
    {
        await _authenticationService.LogoutAsync();
        CurrentAccount = null;
        StatusMessage = "Signed out.";
    }

    [RelayCommand(CanExecute = nameof(HasAccount))]
    private async Task SwitchAccountAsync()
    {
        try
        {
            StatusMessage = "Starting Microsoft login...";
            CurrentAccount = await _authenticationService.LoginWithMicrosoftAsync();
            StatusMessage = $"Switched to {CurrentAccount.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Account switch failed: {exception.Message}";
        }
    }

    private bool HasAccount()
    {
        return CurrentAccount is not null;
    }

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(Username));
        OnPropertyChanged(nameof(Email));
        LogoutCommand.NotifyCanExecuteChanged();
        SwitchAccountCommand.NotifyCanExecuteChanged();
    }

    private void SetStatusMessage(string message)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            StatusMessage = message;
            return;
        }

        Dispatcher.UIThread.Post(() => StatusMessage = message);
    }
}
