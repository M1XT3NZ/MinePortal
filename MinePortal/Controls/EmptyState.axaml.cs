using Avalonia;
using Avalonia.Controls;

namespace MinePortal.Controls;

public partial class EmptyState : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<EmptyState, string?>(nameof(Title), "Nothing here yet");

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<EmptyState, string?>(nameof(Message));

    public static readonly StyledProperty<object?> ActionsProperty =
        AvaloniaProperty.Register<EmptyState, object?>(nameof(Actions));

    public EmptyState()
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

    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MessageProperty)
        {
            RaisePropertyChanged(HasMessageProperty, !HasMessage, HasMessage);
        }
    }

    public static readonly DirectProperty<EmptyState, bool> HasMessageProperty =
        AvaloniaProperty.RegisterDirect<EmptyState, bool>(nameof(HasMessage), o => o.HasMessage);
}
