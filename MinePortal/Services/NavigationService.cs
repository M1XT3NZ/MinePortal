using MinePortal.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace MinePortal.Services;

public sealed class NavigationService(IServiceProvider serviceProvider) : INavigationService
{
    private ViewModelBase? _currentViewModel;

    public ViewModelBase CurrentViewModel
    {
        get => _currentViewModel ?? throw new InvalidOperationException("Navigation has not been initialized.");
        private set
        {
            if (ReferenceEquals(_currentViewModel, value))
            {
                return;
            }

            _currentViewModel = value;
            CurrentViewModelChanged?.Invoke(this, value);
        }
    }

    public event EventHandler<ViewModelBase>? CurrentViewModelChanged;

    public void NavigateTo<TViewModel>() where TViewModel : ViewModelBase
    {
        CurrentViewModel = serviceProvider.GetRequiredService<TViewModel>();
    }
}
