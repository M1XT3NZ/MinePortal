using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public sealed partial class AccountsViewModel : PageViewModelBase, IInitializableViewModel
{
    private readonly IAuthenticationService _authenticationService;
    private readonly IRemoteImageService _remoteImageService;
    private int _minecraftHeadLoadVersion;

    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private string _statusMessage = LocalizationLoader.Get(
        "Accounts.StatusDefault",
        "Connect a Microsoft account to launch Minecraft.");

    [ObservableProperty]
    private bool _isBusy;

    public ObservableCollection<Account> Accounts { get; } = [];

    public bool HasAccounts => Accounts.Count > 0;

    public bool ShowSavedAccountsList => Accounts.Count > 1;

    [ObservableProperty]
    private bool _isLoadingMinecraftHead;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMinecraftHead))]
    private IImage? _minecraftHead;

    public AccountsViewModel(
        IAuthenticationService authenticationService,
        IRemoteImageService remoteImageService)
        : base("Account")
    {
        _authenticationService = authenticationService;
        _remoteImageService = remoteImageService;
        _authenticationService.AuthenticationStatusChanged += (_, message) => SetStatusMessage(message);
        LocalizationLoader.LanguageChanged += OnLanguageChanged;
        RefreshLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedChrome();

    private void RefreshLocalizedChrome()
    {
        OnPropertyChanged(nameof(Username));
        OnPropertyChanged(nameof(AccountStateLabel));
        OnPropertyChanged(nameof(AccountSummary));
        OnPropertyChanged(nameof(PrimaryActionLabel));
    }

    public string Username => CurrentAccount?.Username
        ?? LocalizationLoader.Get("Accounts.NotSignedIn", "Not signed in");

    public string AvatarInitials => CreateInitials(Username);

    public bool HasAccount => CurrentAccount is not null;

    public bool HasMinecraftHead => MinecraftHead is not null;

    public bool NeedsReauthentication => CurrentAccount?.NeedsReauthentication == true
                                         || (CurrentAccount is not null
                                             && string.IsNullOrWhiteSpace(CurrentAccount.MinecraftAccessToken));

    public string AccountStateLabel => NeedsReauthentication
        ? LocalizationLoader.Get("Accounts.SessionExpired", "Session expired")
        : LocalizationLoader.Get("Accounts.ReadyForOnline", "Ready for online launches");

    public string AccountSummary =>
        LocalizationLoader.Get(
            "Accounts.ReauthSummary",
            "Sign in again before launching online. Your saved profile is still here.");

    public string PrimaryActionLabel => NeedsReauthentication
        ? LocalizationLoader.Get("Accounts.SignInAgain", "Sign in again")
        : LocalizationLoader.Get("Accounts.RefreshLogin", "Refresh login");

    [RelayCommand]
    private void OpenSupport()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Constants.SupportUrl) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open Support: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsBusy = true;
        StatusMessage = LocalizationLoader.Get(
            "Accounts.CheckingSaved",
            "Checking for a saved Microsoft account...");

        try
        {
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
            await RefreshAccountsAsync();
            StatusMessage = CurrentAccount is null
                ? LocalizationLoader.Get("Accounts.NoAccountConnected", "No Microsoft account is connected.")
                : NeedsReauthentication
                    ? LocalizationLoader.Format(
                        "Accounts.SavedNeedsSignIn",
                        "Saved account {0} needs sign-in again.",
                        CurrentAccount.Username)
                    : LocalizationLoader.Format(
                        "Accounts.SignedInAs",
                        "Signed in as {0}.",
                        CurrentAccount.Username);
        }
        catch (Exception exception)
        {
            CurrentAccount = null;
            Accounts.Clear();
            StatusMessage = $"Account restore failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartLogin))]
    private async Task LoginAsync()
    {
        IsBusy = true;

        try
        {
            StatusMessage = "Starting Microsoft login...";
            CurrentAccount = await _authenticationService.LoginWithMicrosoftAsync();
            await RefreshAccountsAsync();
            StatusMessage = LocalizationLoader.Format(
                "Accounts.SignedInAs",
                "Signed in as {0}.",
                CurrentAccount.Username);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Microsoft login failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageAccount))]
    private async Task LogoutAsync()
    {
        IsBusy = true;

        try
        {
            await _authenticationService.LogoutAsync();
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
            await RefreshAccountsAsync();
            StatusMessage = CurrentAccount is null ? "Signed out." : $"Active account is now {CurrentAccount.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Logout failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageAccount))]
    private async Task SwitchAccountAsync()
    {
        IsBusy = true;

        try
        {
            StatusMessage = "Starting Microsoft login...";
            CurrentAccount = await _authenticationService.LoginWithMicrosoftAsync();
            await RefreshAccountsAsync();
            StatusMessage = $"Added and switched to {CurrentAccount.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Account switch failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageAccount))]
    private async Task SetActiveAccountAsync(Account? account)
    {
        if (account is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _authenticationService.SetActiveAccountAsync(account.Id);
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync() ?? account with { IsActive = true };
            await RefreshAccountsAsync();
            StatusMessage = $"Active account set to {account.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not switch account: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanManageAccount))]
    private async Task RemoveAccountAsync(Account? account)
    {
        if (account is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _authenticationService.RemoveAccountAsync(account.Id);
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
            await RefreshAccountsAsync();
            StatusMessage = $"Removed {account.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not remove account: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshAccountsAsync()
    {
        Accounts.Clear();
        foreach (var account in await _authenticationService.GetAccountsAsync())
        {
            Accounts.Add(account);
        }

        OnPropertyChanged(nameof(HasAccounts));
        OnPropertyChanged(nameof(ShowSavedAccountsList));
    }

    private bool CanStartLogin()
    {
        return !IsBusy;
    }

    private bool CanManageAccount()
    {
        return HasAccount && !IsBusy;
    }

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(Username));
        OnPropertyChanged(nameof(AvatarInitials));
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(NeedsReauthentication));
        OnPropertyChanged(nameof(AccountStateLabel));
        OnPropertyChanged(nameof(AccountSummary));
        OnPropertyChanged(nameof(PrimaryActionLabel));
        LoginCommand.NotifyCanExecuteChanged();
        LogoutCommand.NotifyCanExecuteChanged();
        SwitchAccountCommand.NotifyCanExecuteChanged();
        SetActiveAccountCommand.NotifyCanExecuteChanged();
        RemoveAccountCommand.NotifyCanExecuteChanged();
        _ = LoadMinecraftHeadAsync(value);
    }

    partial void OnIsBusyChanged(bool value)
    {
        LoginCommand.NotifyCanExecuteChanged();
        LogoutCommand.NotifyCanExecuteChanged();
        SwitchAccountCommand.NotifyCanExecuteChanged();
        SetActiveAccountCommand.NotifyCanExecuteChanged();
        RemoveAccountCommand.NotifyCanExecuteChanged();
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

    private async Task LoadMinecraftHeadAsync(Account? account)
    {
        var loadVersion = ++_minecraftHeadLoadVersion;
        MinecraftHead = null;

        if (account is null)
        {
            IsLoadingMinecraftHead = false;
            return;
        }

        var imageUrl = CreateMinecraftHeadImageUrl(account);
        if (imageUrl is null)
        {
            IsLoadingMinecraftHead = false;
            return;
        }

        IsLoadingMinecraftHead = true;

        try
        {
            var image = await _remoteImageService.LoadAsync(imageUrl);
            if (loadVersion != _minecraftHeadLoadVersion)
            {
                return;
            }

            MinecraftHead = image;
        }
        catch (Exception)
        {
            // Initials fallback is enough.
        }
        finally
        {
            if (loadVersion == _minecraftHeadLoadVersion)
            {
                IsLoadingMinecraftHead = false;
            }
        }
    }

    private static string? CreateMinecraftHeadImageUrl(Account account)
    {
        if (!string.IsNullOrWhiteSpace(account.SkinImagePath)
            && Uri.TryCreate(account.SkinImagePath, UriKind.Absolute, out var skinImageUri)
            && skinImageUri.Scheme is "http" or "https")
        {
            return skinImageUri.AbsoluteUri;
        }

        var minecraftUuid = NormalizeMinecraftUuid(account.Id);
        return minecraftUuid is null
            ? null
            : $"https://avatars.oc.tc/renders/head/{minecraftUuid}.png?scale=8&overlay";
    }

    private static string? NormalizeMinecraftUuid(string? value)
    {
        var compactValue = value?.Trim().Replace("-", string.Empty, StringComparison.Ordinal);
        if (compactValue is null || compactValue.Length != 32)
        {
            return null;
        }

        return compactValue.All(Uri.IsHexDigit) ? compactValue.ToLowerInvariant() : null;
    }

    private static string CreateInitials(string value)
    {
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return "?";
        }

        if (parts.Length == 1)
        {
            return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
        }

        return string.Concat(parts[0].AsSpan(0, 1), parts[1].AsSpan(0, 1)).ToUpperInvariant();
    }
}
