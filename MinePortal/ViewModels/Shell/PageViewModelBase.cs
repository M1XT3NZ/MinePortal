using CommunityToolkit.Mvvm.Input;

namespace MinePortal.ViewModels.Shell;

public abstract class PageViewModelBase(string title) : ViewModelBase
{
    private bool _hasError;
    private string _errorMessage = string.Empty;
    private IRelayCommand? _dismissErrorCommand;

    public override string Title { get; } = title;

    public bool HasError
    {
        get => _hasError;
        private set => SetProperty(ref _hasError, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public IRelayCommand DismissErrorCommand => _dismissErrorCommand ??= new RelayCommand(ClearError);

    protected void ReportError(string message)
    {
        ErrorMessage = message;
        HasError = true;
        OnErrorStateChanged();
    }

    protected void ClearError()
    {
        ErrorMessage = string.Empty;
        HasError = false;
        OnErrorStateChanged();
    }

    protected virtual void OnErrorStateChanged()
    {
    }
}
