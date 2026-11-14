using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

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
        if (destructive)
        {
            IconBadge.Classes.Add("error");
            if (this.TryFindResource("Icon.Alert", out var resource) && resource is Geometry alert)
            {
                BadgeIcon.Data = alert;
            }
        }
    }

    public string Heading { get; }

    public string Message { get; }

    public string ConfirmLabel { get; }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_OnClick(object? sender, RoutedEventArgs e) => Close(true);
}
