using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class AccountsViewModel : PageViewModelBase, IInitializableViewModel
{
    private readonly IAuthenticationService _authenticationService;
    private readonly IRemoteImageService _remoteImageService;
    private int _minecraftHeadLoadVersion;

    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private string _statusMessage = "Connect a Microsoft account to launch Minecraft.";

    [ObservableProperty]
    private bool _isBusy;

    public ObservableCollection<Account> Accounts { get; } = [];

    public bool HasAccounts => Accounts.Count > 0;

    [ObservableProperty]
    private bool _isLoadingMinecraftHead;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMinecraftHead))]
    private IImage? _minecraftHead;

    [ObservableProperty]
    private string _minecraftHeadStatus = "Sign in to load your Minecraft head.";

    public AccountsViewModel(
        IAuthenticationService authenticationService,
        IRemoteImageService remoteImageService)
        : base("Account")
    {
        _authenticationService = authenticationService;
        _remoteImageService = remoteImageService;
        _authenticationService.AuthenticationStatusChanged += (_, message) => SetStatusMessage(message);
    }

    public string Username => CurrentAccount?.Username ?? "No account connected";

    public string Email => CurrentAccount?.Email ?? "Sign in with Microsoft";

    public string AvatarInitials => CreateInitials(Username);

    public bool HasAccount => CurrentAccount is not null;

    public bool HasMinecraftHead => MinecraftHead is not null;

    public bool NeedsReauthentication => CurrentAccount?.NeedsReauthentication == true
                                         || (CurrentAccount is not null
                                             && string.IsNullOrWhiteSpace(CurrentAccount.MinecraftAccessToken));

    public string AccountStateLabel => !HasAccount
        ? "Signed out"
        : NeedsReauthentication
            ? "Sign in again"
            : "Microsoft connected";

    public string AccountSummary => !HasAccount
        ? "Sign in to use your Minecraft profile, skins, and authenticated launch session."
        : NeedsReauthentication
            ? "Your saved account was found, but the Microsoft session could not be restored. Sign in again before launching online."
            : "MinePortal will launch with your authenticated Java Edition profile.";

    public string ProfileKindLabel => !HasAccount
        ? "Offline fallback available"
        : NeedsReauthentication
            ? "Saved preview — session expired"
            : "Java Edition profile";

    public string AccountIdentifierLabel => HasAccount
        ? CurrentAccount!.Id
        : "Not available";

    public string XuidLabel => !string.IsNullOrWhiteSpace(CurrentAccount?.Xuid)
        ? CurrentAccount!.Xuid
        : "Not available";

    public string SessionExpiryLabel => CurrentAccount is null
        ? "No active Minecraft session"
        : CurrentAccount.MinecraftAccessTokenExpiresAt > DateTimeOffset.UtcNow
            ? $"Valid until {CurrentAccount.MinecraftAccessTokenExpiresAt.LocalDateTime:g}"
            : "Expired; sign in again before launching";

    public string PrimaryActionLabel => !HasAccount
        ? "Microsoft Login"
        : NeedsReauthentication
            ? "Sign in again"
            : "Refresh login";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsBusy = true;
        StatusMessage = "Checking for a saved Microsoft account...";

        try
        {
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
            await RefreshAccountsAsync();
            StatusMessage = CurrentAccount is null
                ? "No Microsoft account is connected."
                : NeedsReauthentication
                    ? $"Saved account {CurrentAccount.Username} needs sign-in again."
                    : $"Signed in as {CurrentAccount.Username}.";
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
            StatusMessage = $"Signed in as {CurrentAccount.Username}.";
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
        OnPropertyChanged(nameof(Email));
        OnPropertyChanged(nameof(AvatarInitials));
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(NeedsReauthentication));
        OnPropertyChanged(nameof(AccountStateLabel));
        OnPropertyChanged(nameof(AccountSummary));
        OnPropertyChanged(nameof(ProfileKindLabel));
        OnPropertyChanged(nameof(AccountIdentifierLabel));
        OnPropertyChanged(nameof(XuidLabel));
        OnPropertyChanged(nameof(SessionExpiryLabel));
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
            MinecraftHeadStatus = "Sign in to load your Minecraft head.";
            IsLoadingMinecraftHead = false;
            return;
        }

        var imageUrl = CreateMinecraftHeadImageUrl(account);
        if (imageUrl is null)
        {
            MinecraftHeadStatus = "Minecraft head unavailable; showing initials.";
            IsLoadingMinecraftHead = false;
            return;
        }

        IsLoadingMinecraftHead = true;
        MinecraftHeadStatus = "Loading Minecraft head...";

        try
        {
            var image = await _remoteImageService.LoadAsync(imageUrl);
            if (loadVersion != _minecraftHeadLoadVersion)
            {
                return;
            }

            MinecraftHead = image;
            MinecraftHeadStatus = image is null
                ? "Minecraft head unavailable; showing initials."
                : "Minecraft head loaded from your Java profile.";
        }
        catch (Exception)
        {
            if (loadVersion == _minecraftHeadLoadVersion)
            {
                MinecraftHeadStatus = "Minecraft head unavailable; showing initials.";
            }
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
