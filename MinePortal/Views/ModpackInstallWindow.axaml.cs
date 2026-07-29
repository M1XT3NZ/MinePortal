using Avalonia.Controls;
using Avalonia.Interactivity;
using MinePortal.Models;
using MinePortal.ViewModels;

namespace MinePortal.Views;

public partial class ModpackInstallWindow : Window
{
    public ModpackInstallWindow()
    {
        InitializeComponent();
    }

    public ModpackInstallWindow(ModpackInstallDialogViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(null);

    private void Install_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ModpackInstallDialogViewModel { CanInstall: true } viewModel)
        {
            Close(viewModel.CreateOptions());
        }
    }
}
