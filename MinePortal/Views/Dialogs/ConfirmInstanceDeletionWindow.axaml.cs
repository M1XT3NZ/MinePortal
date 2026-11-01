using Avalonia.Controls;
using Avalonia.Interactivity;
using MinePortal.Helpers;

namespace MinePortal.Views.Dialogs;

public partial class ConfirmInstanceDeletionWindow : Window
{
    public ConfirmInstanceDeletionWindow()
    {
        InstanceName = "this instance";
        RemoveQuestion = LocalizationLoader.Format(
            "Dialog.DeleteInstance.RemoveQuestion",
            "Permanently remove {0} from Home?",
            InstanceName);
        InitializeComponent();
        DataContext = this;
    }

    public ConfirmInstanceDeletionWindow(string instanceName)
    {
        InstanceName = instanceName;
        RemoveQuestion = LocalizationLoader.Format(
            "Dialog.DeleteInstance.RemoveQuestion",
            "Permanently remove {0} from Home?",
            instanceName);
        InitializeComponent();
        DataContext = this;
    }

    public string InstanceName { get; }

    public string RemoveQuestion { get; }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Delete_OnClick(object? sender, RoutedEventArgs e) => Close(true);
}
