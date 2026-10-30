using Avalonia;
using Avalonia.Controls;

namespace MinePortal.Controls;

public partial class ListRow : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<ListRow, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<ListRow, string?>(nameof(Subtitle));

    public static readonly StyledProperty<object?> LeadingProperty =
        AvaloniaProperty.Register<ListRow, object?>(nameof(Leading));

    public static readonly StyledProperty<object?> TrailingProperty =
        AvaloniaProperty.Register<ListRow, object?>(nameof(Trailing));

    public static readonly StyledProperty<object?> BodyProperty =
        AvaloniaProperty.Register<ListRow, object?>(nameof(Body));

    public ListRow()
    {
        InitializeComponent();
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public object? Leading
    {
        get => GetValue(LeadingProperty);
        set => SetValue(LeadingProperty, value);
    }

    public object? Trailing
    {
        get => GetValue(TrailingProperty);
        set => SetValue(TrailingProperty, value);
    }

    public object? Body
    {
        get => GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    public bool HasLeading => Leading is not null;

    public bool HasTrailing => Trailing is not null;

    public bool HasBody => Body is not null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty
            || change.Property == SubtitleProperty
            || change.Property == LeadingProperty
            || change.Property == TrailingProperty
            || change.Property == BodyProperty)
        {
            RaisePropertyChanged(HasTitleProperty, !HasTitle, HasTitle);
            RaisePropertyChanged(HasSubtitleProperty, !HasSubtitle, HasSubtitle);
            RaisePropertyChanged(HasLeadingProperty, !HasLeading, HasLeading);
            RaisePropertyChanged(HasTrailingProperty, !HasTrailing, HasTrailing);
            RaisePropertyChanged(HasBodyProperty, !HasBody, HasBody);
        }
    }

    public static readonly DirectProperty<ListRow, bool> HasTitleProperty =
        AvaloniaProperty.RegisterDirect<ListRow, bool>(nameof(HasTitle), o => o.HasTitle);

    public static readonly DirectProperty<ListRow, bool> HasSubtitleProperty =
        AvaloniaProperty.RegisterDirect<ListRow, bool>(nameof(HasSubtitle), o => o.HasSubtitle);

    public static readonly DirectProperty<ListRow, bool> HasLeadingProperty =
        AvaloniaProperty.RegisterDirect<ListRow, bool>(nameof(HasLeading), o => o.HasLeading);

    public static readonly DirectProperty<ListRow, bool> HasTrailingProperty =
        AvaloniaProperty.RegisterDirect<ListRow, bool>(nameof(HasTrailing), o => o.HasTrailing);

    public static readonly DirectProperty<ListRow, bool> HasBodyProperty =
        AvaloniaProperty.RegisterDirect<ListRow, bool>(nameof(HasBody), o => o.HasBody);
}
