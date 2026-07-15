using CommunityToolkit.Mvvm.Input;

namespace MinePortal.ViewModels;

public interface IInitializableViewModel
{
    IAsyncRelayCommand InitializeCommand { get; }
}
