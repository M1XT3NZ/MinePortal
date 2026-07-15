using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MinePortal.ViewModels;

public sealed partial class NavigationItemViewModel(
    string title,
    string icon,
    Type viewModelType,
    Action<NavigationItemViewModel> navigate) : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public string Title { get; } = title;

    public string Icon { get; } = icon;

    public Type ViewModelType { get; } = viewModelType;

    [RelayCommand]
    private void Navigate()
    {
        navigate(this);
    }
}
