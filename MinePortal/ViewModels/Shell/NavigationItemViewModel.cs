using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MinePortal.ViewModels.Shell;

public sealed partial class NavigationItemViewModel(
    string title,
    string abbreviation,
    Type viewModelType,
    Action<NavigationItemViewModel> navigate) : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _title = title;

    public string Abbreviation { get; } = abbreviation;

    public Type ViewModelType { get; } = viewModelType;

    [RelayCommand]
    private void Navigate()
    {
        navigate(this);
    }
}
