using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MinePortal.Views.Dialogs;

public partial class ConfirmActionWindow : Window
{
    public ConfirmActionWindow()
        : this("Confirm", "Are you sure?", string.Empty, "Confirm", destructive: false)
    {
    }

    public ConfirmActionWindow(
        string title,
        string heading,
        string message,
        string confirmLabel,
        bool destructive)
    {
        Heading = heading;
        Message = message;
        ConfirmLabel = confirmLabel;

        InitializeComponent();
        Title = title;
        DataContext = this;

        ConfirmButton.Classes.Add(destructive ? "danger" : "primary");
    }

    public string Heading { get; }

    public string Message { get; }

    public string ConfirmLabel { get; }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_OnClick(object? sender, RoutedEventArgs e) => Close(true);
}
