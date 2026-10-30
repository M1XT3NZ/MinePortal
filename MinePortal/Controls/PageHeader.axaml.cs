using Avalonia;
using Avalonia.Controls;

namespace MinePortal.Controls;

public partial class PageHeader : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(Subtitle));

    public static readonly StyledProperty<bool> ShowTitleProperty =
        AvaloniaProperty.Register<PageHeader, bool>(nameof(ShowTitle), defaultValue: false);

    public PageHeader()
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

    public bool ShowTitle
    {
        get => GetValue(ShowTitleProperty);
        set => SetValue(ShowTitleProperty, value);
    }

    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    public bool ShowHeader => ShowTitle || HasSubtitle;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty
            || change.Property == SubtitleProperty
            || change.Property == ShowTitleProperty)
        {
            RaisePropertyChanged(HasSubtitleProperty, !HasSubtitle, HasSubtitle);
            RaisePropertyChanged(ShowHeaderProperty, !ShowHeader, ShowHeader);
        }
    }

    public static readonly DirectProperty<PageHeader, bool> HasSubtitleProperty =
        AvaloniaProperty.RegisterDirect<PageHeader, bool>(nameof(HasSubtitle), o => o.HasSubtitle);

    public static readonly DirectProperty<PageHeader, bool> ShowHeaderProperty =
        AvaloniaProperty.RegisterDirect<PageHeader, bool>(nameof(ShowHeader), o => o.ShowHeader);
}
