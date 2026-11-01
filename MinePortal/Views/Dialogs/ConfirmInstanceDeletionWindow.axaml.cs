using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MinePortal.Views.Dialogs;

public partial class ConfirmInstanceDeletionWindow : Window
{
    public ConfirmInstanceDeletionWindow()
    {
        InstanceName = "this instance";
        InitializeComponent();
        DataContext = this;
    }

    public ConfirmInstanceDeletionWindow(string instanceName)
    {
        InstanceName = instanceName;
        InitializeComponent();
        DataContext = this;
    }

    public string InstanceName { get; }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Delete_OnClick(object? sender, RoutedEventArgs e) => Close(true);
}
