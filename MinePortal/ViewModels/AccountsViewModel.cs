using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class AccountsViewModel(IAuthenticationService authenticationService) : PageViewModelBase("Accounts"), IInitializableViewModel
{
    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private string _statusMessage = "Connect a Microsoft account to launch Minecraft.";

    public string Username => CurrentAccount?.Username ?? "No account connected";

    public string Email => CurrentAccount?.Email ?? "Sign in with Microsoft";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        CurrentAccount = await authenticationService.GetCurrentAccountAsync();
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        CurrentAccount = await authenticationService.LoginWithMicrosoftAsync();
        StatusMessage = $"Signed in as {CurrentAccount.Username}.";
    }

    [RelayCommand(CanExecute = nameof(HasAccount))]
    private async Task LogoutAsync()
    {
        await authenticationService.LogoutAsync();
        CurrentAccount = null;
        StatusMessage = "Signed out.";
    }

    [RelayCommand(CanExecute = nameof(HasAccount))]
    private async Task SwitchAccountAsync()
    {
        CurrentAccount = await authenticationService.LoginWithMicrosoftAsync();
        StatusMessage = $"Switched to {CurrentAccount.Username}.";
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
}
