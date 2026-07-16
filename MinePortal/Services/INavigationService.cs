using MinePortal.ViewModels;

namespace MinePortal.Services;

public interface INavigationService
{
    ViewModelBase CurrentViewModel { get; }

    event EventHandler<ViewModelBase>? CurrentViewModelChanged;

    void NavigateTo<TViewModel>() where TViewModel : ViewModelBase;

    void NavigateTo<TViewModel>(Action<TViewModel> configure) where TViewModel : ViewModelBase;
}
