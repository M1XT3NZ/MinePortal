using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace MinePortal.Controls;

public partial class CrashPanel : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<CrashPanel, string?>(nameof(Title), "Minecraft closed unexpectedly.");

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<CrashPanel, string?>(nameof(Message));

    public static readonly StyledProperty<string?> LogPathProperty =
        AvaloniaProperty.Register<CrashPanel, string?>(nameof(LogPath));

    public static readonly StyledProperty<ICommand?> DismissCommandProperty =
        AvaloniaProperty.Register<CrashPanel, ICommand?>(nameof(DismissCommand));

    public static readonly StyledProperty<object?> ActionsProperty =
        AvaloniaProperty.Register<CrashPanel, object?>(nameof(Actions));

    public static readonly StyledProperty<bool> IsVisibleOverrideProperty =
        AvaloniaProperty.Register<CrashPanel, bool>(nameof(IsVisibleOverride), defaultValue: true);

    public CrashPanel()
    {
        InitializeComponent();
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public string? LogPath
    {
        get => GetValue(LogPathProperty);
        set => SetValue(LogPathProperty, value);
    }

    public ICommand? DismissCommand
    {
        get => GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }

    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public bool IsVisibleOverride
    {
        get => GetValue(IsVisibleOverrideProperty);
        set => SetValue(IsVisibleOverrideProperty, value);
    }

    public bool HasLogPath => !string.IsNullOrWhiteSpace(LogPath);

    public bool HasDismissCommand => DismissCommand is not null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LogPathProperty || change.Property == DismissCommandProperty)
        {
            RaisePropertyChanged(HasLogPathProperty, !HasLogPath, HasLogPath);
            RaisePropertyChanged(HasDismissCommandProperty, !HasDismissCommand, HasDismissCommand);
        }
    }

    public static readonly DirectProperty<CrashPanel, bool> HasLogPathProperty =
        AvaloniaProperty.RegisterDirect<CrashPanel, bool>(nameof(HasLogPath), o => o.HasLogPath);

    public static readonly DirectProperty<CrashPanel, bool> HasDismissCommandProperty =
        AvaloniaProperty.RegisterDirect<CrashPanel, bool>(nameof(HasDismissCommand), o => o.HasDismissCommand);
}
