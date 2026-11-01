using CommunityToolkit.Mvvm.Input;

namespace MinePortal.ViewModels.Shell;

public interface IInitializableViewModel
{
    IAsyncRelayCommand InitializeCommand { get; }
}
